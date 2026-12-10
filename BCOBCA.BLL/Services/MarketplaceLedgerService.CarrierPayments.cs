using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class MarketplaceLedgerService
{
    public async Task<Guid> RecordCodReceiptAsync(Guid actor,CarrierCodReceiptInput input,CancellationToken ct)
    {
        Reference(input.BankReference);Occurred(input.ReceivedAt);
        if(!input.BankCreditVerified)throw new BusinessException("Cần kiểm tra tiền COD thực vào tài khoản sàn.");
        await using var tx=await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);
        var id=await CreateCodAsync(actor,new(input.Id,input.From,input.To,input.Amount,input.Allocations,input.Note,Guid.Empty),true,ct);
        var transfer=await CodTransferAsync(id,ct);
        if(transfer.QrPayload!="")throw new BusinessException("Mã giao dịch thuộc yêu cầu COD cũ.",409);
        await ConfirmCodAsync(actor,id,new(input.Amount,input.BankReference,input.ReceivedAt,true,input.Note,transfer.Revision),ct);
        await tx.CommitAsync(ct);return id;
    }

    public async Task<Guid> RecordFeePaymentAsync(Guid actor,CarrierFeePaymentInput input,CancellationToken ct)
    {
        Reference(input.BankReference);Reason(input.Reason);Occurred(input.PaidAt);MarketplaceMoneyRules.Money(input.Amount);
        if(input.Id==Guid.Empty || input.From.Year<2000 || input.From>input.To || input.To>CommerceRules.VietnamDate(DateTimeOffset.UtcNow) || input.To.DayNumber-input.From.DayNumber>92 || input.PaidAt.Year<2000
            || !input.BankPaymentVerified || input.Amount<=0 || decimal.Truncate(input.Amount)!=input.Amount || input.Evidence==null
            || input.Allocations==null || input.Allocations.Length is <1 or >200 || input.Allocations.Any(a=>a==null||a.Amount<=0||decimal.Truncate(a.Amount)!=a.Amount)
            || input.Allocations.Select(a=>a.ChargeId).Distinct().Count()!=input.Allocations.Length || input.Allocations.Sum(a=>a.Amount)!=input.Amount)
            throw new BusinessException("Cần kỳ thanh toán, số tiền khớp phân bổ, ảnh chứng từ và xác nhận đã thanh toán.");
        CarrierCodRules.Evidence(input.Evidence.Content,input.Evidence.ContentType,input.Evidence.FileName);
        var hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(input))));
        await using var tx=await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);
        var old=await store.Set<CarrierFeePayment>().SingleOrDefaultAsync(p=>p.Id==input.Id,ct);
        if(old!=null){if(old.RequestHash!=hash)throw new BusinessException("Mã thanh toán đã dùng cho nội dung khác.",409);return old.Id;}
        var reference=input.BankReference.Trim();
        if(await store.Set<CarrierFeePayment>().AnyAsync(p=>p.BankReference==reference,ct)
            || await store.Set<ShopLedgerEntry>().AnyAsync(e=>e.Reference=="carrier-cash:"+reference,ct))
            throw new BusinessException("Mã chuyển khoản phí đã được ghi nhận.",409);
        var paidAt=input.PaidAt.ToUniversalTime();
        await EnsureCarrierCashAvailableAsync(false,input.Amount,paidAt,ct,true);
        var lines=new List<CarrierFeeLine>();
        foreach(var line in input.Allocations.OrderBy(a=>a.ChargeId))
        {
            MarketplaceMoneyRules.Money(line.Amount);
            // Serialise competing payments before reading the remaining fee.
            await store.Set<ShippingCharge>().Where(c=>c.Id==line.ChargeId).ExecuteUpdateAsync(s=>s.SetProperty(c=>c.CashPaidAmount,c=>c.CashPaidAmount),ct);
            var charge=await store.Set<ShippingCharge>().AsNoTracking().SingleOrDefaultAsync(c=>c.Id==line.ChargeId,ct)??throw new BusinessException("Không tìm thấy khoản phí.",404);
            var shipment=await store.Set<Shipment>().AsNoTracking().SingleAsync(s=>s.Id==charge.ShipmentId,ct);
            var fee=await ShippingChargeRules.Fees(store).AsNoTracking().SingleAsync(f=>f.Charge.Id==charge.Id,ct);
            if(shipment.Carrier!="GHN" || charge.Payer is "CARRIER" || charge.StoreId==null || fee.At==null
                || CommerceRules.VietnamDate(fee.At.Value)>input.To || line.Amount>fee.Amount-charge.OffsetAmount-charge.CashPaidAmount)
                throw new BusinessException("Phí chưa phát sinh, chưa rõ trách nhiệm, ngoài kỳ hoặc vượt số còn phải trả.",409);
            await MarketplaceLedger.CoordinateAsync(store,charge.StoreId.Value,ct);
            await store.Set<ShippingCharge>().Where(c=>c.Id==charge.Id).ExecuteUpdateAsync(s=>s
                .SetProperty(c=>c.ActualAmount,c=>c.ActualAmount??fee.Amount)
                .SetProperty(c=>c.ActualConfirmedAt,c=>c.ActualConfirmedAt??fee.At)
                .SetProperty(c=>c.CashPaidAmount,c=>c.CashPaidAmount+line.Amount),ct);
            MarketplaceLedger.Post(store,charge.StoreId.Value,"CARRIER_CASH",0,$"carrier-fee:{input.Id}:{charge.Id}",input.Reason,cash:-line.Amount,actor:actor,sourceId:charge.Id);
            lines.Add(new(charge.Id,shipment.TrackingCode,charge.Kind,line.Amount));
        }
        // CreatedAt is the effective cash date in existing finance reporting; the payment
        // document and audit retain the actual recording time and actor separately.
        foreach(var entry in store.Set<ShopLedgerEntry>().Local.Where(e=>e.Reference.StartsWith($"carrier-fee:{input.Id}:")))entry.CreatedAt=paidAt;
        store.Set<CarrierFeePayment>().Add(new(){Id=input.Id,RequestHash=hash,From=input.From,To=input.To,Amount=input.Amount,BankReference=reference,PaidAt=paidAt,
            Reason=input.Reason.Trim(),AllocationsJson=JsonSerializer.Serialize(lines),FileName=Path.GetFileName(input.Evidence.FileName),ContentType=input.Evidence.ContentType,
            Content=input.Evidence.Content,ActorAccountId=actor});
        Audit(actor,"CARRIER_FEE_PAYMENT_RECORDED",input.Id,"CarrierFeePayment");await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return input.Id;
    }

    public async Task<CarrierFeePaymentDetail> FeePaymentAsync(Guid actor,Guid id,CancellationToken ct)
    {
        await RequireAdminAsync(actor,ct);
        var payment=await (from p in store.Set<CarrierFeePayment>().AsNoTracking() join a in store.Set<Account>() on p.ActorAccountId equals a.Id
            where p.Id==id select new{p.Id,p.From,p.To,p.Amount,p.BankReference,p.PaidAt,p.Reason,p.FileName,p.ActorAccountId,ActorName=a.Email,p.CreatedAt,p.AllocationsJson}).SingleOrDefaultAsync(ct)
            ??throw new BusinessException("Không tìm thấy chứng từ thanh toán phí.",404);
        return new(payment.Id,payment.From,payment.To,payment.Amount,payment.BankReference,payment.PaidAt,payment.Reason,payment.FileName,payment.ActorAccountId,payment.ActorName,payment.CreatedAt,
            JsonSerializer.Deserialize<CarrierFeeLine[]>(payment.AllocationsJson)??[]);
    }
    public async Task<CarrierPaymentProof> FeePaymentEvidenceAsync(Guid actor,Guid id,CancellationToken ct)
    {
        await RequireAdminAsync(actor,ct);
        var proof=await store.Set<CarrierFeePayment>().AsNoTracking().Where(p=>p.Id==id).Select(p=>new CarrierPaymentProof(p.FileName,p.ContentType,p.Content)).SingleOrDefaultAsync(ct)
            ??throw new BusinessException("Không tìm thấy ảnh thanh toán phí.",404);
        Audit(actor,"VIEW_CARRIER_FEE_PAYMENT_EVIDENCE",id,"CarrierFeePayment");await store.SaveChangesAsync(ct);return proof;
    }
}
