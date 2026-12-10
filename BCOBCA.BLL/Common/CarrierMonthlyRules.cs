using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Common;

public static class CarrierMonthlyRules
{
    public static DateTimeOffset Start(DateOnly month)=>new DateTimeOffset(month.ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(7)).ToUniversalTime();
    public static DateOnly CurrentMonth(DateTimeOffset at){var day=CommerceRules.VietnamDate(at);return new(day.Year,day.Month,1);}
    public static Task<CarrierMonthlyClosing?> LatestAsync(ICommerceStore store,CancellationToken ct)=>store.Set<CarrierMonthlyClosing>().AsNoTracking().OrderByDescending(c=>c.Month).FirstOrDefaultAsync(ct);
    public static Task<bool> IsClosedAsync(ICommerceStore store,DateTimeOffset at,CancellationToken ct)
    {var month=CurrentMonth(at);return store.Set<CarrierMonthlyClosing>().AnyAsync(c=>c.Month>=month,ct);}

    // Cash and legacy offsets are counted once, on actual movement dates.
    public static async Task<decimal> SettledAsync(ICommerceStore store,bool cod,DateTimeOffset from,DateTimeOffset through,CancellationToken ct)
    {
        from=from.ToUniversalTime();through=through.ToUniversalTime();
        if(cod)return await store.Set<PlatformReceipt>().Where(r=>r.Source=="COD"&&r.ReceivedAt>=from&&r.ReceivedAt<=through).SumAsync(r=>r.Amount,ct)
            +await CarrierPeriodCashRules.CodReceipts(store).Where(r=>r.ReceivedAt>=from&&r.ReceivedAt<=through).SumAsync(r=>r.Amount,ct);
        return -await store.Set<ShopLedgerEntry>().Where(e=>e.Type=="CARRIER_CASH"&&e.CreatedAt>=from&&e.CreatedAt<=through).SumAsync(e=>e.CashAmount,ct)
            +await store.Set<CarrierChargeAllocation>().Where(a=>a.OccurredAt>=from&&a.OccurredAt<=through).SumAsync(a=>a.Amount,ct)
            +await CarrierPeriodCashRules.FeePayments(store).Where(p=>p.PaidAt>=from&&p.PaidAt<=through).SumAsync(p=>p.Amount,ct);
    }

    public static async Task<decimal> ClosedDebtAsync(ICommerceStore store,CarrierMonthlyClosing closing,bool cod,DateTimeOffset at,CancellationToken ct)
        =>(cod?closing.CodBalance:closing.FeeBalance)-await SettledAsync(store,cod,Start(closing.Month.AddMonths(1)),at,ct);

    public static async Task<CarrierMonthlyPositionDto> PositionAsync(ICommerceStore store,DateTimeOffset now,CancellationToken ct)
    {
        now=now.ToUniversalTime();var month=CurrentMonth(now);var start=Start(month);
        var closing=await LatestAsync(store,ct);
        var cod=await CarrierPeriodCashRules.OutstandingAsync(store,true,now,ct);var fees=await CarrierPeriodCashRules.OutstandingAsync(store,false,now,ct);
        var currentCod=await CarrierCollectionRules.Rows(store).Where(c=>c.At>=start&&c.At<=now).SumAsync(c=>c.Amount,ct);
        var currentFees=await CarrierPeriodCashRules.Charges(store).Where(f=>f.At>=start&&f.At<=now).SumAsync(f=>f.Amount-f.CarrierCost,ct);
        var closedCod=closing==null?0:await ClosedDebtAsync(store,closing,true,now,ct);
        var closedFees=closing==null?0:await ClosedDebtAsync(store,closing,false,now,ct);
        var through=start.AddTicks(-10);
        var nextCod=await CarrierPeriodCashRules.OutstandingAsync(store,true,through,ct);var nextFees=await CarrierPeriodCashRules.OutstandingAsync(store,false,through,ct);
        var carryCod=closing==null?0:await ClosedDebtAsync(store,closing,true,through,ct);var carryFees=closing==null?0:await ClosedDebtAsync(store,closing,false,through,ct);
        var history=await store.Set<CarrierMonthlyClosing>().AsNoTracking().OrderByDescending(c=>c.Month).Take(24)
            .Select(c=>new CarrierClosingDto(c.Month,c.CodBalance,c.FeeBalance,c.ClosedAt)).ToArrayAsync(ct);
        return new(month,closing?.Month,closing?.Month==month.AddMonths(-1)?null:month.AddMonths(-1),
            closing?.CodBalance??0,closing?.FeeBalance??0,(closing?.CodBalance??0)-closedCod,(closing?.FeeBalance??0)-closedFees,
            closedCod,closedFees,cod-closedCod-currentCod,fees-closedFees-currentFees,currentCod,currentFees,cod,fees,nextCod,nextFees,carryCod,carryFees,history);
    }
}
