using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class PayOsCheckoutService
{
    public async Task<PayOsCheckoutDto> RefreshAsync(Guid userId,Guid orderId,CancellationToken ct)
    {
        var batch=await OwnedAsync(userId,orderId,ct);
        if(batch.Code==0)return Dto(batch);
        var data=await client.GetAsync(batch.Code,ct);await ApplyFactsAsync(batch,data,null,ct);
        return Dto(await OwnedAsync(userId,orderId,ct),data);
    }
    public async Task NotifyAsync(string body,CancellationToken ct)
    {
        var webhook=client.VerifyWebhook(body);
        if(webhook.Amount<=0||webhook.At>DateTimeOffset.UtcNow.AddMinutes(5))throw new BusinessException("Giao d?ch PayOS kh?ng h?p l?.",409);
        var reference=webhook.OrderCode.ToString(CultureInfo.InvariantCulture);
        var matches=await(from p in store.Set<Payment>().AsNoTracking() join o in store.Set<Order>() on p.OrderId equals o.Id
            where p.PaymentMethod=="PAYOS"&&p.ProviderReference==reference select new{o.UserId,o.Id,CheckoutId=o.CheckoutGroupId??o.Id}).ToArrayAsync(ct);
        if(matches.Length==0){
            store.Set<AuditLog>().Add(new(){Action="PAYOS_UNKNOWN_EVENT",EntityType="Payment",CreatedAt=DateTimeOffset.UtcNow,
                Details=JsonSerializer.Serialize(new{webhook.OrderCode,webhook.LinkId,webhook.Reference,webhook.Amount})});await store.SaveChangesAsync(ct);return;
        }
        if(matches.Select(m=>new{m.UserId,m.CheckoutId}).Distinct().Count()!=1)throw new BusinessException("M? PayOS kh?ng kh?p m?t nh?m ??n h?ng.",409);
        var batch=await OwnedAsync(matches[0].UserId,matches[0].Id,ct);
        var key="payos-bank:"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(webhook.Reference)));
        if(await SeenAsync(batch.Root.Id,key,ct))return;
        var data=await client.GetAsync(batch.Code,ct);
        if(LinkId(data)!=webhook.LinkId||data.GetProperty("amountPaid").GetDecimal()<webhook.Amount
            ||!data.TryGetProperty("transactions",out var transactions)||transactions.ValueKind!=JsonValueKind.Array
            ||!transactions.EnumerateArray().Any(t=>t.TryGetProperty("reference",out var bank)&&bank.ValueKind==JsonValueKind.String&&bank.GetString()==webhook.Reference
                &&t.TryGetProperty("amount",out var amount)&&amount.ValueKind==JsonValueKind.Number&&amount.TryGetDecimal(out var value)&&value==webhook.Amount))
            throw new BusinessException("Giao d?ch ch?a kh?p x?c nh?n PayOS.",409);
        await ApplyFactsAsync(batch,data,webhook,ct,key);
    }
    private Task<bool> SeenAsync(Guid paymentId,string key,CancellationToken ct)=>store.Set<AuditLog>()
        .AnyAsync(a=>a.EntityId==paymentId&&a.Action=="PAYOS_BANK_EVENT"&&a.Details!=null&&a.Details.Contains(key),ct);
    private async Task ApplyFactsAsync(CheckoutPayments original,JsonElement data,PayOsWebhook? webhook,CancellationToken ct,string? key=null)
    {
        await using var tx=await store.BeginTransactionAsync(ct);
        await store.Set<Payment>().Where(p=>p.Id==original.Root.Id).ExecuteUpdateAsync(x=>x.SetProperty(p=>p.ProviderReference,p=>p.ProviderReference),ct);
        var batch=await OwnedAsync(original.UserId,original.RootOrderId,ct);CheckFacts(batch,data);
        await RecordBankFactsAsync(batch,data,ct);
        var status=PayOsClient.Text(data,"status",30);
        // Provider delivery time is not payment time. A delayed callback may still
        // describe full payment within the original reservation window.
        var onTimeReceived=await store.Set<OnlineBankReceipt>().Where(r=>r.CheckoutGroupId==batch.CheckoutId&&r.BankOccurredAt<=batch.ExpiresAt).SumAsync(r=>r.Amount,ct);
        var paidOnTime=status=="PAID"&&onTimeReceived>=batch.Total;
        if(paidOnTime&&batch.ExpiresAt<=DateTimeOffset.UtcNow){
            var draftIds=batch.Orders.Where(o=>o.Status=="AWAITING_PAYMENT").Select(o=>o.Id).ToArray();
            var draftItems=store.Set<OrderItem>().Where(i=>draftIds.Contains(i.OrderId));
            // Expired legacy drafts whose holds are gone must refund rather than
            // sell inventory that may already belong to a different checkout.
            paidOnTime=await draftItems.AnyAsync(ct)&&!await draftItems.AnyAsync(i=>i.VariantId==null
                ||(store.Set<InventoryReservation>().Where(r=>r.OrderId==i.OrderId&&r.VariantId==i.VariantId&&r.Status=="HELD").Sum(r=>(int?)r.Quantity)??0)!=i.Quantity,ct);
        }
        if((batch.ExpiresAt<=DateTimeOffset.UtcNow&&!paidOnTime||status is "CANCELLED" or "EXPIRED")&&batch.Orders.Any(o=>o.Status=="AWAITING_PAYMENT")){
            await orders.AbandonPayOsCheckoutAsync(batch.UserId,batch.RootOrderId,ct);
            batch=await OwnedAsync(original.UserId,original.RootOrderId,ct);
        }
        if(batch.Reference!=original.Reference)throw new BusinessException("M? ??i chi?u thanh to?n v?a thay ??i.",409);
        if(key!=null&&await SeenAsync(batch.Root.Id,key,ct)){await tx.CommitAsync(ct);return;}
        var needed=batch.Payments.Where(p=>p.PaidAt==null).Sum(p=>p.Amount);
        if(!batch.Paid&&status=="PAID"&&await AvailableBankFundsAsync(batch,ct)>=needed){
            var transfers=new List<(DateTimeOffset At,string Reference)>();
            if(data.TryGetProperty("transactions",out var transactions)&&transactions.ValueKind==JsonValueKind.Array){
                foreach(var transfer in transactions.EnumerateArray()){
                    if(transfer.TryGetProperty("transactionDateTime",out var at)&&at.ValueKind==JsonValueKind.String
                        &&transfer.TryGetProperty("reference",out var bank)&&bank.ValueKind==JsonValueKind.String)
                        transfers.Add((PayOsClient.ParseTime(at.GetString()!),PayOsClient.Text(transfer,"reference",150)));
                }
            }
            if(webhook!=null)transfers.Add((webhook.At,webhook.Reference));
            if(transfers.Count==0)throw new BusinessException("PayOS ch?a cung c?p giao d?ch ng?n h?ng ?? x?c minh.",503);
            var latest=transfers.OrderBy(t=>t.At).ThenBy(t=>t.Reference,StringComparer.Ordinal).Last();
            var bookedAt=await store.Set<OnlineBankReceipt>().Where(r=>r.CheckoutGroupId==batch.CheckoutId&&r.BankReference==latest.Reference).Select(r=>r.PostedAt).SingleAsync(ct);
            foreach(var payment in batch.Payments.Where(p=>p.Amount>0&&p.PaidAt==null))
                await online.ApplyVerifiedAsync("PAYOS",new(payment.Id,batch.Reference,$"payos:{batch.Reference}:{payment.Id}:paid",latest.Reference,payment.Amount,"VND","CAPTURED",bookedAt),ct);
            foreach(var payment in batch.Payments.Where(p=>p.Amount==0&&p.Status=="PENDING")){
                await store.Set<Payment>().Where(p=>p.Id==payment.Id).ExecuteUpdateAsync(x=>x.SetProperty(p=>p.Status,"PAID").SetProperty(p=>p.PaidAt,bookedAt),ct);
                (await store.Set<Order>().SingleAsync(o=>o.Id==payment.OrderId,ct)).PaymentStatus="PAID";
            }
            await store.SaveChangesAsync(ct);
            await PlacePaidDraftsAsync(batch,ct);
        }
        else if(status is not("PENDING" or "PROCESSING" or "PAID" or "CANCELLED" or "EXPIRED"))throw new BusinessException("Tr?ng th?i PayOS ch?a ???c h? tr?.",503);
        batch=await OwnedAsync(original.UserId,original.RootOrderId,ct);
        await AllocateBankFundsAsync(batch,ct);
        if(batch.Paid||batch.Orders.All(o=>o.Status=="CANCELLED")||batch.ExpiresAt<=DateTimeOffset.UtcNow)await ReserveUnallocatedRefundsAsync(batch,ct);
        if(webhook!=null)store.Set<AuditLog>().Add(new(){Action="PAYOS_BANK_EVENT",EntityType="Payment",EntityId=batch.Root.Id,CreatedAt=DateTimeOffset.UtcNow,
            Details=JsonSerializer.Serialize(new{Event=key,webhook.Reference,webhook.Amount,ProviderAt=webhook.At})});
        await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }

    private async Task PlacePaidDraftsAsync(CheckoutPayments batch,CancellationToken ct)
    {
        var ids=batch.Orders.Select(o=>o.Id).ToArray();
        var drafts=await store.Set<Order>().Where(o=>ids.Contains(o.Id)&&o.Status=="AWAITING_PAYMENT"&&o.PaymentStatus=="PAID").ToArrayAsync(ct);
        if(drafts.Length==0)return;
        var placedIds=drafts.Select(o=>o.Id).ToArray();
        foreach(var draft in drafts){
            draft.Status="PENDING";
            store.Set<OrderStatusHistory>().Add(new(){OrderId=draft.Id,OldStatus="AWAITING_PAYMENT",NewStatus="PENDING",Note="Đã xác minh thanh toán QR; đặt hàng thành công.",CreatedAt=DateTimeOffset.UtcNow});
            foreach(var seller in await store.Set<SellerOrder>().Where(s=>s.OrderId==draft.Id).ToArrayAsync(ct))seller.Status="PENDING";
            await UserNotifications.AddAsync(store,draft.UserId,"ORDER_CREATED","Đặt hàng thành công","Đã thanh toán và đặt đơn "+draft.OrderCode+" thành công.","Order",draft.Id,ct);
        }
        var purchased=await store.Set<OrderItem>().Where(i=>placedIds.Contains(i.OrderId)&&i.VariantId!=null)
            .GroupBy(i=>i.VariantId!.Value).Select(g=>new{VariantId=g.Key,Quantity=g.Sum(i=>i.Quantity)}).ToArrayAsync(ct);
        var cartItems=await(from item in store.Set<CartItem>() join cart in store.Set<Cart>() on item.CartId equals cart.Id
            where cart.UserId==batch.UserId&&item.IsSelected select item).ToArrayAsync(ct);
        foreach(var item in cartItems.Where(i=>i.CreatedAt<=drafts.Min(o=>o.CreatedAt)&&purchased.Any(p=>p.VariantId==i.VariantId&&p.Quantity==i.Quantity)))
            store.Set<CartItem>().Remove(item);
    }
}
