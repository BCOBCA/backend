using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class PayOsCheckoutService(ICommerceStore store,PayOsClient client,OnlinePaymentService online,IOrderService orders)
{
    public bool Available=>client.Available;
    // Query result only. No extra entity, QR cache, or payment-session table.
    private sealed record CheckoutPayments(Guid UserId,Guid CheckoutId,Guid RootOrderId,Payment[] Payments,Order[] Orders,decimal BankReceived=0,decimal PendingRefund=0,decimal RefundedUnallocated=0,bool NeedsReconciliation=false)
    {
        public Payment Root=>Payments.Single(p=>p.OrderId==RootOrderId);
        public string Reference=>Payments[0].ProviderReference;
        public long Code=>Reference==""?0:long.Parse(Reference,CultureInfo.InvariantCulture);
        public decimal Total=>Payments.Sum(p=>p.Amount);
        public DateTimeOffset ExpiresAt=>Orders.Min(o=>o.CreatedAt).AddMinutes(15);
        public bool Paid=>Payments.All(p=>p.PaidAt!=null&&(p.Status is "PAID" or "PARTIALLY_REFUNDED" or "REFUNDED"));
        public string Status=>Orders.Any(o=>o.FinanceReviewRequired)||NeedsReconciliation&&!Paid&&Orders.Any(o=>o.Status=="AWAITING_PAYMENT")?"REVIEW":Orders.All(o=>o.Status=="CANCELLED")?(Paid?"REFUNDED":"CANCELLED"):Paid?"PAID":ExpiresAt<=DateTimeOffset.UtcNow?"EXPIRED":"PENDING";
    }
    private async Task<CheckoutPayments> OwnedAsync(Guid userId,Guid orderId,CancellationToken ct)
    {
        var order=await store.Set<Order>().AsNoTracking().SingleOrDefaultAsync(o=>o.Id==orderId&&o.UserId==userId,ct)
            ??throw new BusinessException("Kh?ng t?m th?y ??n h?ng c?a b?n.",404);
        var checkoutId=order.CheckoutGroupId??order.Id;
        var rows=await(from p in store.Set<Payment>().AsNoTracking() join o in store.Set<Order>().AsNoTracking() on p.OrderId equals o.Id
            where o.UserId==userId&&(o.CheckoutGroupId==checkoutId||o.CheckoutGroupId==null&&o.Id==orderId)
            orderby o.CreatedAt,o.Id select new{p,o}).ToArrayAsync(ct);
        if(rows.Length==0||rows.Select(x=>x.o.Id).Distinct().Count()!=rows.Length
            ||rows.Any(x=>x.p.PaymentMethod!="PAYOS"||x.p.Currency!="VND"||x.p.Amount<0)
            ||rows.Select(x=>x.p.ProviderReference).Distinct().Count()!=1)
            throw new BusinessException("Th?ng tin thanh to?n PayOS kh?ng kh?p c?c ??n h?ng.",409);
        var reference=rows[0].p.ProviderReference;
        if(reference!=""&&(!long.TryParse(reference,NumberStyles.None,CultureInfo.InvariantCulture,out var code)||code<=0||code>4503599627370495L))
            throw new BusinessException("M? ??i chi?u PayOS kh?ng h?p l?.",409);
        var sources=store.Set<OnlineBankReceipt>().Where(r=>r.CheckoutGroupId==checkoutId);
        var refunds=store.Set<Refund>().Where(r=>r.OnlineBankReceiptId!=null&&sources.Any(s=>s.Id==r.OnlineBankReceiptId));
        var rootOrderId=rows.FirstOrDefault(x=>x.o.Id==checkoutId)?.o.Id??rows[0].o.Id;
        var rootPaymentId=rows.Single(x=>x.o.Id==rootOrderId).p.Id;
        return new(userId,checkoutId,rootOrderId,rows.Select(x=>x.p).ToArray(),rows.Select(x=>x.o).ToArray(),await sources.SumAsync(r=>r.Amount,ct),await refunds.Where(r=>r.Status=="PENDING"||r.Status=="APPROVED").SumAsync(r=>r.Amount,ct),await refunds.Where(r=>r.Status=="COMPLETED").SumAsync(r=>r.Amount,ct),await store.Set<AuditLog>().AnyAsync(a=>a.EntityId==rootPaymentId&&a.Action=="PAYOS_RECONCILIATION_REVIEW",ct));
    }
    private static string LinkId(JsonElement data)=>PayOsClient.Text(data,data.TryGetProperty("paymentLinkId",out _)?"paymentLinkId":"id",150);
    private static void CheckFacts(CheckoutPayments batch,JsonElement data)
    {
        if(data.GetProperty("orderCode").GetInt64()!=batch.Code||data.GetProperty("amount").GetDecimal()!=batch.Total)
            throw new BusinessException("S? ti?n ho?c m? PayOS kh?ng kh?p ??n h?ng.",409);
    }
    private PayOsCheckoutDto Dto(CheckoutPayments batch,JsonElement? data=null)
    {
        if(data!=null)CheckFacts(batch,data.Value);
        string Optional(string name,int max)=>data is { } value&&value.TryGetProperty(name,out var field)&&field.ValueKind==JsonValueKind.String&&field.GetString()!.Length<=max?field.GetString()!:"";
        var url="";var qr=Optional("qrCode",8192);
        if(data is { } details){
            var link=LinkId(details);
            if(!link.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_'))throw new BusinessException("M? li?n k?t PayOS kh?ng h?p l?.",503);
            url=Optional("checkoutUrl",2048);if(url=="")url="https://pay.payos.vn/web/"+link;
            if(!Uri.TryCreate(url,UriKind.Absolute,out var target)||target.Scheme!="https"||target.Host!="pay.payos.vn"||!target.IsDefaultPort||target.UserInfo!="")
                throw new BusinessException("??a ch? thanh to?n PayOS kh?ng h?p l?.",503);
        }
        var status=batch.Status;
        if(status=="PENDING"&&data is { } provider&&provider.GetProperty("status").GetString() is "CANCELLED" or "EXPIRED")status=provider.GetProperty("status").GetString()!;
        var received=Math.Max(batch.BankReceived,data is { } state&&state.TryGetProperty("amountPaid",out var amount)?amount.GetDecimal():batch.Paid?batch.Total:0);
        var canPay=Available&&status=="PENDING"&&batch.Code>0&&batch.Orders.All(o=>o.Status is "AWAITING_PAYMENT" or "PENDING" or "CONFIRMED" or "READY")
            &&!(data is { } paid&&paid.GetProperty("status").GetString()=="PAID");
        return new(batch.RootOrderId,batch.CheckoutId,batch.Code,batch.Total,received,status,url,qr,
            Optional("bin",20),Optional("accountNumber",100),Optional("accountName",250),qr==""?"":Optional("description",100),batch.ExpiresAt,canPay,
            batch.Orders.Select(o=>{var p=batch.Payments.Single(p=>p.OrderId==o.Id);return new PayOsOrderPayment(o.Id,o.OrderCode,p.Amount,p.Status,o.Status);}).ToArray(),batch.PendingRefund,batch.RefundedUnallocated);
    }
    public async Task<PayOsCheckoutDto> ReadAsync(Guid userId,Guid orderId,CancellationToken ct)=>Dto(await OwnedAsync(userId,orderId,ct));
    public async Task<PayOsCheckoutDto> BeginForPaymentAsync(Guid userId,Guid paymentId,CancellationToken ct)
    {
        var id=await(from p in store.Set<Payment>() join o in store.Set<Order>() on p.OrderId equals o.Id
            where p.Id==paymentId&&o.UserId==userId&&p.PaymentMethod=="PAYOS" select (Guid?)o.Id).SingleOrDefaultAsync(ct)
            ??throw new BusinessException("Kh?ng t?m th?y thanh to?n c?a b?n.",404);
        return await BeginAsync(userId,id,ct);
    }
    public async Task<PayOsCheckoutDto> BeginAsync(Guid userId,Guid orderId,CancellationToken ct)
    {
        if(!Available)throw new BusinessException("Thanh to?n QR PayOS ch?a ???c c?u h?nh.",503);
        CheckoutPayments batch;bool created=false;
        await using(var tx=await store.BeginTransactionAsync(ct)){
            batch=await OwnedAsync(userId,orderId,ct);
            await store.Set<Payment>().Where(p=>p.Id==batch.Root.Id).ExecuteUpdateAsync(x=>x.SetProperty(p=>p.ProviderReference,p=>p.ProviderReference),ct);
            batch=await OwnedAsync(userId,orderId,ct);
            if(batch.Status!="PENDING"||batch.Orders.Any(o=>o.Status is not("AWAITING_PAYMENT" or "PENDING" or "CONFIRMED" or "READY"))){await tx.CommitAsync(ct);return Dto(batch);}
            if(batch.Total<=0||batch.Total>2000000000||decimal.Truncate(batch.Total)!=batch.Total)throw new BusinessException("T?ng thanh to?n PayOS ph?i l? s? nguy?n ??ng t? 1 ??n 2 t? ??ng.",409);
            if(batch.Reference==""){
                string reference;
                do{reference=(1+(long)(BinaryPrimitives.ReadUInt64LittleEndian(RandomNumberGenerator.GetBytes(8))%4503599627370495UL)).ToString(CultureInfo.InvariantCulture);}
                while(await store.Set<Payment>().AnyAsync(p=>p.PaymentMethod=="PAYOS"&&p.ProviderReference==reference,ct));
                var ids=batch.Payments.Select(p=>p.Id).ToArray();
                await store.Set<Payment>().Where(p=>ids.Contains(p.Id)).ExecuteUpdateAsync(x=>x.SetProperty(p=>p.ProviderReference,reference),ct);
                created=true;batch=await OwnedAsync(userId,orderId,ct);
            }
            await tx.CommitAsync(ct);
        }
        // Only the stable merchant reference is persisted, before any HTTP request.
        JsonElement data;
        if(!created){try{data=await client.GetAsync(batch.Code,ct);}catch(BusinessException){data=await CreateOrRecoverAsync(batch,ct);}}
        else data=await CreateOrRecoverAsync(batch,ct);
        CheckFacts(batch,data);
        if(data.TryGetProperty("amountPaid",out _))await ApplyFactsAsync(batch,data,null,ct);
        return Dto(await OwnedAsync(userId,orderId,ct),data);
    }
    private async Task<JsonElement> CreateOrRecoverAsync(CheckoutPayments batch,CancellationToken ct)
    {
        try{return await client.CreateAsync(batch.Code,batch.Total,"BCA"+batch.Root.Id.ToString("N")[..6].ToUpperInvariant(),batch.RootOrderId,batch.ExpiresAt,ct);}
        catch(BusinessException){return await client.GetAsync(batch.Code,ct);}
    }
}
