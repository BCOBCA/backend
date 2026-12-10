using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class MarketplaceLedgerService
{
    public async Task CloseCarrierMonthAsync(Guid actor,CloseCarrierMonthInput input,CancellationToken ct)
    {
        var current=CarrierMonthlyRules.CurrentMonth(DateTimeOffset.UtcNow);
        if(input.Month.Year<2000||input.Month.Day!=1||input.Month>=current)throw new BusinessException("Chỉ chốt tháng đã kết thúc theo giờ Việt Nam.",409);
        await using var tx=await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);
        // The same exclusive lock as financial closing serializes statements and writers.
        await store.Set<MarketplaceFinanceConfiguration>().Where(c=>c.Id==MarketplaceFinanceConfiguration.SingletonId)
            .ExecuteUpdateAsync(s=>s.SetProperty(c=>c.Revision,Guid.NewGuid()),ct);
        if(await store.Set<CarrierMonthlyClosing>().AnyAsync(c=>c.Month==input.Month,ct))return;
        var latest=await CarrierMonthlyRules.LatestAsync(store,ct);
        if(latest?.Month!=input.ExpectedClosedMonth||latest!=null&&input.Month<=latest.Month)
            throw new BusinessException("Kỳ chốt đã thay đổi. Tải lại công nợ trước khi chốt.",409);
        // PostgreSQL timestamps have microsecond precision. Exclude exactly next-month midnight.
        var through=CarrierMonthlyRules.Start(input.Month.AddMonths(1)).AddTicks(-10);
        var cod=await CarrierPeriodCashRules.OutstandingAsync(store,true,through,ct);
        var fees=await CarrierPeriodCashRules.OutstandingAsync(store,false,through,ct);
        if(cod!=input.ExpectedCodBalance||fees!=input.ExpectedFeeBalance)throw new BusinessException("Số liệu kỳ GHN đã thay đổi. Tải lại và kiểm tra bản chốt mới trước khi xác nhận.",409);
        store.Set<CarrierMonthlyClosing>().Add(new(){Month=input.Month,CodBalance=cod,FeeBalance=fees,ClosedByAccountId=actor});
        Audit(actor,"CLOSE_CARRIER_MONTH",Guid.Empty,details:new{input.Month,input.ExpectedClosedMonth,CodBalance=cod,FeeBalance=fees});
        await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }

    private async Task EnsureClosedCarrierCashAsync(bool cod,DateOnly from,DateOnly to,decimal amount,DateTimeOffset at,CancellationToken ct)
    {
        var closing=await CarrierMonthlyRules.LatestAsync(store,ct)
            ??throw new BusinessException("Cần chốt kỳ GHN trước khi ghi nhận thanh toán.",409);
        if(from!=closing.Month||to!=closing.Month.AddMonths(1).AddDays(-1)||at<CarrierMonthlyRules.Start(closing.Month.AddMonths(1)))
            throw new BusinessException("Giao dịch phải thuộc kỳ GHN đã chốt gần nhất, ngày ngân hàng từ đầu tháng tiếp theo. Tải lại công nợ.",409);
        var remaining=await CarrierMonthlyRules.ClosedDebtAsync(store,closing,cod,at,ct);
        var now=await CarrierMonthlyRules.ClosedDebtAsync(store,closing,cod,DateTimeOffset.UtcNow.AddMinutes(5),ct);
        if(amount>Math.Min(remaining,now))throw new BusinessException(cod?"Số tiền nhận vượt nợ COD đã chốt. Tiền thu hộ tháng hiện tại chưa đến kỳ thanh toán.":"Số tiền trả vượt nợ phí GHN đã chốt. Phí tháng hiện tại chưa đến kỳ thanh toán.",409);
        await EnsureCarrierCashAvailableAsync(cod,amount,at,ct);
    }
}
