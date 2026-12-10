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
    private static string PeriodRequestHash<T>(T input)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(input))));
    private static void CarrierPeriodInput(Guid id,DateOnly from,DateOnly to,decimal amount,DateTimeOffset at,bool verified)
    {
        MarketplaceMoneyRules.Money(amount);Occurred(at);
        if(id==Guid.Empty||from.Year<2000||from>to||to>CommerceRules.VietnamDate(DateTimeOffset.UtcNow)||to.DayNumber-from.DayNumber>92
            ||amount<=0||decimal.Truncate(amount)!=amount||!verified||at.Year<2000||CommerceRules.VietnamDate(at)<to)
            throw new BusinessException("Cần kỳ đối soát hợp lệ, số tiền nguyên đồng, ngày nhận/trả không trước cuối kỳ và xác nhận giao dịch ngân hàng.");
    }
    private async Task EnsureCarrierCashAvailableAsync(bool cod,decimal amount,DateTimeOffset at,CancellationToken ct,bool onlyWithPeriodCash=false)
    {
        if(onlyWithPeriodCash){
            var closing=await CarrierMonthlyRules.LatestAsync(store,ct);
            if(closing!=null){
                if(at<CarrierMonthlyRules.Start(closing.Month.AddMonths(1))
                    ||amount>Math.Min(await CarrierMonthlyRules.ClosedDebtAsync(store,closing,cod,at,ct),await CarrierMonthlyRules.ClosedDebtAsync(store,closing,cod,DateTimeOffset.UtcNow.AddMinutes(5),ct)))
                    throw new BusinessException("Giao dịch vượt nợ GHN đã chốt hoặc có ngày ngân hàng trước kỳ thanh toán.",409);
            }
            else if(!(cod?await CarrierPeriodCashRules.CodReceipts(store).AnyAsync(ct):await CarrierPeriodCashRules.FeePayments(store).AnyAsync(ct)))return;
        }
        var remaining=await CarrierPeriodCashRules.OutstandingAsync(store,cod,at,ct);
        var current=await CarrierPeriodCashRules.OutstandingAsync(store,cod,DateTimeOffset.UtcNow.AddMinutes(5),ct);
        if(amount>Math.Min(remaining,current))throw new BusinessException(cod?"Số tiền nhận vượt COD còn phải thu GHN. Tải lại công nợ để kiểm tra.":"Số tiền trả vượt phí còn phải trả GHN. Tải lại công nợ để kiểm tra.",409);
    }

    public async Task<Guid> RecordPeriodCodReceiptAsync(Guid actor,CarrierPeriodReceiptInput input,CancellationToken ct)
    {
        Reference(input.BankReference);Reason(input.Note);CarrierPeriodInput(input.Id,input.From,input.To,input.Amount,input.ReceivedAt,input.BankCreditVerified);
        await using var tx=await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);
        var hash=PeriodRequestHash(input);var old=await store.Set<CarrierCodTransfer>().SingleOrDefaultAsync(t=>t.Id==input.Id,ct);
        if(old!=null){if(!old.IsPeriodReceipt||old.RequestHash!=hash)throw new BusinessException("Mã ghi nhận đã dùng cho nội dung khác.",409);return old.Id;}
        var reference=input.BankReference.Trim();
        if(await store.Set<CarrierCodTransfer>().AnyAsync(t=>t.BankReference==reference,ct)
            ||await store.Set<CarrierReconciliation>().AnyAsync(t=>t.BankReference==reference&&t.Status=="CONFIRMED",ct)
            ||await store.Set<PlatformReceipt>().AnyAsync(t=>t.Reference==reference,ct))throw new BusinessException("Mã giao dịch ngân hàng đã được ghi nhận.",409);
        await EnsureClosedCarrierCashAsync(true,input.From,input.To,input.Amount,input.ReceivedAt,ct);
        var transfer=new CarrierCodTransfer{Id=input.Id,IsPeriodReceipt=true,RequestHash=hash,Code="COD"+input.Id.ToString("N")[..20].ToUpperInvariant(),
            From=input.From,To=input.To,Amount=input.Amount,BankReference=reference,ReceivedAt=input.ReceivedAt.ToUniversalTime(),Status="CONFIRMED",Note=input.Note.Trim(),CreatedBy=actor};
        store.Set<CarrierCodTransfer>().Add(transfer);CodEvent(actor,input.Id,"PERIOD_RECEIPT_RECORDED",input.Note.Trim());
        Audit(actor,"CARRIER_PERIOD_COD_RECEIVED",input.Id,"CarrierCodTransfer");
        await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return input.Id;
    }

    public async Task<Guid> RecordPeriodFeePaymentAsync(Guid actor,CarrierPeriodFeeInput input,CancellationToken ct)
    {
        Reference(input.BankReference);Reason(input.Reason);CarrierPeriodInput(input.Id,input.From,input.To,input.Amount,input.PaidAt,input.BankPaymentVerified);
        if(input.Evidence==null)throw new BusinessException("Cần ảnh chứng từ thanh toán phí GHN.");
        CarrierCodRules.Evidence(input.Evidence.Content,input.Evidence.ContentType,input.Evidence.FileName);
        await using var tx=await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);
        var hash=PeriodRequestHash(input);var old=await store.Set<CarrierFeePayment>().SingleOrDefaultAsync(p=>p.Id==input.Id,ct);
        if(old!=null){if(!old.IsPeriodPayment||old.RequestHash!=hash)throw new BusinessException("Mã thanh toán đã dùng cho nội dung khác.",409);return old.Id;}
        var reference=input.BankReference.Trim();
        if(await store.Set<CarrierFeePayment>().AnyAsync(p=>p.BankReference==reference,ct)||await store.Set<ShopLedgerEntry>().AnyAsync(p=>p.Reference=="carrier-cash:"+reference,ct))throw new BusinessException("Mã chuyển khoản phí đã được ghi nhận.",409);
        await EnsureClosedCarrierCashAsync(false,input.From,input.To,input.Amount,input.PaidAt,ct);
        store.Set<CarrierFeePayment>().Add(new(){Id=input.Id,IsPeriodPayment=true,RequestHash=hash,From=input.From,To=input.To,Amount=input.Amount,
            BankReference=reference,PaidAt=input.PaidAt.ToUniversalTime(),Reason=input.Reason.Trim(),AllocationsJson="[]",FileName=Path.GetFileName(input.Evidence.FileName),
            ContentType=input.Evidence.ContentType,Content=input.Evidence.Content,ActorAccountId=actor});
        Audit(actor,"CARRIER_PERIOD_FEE_PAID",input.Id,"CarrierFeePayment");await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return input.Id;
    }
}
