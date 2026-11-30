using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class AdminFinanceService(ICommerceStore store,MarketplaceLedgerService ledger)
{
    private static (DateTimeOffset From,DateTimeOffset End,DateTimeOffset AsOf) Range(FinancePeriod q)
    {
        var now = DateTimeOffset.UtcNow;
        if (q.From.Year < 2000 || q.From > q.To || q.To > CommerceRules.VietnamDate(now) || q.To.DayNumber-q.From.DayNumber > 92
            || q.Page is < 1 or > 100000 || q.PageSize is < 1 or > 50 || q.Search?.Length > 200 || q.Status?.Length > 40) throw new BusinessException("Khoảng ngày tối đa 93 ngày và phân trang không hợp lệ.");
        var from = new DateTimeOffset(q.From.ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(7)).ToUniversalTime();
        var end = new DateTimeOffset(q.To.AddDays(1).ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(7)).ToUniversalTime();
        return (from,end,end < now ? end : now);
    }
    private sealed class EarningAt
    {
        public Guid StoreId { get; init; }
        public Guid OrderId { get; init; }
        public decimal Net { get; init; }
        public bool Pending { get; init; }
        public bool Disputed { get; init; }
    }
    private IQueryable<EarningAt> EarningsAt(DateTimeOffset at)
    {
        var disputed = (from r in store.Set<Refund>() join p in store.Set<Payment>() on r.PaymentId equals p.Id
                        where r.CreatedAt < at && (r.ClosedAt == null || r.ClosedAt >= at) select p.OrderId)
            .Concat(store.Set<OrderComplaint>().Where(c => c.CreatedAt < at && (c.ResolvedAt == null || c.ResolvedAt >= at)).Select(c => c.OrderId));
        return from s in store.Set<SellerSettlement>() join o in store.Set<SellerOrder>() on s.SellerOrderId equals o.Id
               where s.StoreId != null && s.CreatedAt < at
               let reversed = store.Set<SettlementRefundAllocation>().Where(a => a.SettlementId == s.Id && a.CreatedAt < at).Sum(a => (decimal?)a.NetAmount) ?? 0
               let legacyCancelled = s.Status == "CANCELLED" && !store.Set<SettlementRefundAllocation>().Any(a => a.SettlementId == s.Id)
                    && (from r in store.Set<Refund>() join p in store.Set<Payment>() on r.PaymentId equals p.Id where p.OrderId == o.OrderId && r.CompletedAt < at select r.Id).Any()
               select new EarningAt { StoreId = s.StoreId!.Value,OrderId = o.OrderId,Net = legacyCancelled ? 0 : s.NetAmount-reversed,
                   Pending = (s.SettledAt == null || s.SettledAt >= at) && !(s.Status == "PAID" && s.PaidAt < at),Disputed = disputed.Contains(o.OrderId) };
    }
    private IQueryable<FinanceShopBalanceDto> ShopBalances(DateTimeOffset at)
    {
        var earnings = EarningsAt(at);
        return from shop in store.Set<Store>().IgnoreQueryFilters()
               where shop.StoreType == 1
               let posted = store.Set<ShopLedgerEntry>().Where(l => l.StoreId == shop.Id && l.CreatedAt < at).Sum(l => (decimal?)l.Amount) ?? 0
               let legacyDebt = (from a in store.Set<SellerSettlementAdjustment>() join s in store.Set<SellerSettlement>() on a.SellerSettlementId equals s.Id
                                 where s.StoreId == shop.Id && a.CreatedAt < at select (decimal?)a.Amount
                                     - (store.Set<SellerSettlementRecovery>().Where(r => r.AdjustmentId == a.Id && r.CreatedAt < at).Sum(r => (decimal?)r.Amount) ?? 0)).Sum() ?? 0
               let net = posted-legacyDebt
               let returnHolds = store.Set<ShopLedgerEntry>().Where(l => l.StoreId == shop.Id && l.CreatedAt < at && (l.Type == "RETURN_HOLD" || l.Type == "RETURN_RELEASE")).Sum(l => (decimal?)-l.Amount) ?? 0
               let reserved = store.Set<ShopWithdrawal>().Where(w => w.StoreId == shop.Id && w.CreatedAt < at && (w.CompletedAt == null || w.CompletedAt >= at)).Sum(w => (decimal?)w.Amount) ?? 0
               select new FinanceShopBalanceDto { StoreId = shop.Id, StoreName = shop.Name, Available = net > 0 ? net : 0, Pending = earnings.Where(e => e.StoreId == shop.Id && e.Pending).Sum(e => (decimal?)e.Net) ?? 0, Disputed = (earnings.Where(e => e.StoreId == shop.Id && e.Pending && e.Disputed).Sum(e => (decimal?)e.Net) ?? 0)+returnHolds, Reserved = reserved, Paid = (store.Set<ShopWithdrawal>().Where(w => w.StoreId == shop.Id && w.Status == "PAID" && w.CompletedAt < at).Sum(w => (decimal?)w.Amount) ?? 0)
                    + (store.Set<SellerSettlement>().Where(s => s.StoreId == shop.Id && s.Status == "PAID" && s.PaidAt < at).Sum(s => (decimal?)s.PaidAmount) ?? 0), Debt = net+returnHolds+reserved < 0 ? -(net+returnHolds+reserved) : 0 };
    }
    public async Task<FinanceOverviewDto> OverviewAsync(Guid actor,FinancePeriod q,CancellationToken ct)
    {
        var (from,end,at) = Range(q);await using var tx = await store.BeginTransactionAsync(ct);await ledger.RequireAdminAsync(actor,ct);
        var payments = store.Set<Payment>().AsNoTracking();var receipts = store.Set<PlatformReceipt>().AsNoTracking();var postings = store.Set<ShopLedgerEntry>().AsNoTracking();
        var settlements = store.Set<SellerSettlement>().AsNoTracking();var refunds = store.Set<Refund>().AsNoTracking();var charges = store.Set<ShippingCharge>().AsNoTracking();
        var batches = store.Set<CarrierReconciliation>().AsNoTracking();var adjustments = store.Set<SettlementRefundAllocation>().AsNoTracking();
        var collected = payments.Where(p => p.PaidAt >= from && p.PaidAt < end);
        var posted = postings.Where(l => l.CreatedAt >= from && l.CreatedAt < end);
        var actualFees = charges.Where(c => c.ActualConfirmedAt >= from && c.ActualConfirmedAt < end);
        var matured = settlements.Where(s => s.SettledAt >= from && s.SettledAt < end);
        var period = new Dictionary<string,decimal>
        {
            ["customerPaid"] = await collected.SumAsync(p => p.Amount,ct),
            ["onlinePaid"] = await collected.Where(p => p.PaymentMethod != "COD").SumAsync(p => p.Amount,ct),
            ["codCollected"] = await CarrierCollections().Where(c=>c.At>=from&&c.At<end).SumAsync(c=>c.Amount,ct),
            ["onlineCashReceived"] = await receipts.Where(r => r.Source == "ONLINE" && r.ReceivedAt >= from && r.ReceivedAt < end).SumAsync(r => r.CashAmount,ct),
            ["codCashReceived"] = await receipts.Where(r => r.Source == "COD" && r.ReceivedAt >= from && r.ReceivedAt < end).SumAsync(r => r.CashAmount,ct),
            ["codMatchedGross"] = await receipts.Where(r => r.Source == "COD" && r.ReceivedAt >= from && r.ReceivedAt < end).SumAsync(r => r.Amount,ct),
            ["carrierFeesOffset"] = await store.Set<CarrierChargeAllocation>().Where(a => a.OccurredAt >= from && a.OccurredAt < end).SumAsync(a => a.Amount,ct),
            ["shopSettled"] = await posted.Where(l => l.Type == "SETTLEMENT_CREDIT").SumAsync(l => l.Amount,ct),
            ["shopPaid"] = -(await posted.Where(l => l.Type == "WITHDRAW_PAID").SumAsync(l => l.CashAmount,ct))
                + await settlements.Where(s => s.Status == "PAID" && s.PaidAt >= from && s.PaidAt < end).SumAsync(s => s.PaidAmount,ct),
            ["refundPaid"] = await refunds.Where(r => r.Status == "COMPLETED" && r.CompletedAt >= from && r.CompletedAt < end).SumAsync(r => r.Amount,ct),
            ["carrierCashPaid"] = -(await posted.Where(l => l.Type == "CARRIER_CASH").SumAsync(l => l.CashAmount,ct)),
            ["shippingFees"] = await actualFees.Where(c => c.Kind == "OUTBOUND").SumAsync(c => c.ActualAmount ?? 0,ct),
            ["shippingTotal"] = await actualFees.SumAsync(c => c.ActualAmount ?? 0,ct),
            ["failedReturnFees"] = await actualFees.Where(c => c.Kind == "RETURN_TO_SENDER").SumAsync(c => c.ActualAmount ?? 0,ct),
            ["customerReturnFees"] = await actualFees.Where(c => c.Kind == "CUSTOMER_RETURN").SumAsync(c => c.ActualAmount ?? 0,ct),
            ["otherShippingFees"] = await actualFees.Where(c => c.Kind != "OUTBOUND" && c.Kind != "RETURN_TO_SENDER" && c.Kind != "CUSTOMER_RETURN").SumAsync(c => c.ActualAmount ?? 0,ct),
            ["platformShippingCost"] = await actualFees.Where(c => c.Payer == "PLATFORM").SumAsync(c => c.ActualAmount ?? 0,ct),
            ["shopShippingCost"] = await actualFees.Where(c => c.Payer == "SHOP").SumAsync(c => c.ActualAmount ?? 0,ct),
            ["customerShippingCost"] = await actualFees.Where(c => c.Payer == "CUSTOMER").SumAsync(c => c.ActualAmount ?? 0,ct),
            ["carrierShippingCost"] = await actualFees.Where(c => c.Payer == "CARRIER").SumAsync(c => c.ActualAmount ?? 0,ct),
            ["platformFee"] = (await matured.SumAsync(s => s.FeeAmount,ct))
                - (await (from a in adjustments join s in matured on a.SettlementId equals s.Id where a.CreatedAt <= s.SettledAt select (decimal?)a.FeeAmount).SumAsync(ct) ?? 0)
                - (await (from a in adjustments join s in settlements on a.SettlementId equals s.Id where s.SettledAt < a.CreatedAt && a.CreatedAt >= @from && a.CreatedAt < end select (decimal?)a.FeeAmount).SumAsync(ct) ?? 0),
            ["compensationReceived"] = await store.Set<CarrierCompensation>().Where(c => c.Status=="PAID" && c.ReceivedAt>=from && c.ReceivedAt<end).SumAsync(c => c.ApprovedAmount??0,ct),
            ["platformVoucherSubsidy"] = await matured.SumAsync(s => s.PlatformVoucherSubsidy,ct)
                - (await (from a in adjustments join s in matured on a.SettlementId equals s.Id where a.CreatedAt <= s.SettledAt select (decimal?)a.PlatformVoucherSubsidy).SumAsync(ct) ?? 0)
                - (await (from a in adjustments join s in settlements on a.SettlementId equals s.Id where s.SettledAt < a.CreatedAt && a.CreatedAt >= @from && a.CreatedAt < end select (decimal?)a.PlatformVoucherSubsidy).SumAsync(ct) ?? 0),
            ["debtRecovered"] = -(await posted.Where(l => l.Type == "LEGACY_DEBT_RECOVERY").SumAsync(l => l.Amount,ct)) + await posted.Where(l => l.Type == "DEBT_OFFSET").SumAsync(l => l.OffsetAmount,ct),
            ["reconciliationExceptions"] = await batches.Where(b => b.Status == "EXCEPTION" && b.OccurredAt >= from && b.OccurredAt < end).CountAsync(ct)
        };
        var shops = ShopBalances(at);
        var codPaid = await CarrierCollections().Where(c=>c.At<at).SumAsync(c=>c.Amount,ct);
        var codMatched = await receipts.Where(r => r.Source == "COD" && r.ReceivedAt < at).SumAsync(r => r.Amount,ct);
        var accruedFees = charges.Where(c => c.ActualConfirmedAt < at && c.Payer != "CARRIER");
        var cost = await accruedFees.SumAsync(c => c.ActualAmount ?? 0,ct);
        var offsets = await store.Set<CarrierChargeAllocation>().Where(a => a.OccurredAt < at).SumAsync(a => a.Amount,ct);
        var cashCost = -await postings.Where(l => l.Type == "CARRIER_CASH" && l.CreatedAt < at).SumAsync(l => l.CashAmount,ct);
        var balances = new Dictionary<string,decimal>
        {
            ["shopAvailable"] = await shops.SumAsync(s => s.Available,ct),["shopPending"] = await shops.SumAsync(s => s.Pending,ct),
            ["shopDisputed"] = await shops.SumAsync(s => s.Disputed,ct),["withdrawalReserved"] = await shops.SumAsync(s => s.Reserved,ct),
            ["shopDebt"] = await shops.SumAsync(s => s.Debt,ct),["codReceivable"] = Math.Max(0,codPaid-codMatched),
            ["carrierPayable"] = Math.Max(0,cost-offsets-cashCost),
            ["refundPending"] = await refunds.Where(r => r.CreatedAt < at && (r.ClosedAt == null || r.ClosedAt >= at)).SumAsync(r => r.Amount,ct),
            ["unverifiedShippingFees"] = await charges.Where(c => c.CreatedAt < at && (c.ActualConfirmedAt == null || c.ActualConfirmedAt >= at)).SumAsync(c => c.EstimatedAmount,ct)
        };
        balances["compensationPending"] = await store.Set<CarrierCompensation>().Where(c => c.CreatedAt<at && (c.ResolvedAt==null || c.ResolvedAt>=at || c.Status=="APPROVED" || c.ReceivedAt>=at)).SumAsync(c => c.ResolvedAt < at ? c.ApprovedAmount ?? c.ClaimedAmount : c.ClaimedAmount,ct);
        // Group at the database boundary, never from a paginated screen.
        var paidDays = await collected.GroupBy(p => p.PaidAt!.Value.AddHours(7).Date).Select(g => new { Day = g.Key,Amount = g.Sum(p => p.Amount) }).ToArrayAsync(ct);
        var receiptDays = await receipts.Where(r => r.ReceivedAt >= from && r.ReceivedAt < end).GroupBy(r => r.ReceivedAt.AddHours(7).Date).Select(g => new { Day = g.Key,Amount = g.Sum(r => r.CashAmount) }).ToArrayAsync(ct);
        var compensationDays = await store.Set<CarrierCompensation>().Where(c=>c.Status=="PAID"&&c.ReceivedAt>=from&&c.ReceivedAt<end).GroupBy(c=>c.ReceivedAt!.Value.AddHours(7).Date).Select(g=>new{Day=g.Key,Amount=g.Sum(c=>c.ApprovedAmount??0)}).ToArrayAsync(ct);
        var cashDays = await posted.GroupBy(l => l.CreatedAt.AddHours(7).Date).Select(g => new { Day = g.Key,Shop = -g.Where(l => l.Type == "WITHDRAW_PAID").Sum(l => l.CashAmount),Shipping = -g.Where(l => l.Type == "CARRIER_CASH").Sum(l => l.CashAmount) }).ToArrayAsync(ct);
        var refundDays = await refunds.Where(r => r.Status == "COMPLETED" && r.CompletedAt >= from && r.CompletedAt < end).GroupBy(r => r.CompletedAt!.Value.AddHours(7).Date).Select(g => new { Day = g.Key,Amount = g.Sum(r => r.Amount) }).ToArrayAsync(ct);
        var daily = Enumerable.Range(0,q.To.DayNumber-q.From.DayNumber+1).Select(i => {
            var day = q.From.AddDays(i);var key = day.ToDateTime(TimeOnly.MinValue);
            return new FinanceDayDto(day.ToString("yyyy-MM-dd"),paidDays.FirstOrDefault(d => d.Day == key)?.Amount ?? 0,(receiptDays.FirstOrDefault(d => d.Day == key)?.Amount ?? 0)+(compensationDays.FirstOrDefault(d=>d.Day==key)?.Amount??0),cashDays.FirstOrDefault(d => d.Day == key)?.Shop ?? 0,cashDays.FirstOrDefault(d => d.Day == key)?.Shipping ?? 0,refundDays.FirstOrDefault(d => d.Day == key)?.Amount ?? 0);
        }).ToArray();
        var recent = await RecordsSource("TRANSACTIONS",at).Where(r => r.CreatedAt >= from && r.CreatedAt < end).OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id).Take(6).ToArrayAsync(ct);
        await tx.CommitAsync(ct);
        return new(q.From.ToString("yyyy-MM-dd"),q.To.ToString("yyyy-MM-dd"),at,period,balances,daily,recent,
            ["Shop được cộng số dư sau 7 ngày từ giao thành công khi khách đã thanh toán và không còn tranh chấp; không chờ GHN chuyển COD. Công nợ COD đối soát riêng theo đợt.","Số phát sinh tính trong kỳ; số dư tính đến cuối kỳ đã chọn. Tiền tranh chấp gồm khoản chưa quyết toán và khoản tạm giữ từ doanh thu đã vào số dư.","Cổng thanh toán online và xác minh chuyển khoản tự động chưa được cấu hình trong dự án; biên nhận, đối soát và chi tiền hiện cần chứng từ do admin xác nhận."]);
    }
}
