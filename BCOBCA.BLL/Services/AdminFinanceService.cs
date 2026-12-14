using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class AdminFinanceService(ICommerceStore store,MarketplaceLedgerService ledger)
{
    private static IQueryable<Refund> OpenRefundsAt(IQueryable<Refund> refunds,DateTimeOffset at) => refunds
        .Where(r=>r.CreatedAt<at&&((r.ClosedAt??r.CompletedAt)==null||(r.ClosedAt??r.CompletedAt)>=at)
            &&(r.Status!="REJECTED"||r.ClosedAt>=at));
    private static (DateTimeOffset From,DateTimeOffset End,DateTimeOffset AsOf) Range(FinancePeriod q)
    {
        var now = DateTimeOffset.UtcNow;
        if (q.From.Year < 2000 || q.From > q.To || q.To > CommerceRules.VietnamDate(now) || q.To.DayNumber-q.From.DayNumber >= 366
            || q.Page is < 1 or > 100000 || q.PageSize is < 1 or > 50 || q.Search?.Length > 200 || q.Status?.Length > 40
            || q.Direction is not (null or "" or "ALL" or "IN" or "OUT") || q.TransactionType?.Length>40 || q.PaymentMethod?.Length>30)
            throw new BusinessException("Khoảng ngày tối đa một năm và bộ lọc/phân trang không hợp lệ.");
        var from = new DateTimeOffset(q.From.ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(7)).ToUniversalTime();
        var end = new DateTimeOffset(q.To.AddDays(1).ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(7)).ToUniversalTime();
        var at=q.AsOf??(end<now?end:now);
        if(at>now||at>end||at<from)throw new BusinessException("Thời điểm báo cáo không hợp lệ.");
        return (from,at,at);
    }
    private sealed class EarningAt
    {
        public Guid StoreId { get; init; }
        public Guid OrderId { get; init; }
        public decimal Net { get; init; }
        public bool Pending { get; init; }
        public bool Disputed { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
    }
    private IQueryable<EarningAt> EarningsAt(DateTimeOffset at)
    {
        var eligiblePayments=CarrierCollectionRules.EarnedPayments(store);
        var provisionalFunding=PlatformFeeRules.ProvisionalFundingOrderIds(store);
        var disputed = (from r in OpenRefundsAt(store.Set<Refund>(),at) join p in store.Set<Payment>() on r.PaymentId equals p.Id select p.OrderId)
            .Concat(store.Set<OrderComplaint>().Where(c => c.CreatedAt < at && (c.ResolvedAt == null || c.ResolvedAt >= at)).Select(c => c.OrderId));
        var recorded = from s in store.Set<SellerSettlement>() join o in store.Set<SellerOrder>() on s.SellerOrderId equals o.Id
               where s.StoreId != null && s.CreatedAt < at&&!provisionalFunding.Contains(o.OrderId)
                   &&store.Set<Order>().Any(order=>order.Id==o.OrderId&&order.DeliveredAt!=null&&(order.DeliveryPostedAt??order.DeliveredAt)<at)
                   &&eligiblePayments.Any(e=>e.Payment.OrderId==o.OrderId&&e.Payment.PaidAt<at&&(e.CollectedAt==null||e.CollectedAt<at))
               let reversed = store.Set<SettlementRefundAllocation>().Where(a => a.SettlementId == s.Id && a.CreatedAt < at).Sum(a => (decimal?)a.NetAmount) ?? 0
               let legacyCancelled = s.Status == "CANCELLED" && !store.Set<SettlementRefundAllocation>().Any(a => a.SettlementId == s.Id)
                    && (from r in store.Set<Refund>() join p in store.Set<Payment>() on r.PaymentId equals p.Id where p.OrderId == o.OrderId && r.CompletedAt < at select r.Id).Any()
               select new EarningAt { StoreId = s.StoreId!.Value,OrderId = o.OrderId,CreatedAt=s.CreatedAt,Net = legacyCancelled ? 0 : s.NetAmount-reversed,
                   Pending = (s.SettledAt == null || s.SettledAt >= at) && !(s.Status == "PAID" && s.PaidAt < at),Disputed = disputed.Contains(o.OrderId) };
        // Same snapshot-based preview as SettlementRecords; never creates an accrual or wallet credit.
        var previews = from seller in store.Set<SellerOrder>() join order in store.Set<Order>() on seller.OrderId equals order.Id
                       where seller.StoreId!=null&&order.DeliveredAt!=null&&(order.DeliveryPostedAt??order.DeliveredAt)<at&&order.PlatformFeeRateSnapshot!=null
                           &&!provisionalFunding.Contains(order.Id)
                           &&!store.Set<SellerSettlement>().Any(s=>s.SellerOrderId==seller.Id&&s.CreatedAt<at)
                           &&eligiblePayments.Any(e=>e.Payment.OrderId==order.Id&&e.Payment.PaidAt<at&&(e.CollectedAt==null||e.CollectedAt<at))
                       let gross=seller.TotalAmount+seller.PlatformVoucherSubsidy
                       select new EarningAt {StoreId=seller.StoreId!.Value,OrderId=order.Id,CreatedAt=(order.DeliveryPostedAt??order.DeliveredAt)!.Value,
                           Net=gross-Math.Round(gross*order.PlatformFeeRateSnapshot!.Value,2),Pending=true,Disputed=disputed.Contains(order.Id)};
        return recorded.Concat(previews);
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
               let reserved = store.Set<ShopWithdrawal>().Where(w => w.StoreId == shop.Id && w.CreatedAt < at && (w.CompletedAt == null || w.CompletedAt >= at)
                   &&!(w.Status=="REJECTED"&&w.ReviewedAt<at)).Sum(w => (decimal?)w.Amount) ?? 0
               select new FinanceShopBalanceDto { StoreId = shop.Id, StoreName = shop.Name, Available = net > 0 ? net : 0, Pending = earnings.Where(e => e.StoreId == shop.Id && e.Pending).Sum(e => (decimal?)e.Net) ?? 0, Disputed = (earnings.Where(e => e.StoreId == shop.Id && e.Pending && e.Disputed).Sum(e => (decimal?)e.Net) ?? 0)+returnHolds, Reserved = reserved, Paid = (store.Set<ShopWithdrawal>().Where(w => w.StoreId == shop.Id && w.Status == "PAID" && w.CompletedAt < at).Sum(w => (decimal?)(w.ActualCashAmount??w.Amount)) ?? 0)
                    + (store.Set<SellerSettlement>().Where(s => s.StoreId == shop.Id && s.Status == "PAID" && s.PaidAt < at).Sum(s => (decimal?)s.PaidAmount) ?? 0), Debt = net+returnHolds+reserved < 0 ? -(net+returnHolds+reserved) : 0 };
    }
    public async Task<FinanceOverviewDto> OverviewAsync(Guid actor,FinancePeriod q,CancellationToken ct)
    {
        await using var tx=await store.BeginTransactionAsync(ct);await ledger.RequireAdminAsync(actor,ct);
        q=q with {AsOf=Range(q).AsOf};
        var result=await ReadOverviewAsync(q,ct);await tx.CommitAsync(ct);return result;
    }
    private async Task<FinanceInsightsDto> OverviewWithInsightsAsync(Guid actor,FinancePeriod q,CancellationToken ct)
    {
        await using var tx=await store.BeginTransactionAsync(ct);await ledger.RequireAdminAsync(actor,ct);
        q=q with {AsOf=Range(q).AsOf};
        var overview=await ReadOverviewAsync(q,ct);var result=await BuildInsightsAsync(overview,q,ct);await tx.CommitAsync(ct);return result;
    }
    private async Task<FinanceOverviewDto> ReadOverviewAsync(FinancePeriod q,CancellationToken ct)
    {
        var (from,end,at) = Range(q);
        var payments = store.Set<Payment>().AsNoTracking();var receipts = store.Set<PlatformReceipt>().AsNoTracking();var postings = store.Set<ShopLedgerEntry>().AsNoTracking();
        var settlements = store.Set<SellerSettlement>().AsNoTracking();var refunds = store.Set<Refund>().AsNoTracking();var charges = ShippingChargeRules.Movements(store).AsNoTracking();
        var collectionSource=CarrierCollections();
        if(q.StoreId!=null){
            payments=payments.Where(p=>store.Set<OrderItem>().Any(i=>i.OrderId==p.OrderId&&i.StoreId==q.StoreId));
            receipts=receipts.Where(r=>payments.Any(p=>p.Id==r.PaymentId));postings=postings.Where(p=>p.StoreId==q.StoreId);
            settlements=settlements.Where(s=>s.StoreId==q.StoreId);refunds=refunds.Where(r=>payments.Any(p=>p.Id==r.PaymentId));charges=charges.Where(c=>c.Charge.StoreId==q.StoreId);
            collectionSource=collectionSource.Where(c=>payments.Any(p=>p.OrderId==c.OrderId));
        }
        if(q.PaymentMethod is not(null or "" or "ALL")){
            payments=payments.Where(p=>p.PaymentMethod==q.PaymentMethod);receipts=receipts.Where(r=>payments.Any(p=>p.Id==r.PaymentId));
            settlements=settlements.Where(s=>store.Set<SellerOrder>().Any(o=>o.Id==s.SellerOrderId&&payments.Any(p=>p.OrderId==o.OrderId)));
            charges=charges.Where(c=>store.Set<Shipment>().Any(s=>s.Id==c.Charge.ShipmentId&&payments.Any(p=>p.OrderId==s.OrderId)));refunds=refunds.Where(r=>payments.Any(p=>p.Id==r.PaymentId));
            collectionSource=collectionSource.Where(c=>payments.Any(p=>p.OrderId==c.OrderId));
        }
        var batches = store.Set<CarrierReconciliation>().AsNoTracking();
        var collected = payments.Where(p => p.PaidAt >= from && p.PaidAt < end&&(p.Status=="PAID"||p.Status=="PARTIALLY_REFUNDED"||p.Status=="REFUNDED"));
        var customerPayments=PaymentEvents().Where(r=>r.CreatedAt>=from&&r.CreatedAt<end&&payments.Any(p=>p.OrderId==r.OrderId));
        var posted = postings.Where(l => l.CreatedAt >= from && l.CreatedAt < end);
        var actualFees = charges.Where(c => c.At >= from && c.At < end);
        var economics=Filter("ECONOMICS",q);
        var cashSource = CashRecords();if(q.StoreId!=null)cashSource=cashSource.Where(r=>r.StoreId==q.StoreId);if(q.PaymentMethod is not(null or "" or "ALL"))cashSource=cashSource.Where(r=>r.PaymentMethod==q.PaymentMethod);
        var periodCash = cashSource.Where(r => r.CreatedAt >= from && r.CreatedAt < end);
        var period = new Dictionary<string,decimal>
        {
            ["customerPaid"] = await customerPayments.SumAsync(p=>p.Amount,ct),
            ["onlinePaid"] = await customerPayments.Where(p=>p.Type=="ONLINE_CAPTURE"||p.Type=="WALLET_PAYMENT").SumAsync(p=>p.Amount,ct),
            ["walletPaid"] = await customerPayments.Where(p=>p.Type=="WALLET_PAYMENT").SumAsync(p=>p.Amount,ct),
            ["codCollected"] = await customerPayments.Where(p=>p.Type=="COD_COLLECTION").SumAsync(p=>p.Amount,ct),
            ["onlineCashReceived"] = await receipts.Where(r => r.Source == "ONLINE" && r.ReceivedAt >= from && r.ReceivedAt < end).SumAsync(r => r.CashAmount,ct),
            ["codCashReceived"] = await receipts.Where(r => r.Source == "COD" && r.ReceivedAt >= from && r.ReceivedAt < end).SumAsync(r => r.CashAmount,ct),
            ["codMatchedGross"] = await receipts.Where(r => r.Source == "COD" && r.ReceivedAt >= from && r.ReceivedAt < end).SumAsync(r => r.Amount,ct),
            ["carrierFeesOffset"] = await store.Set<CarrierChargeAllocation>().Where(a => a.OccurredAt >= from && a.OccurredAt < end).SumAsync(a => a.Amount,ct),
            ["shopSettled"] = await posted.Where(l => l.Type == "SETTLEMENT_CREDIT").SumAsync(l => l.Amount,ct),
            ["shopPaid"] = -(await posted.Where(l => l.Type == "WITHDRAW_PAID").SumAsync(l => l.CashAmount,ct))
                + await settlements.Where(s => s.Status == "PAID" && s.PaidAt >= from && s.PaidAt < end).SumAsync(s => s.PaidAmount,ct),
            ["refundPaid"] = await refunds.Where(r => r.Status == "COMPLETED" && r.CompletedAt >= from && r.CompletedAt < end).SumAsync(r => r.Amount-r.ShippingDeductionAmount,ct),
            ["carrierCashPaid"] = -(await posted.Where(l => l.Type == "CARRIER_CASH").SumAsync(l => l.CashAmount,ct)),
            ["shippingFees"] = await actualFees.Where(c => c.Charge.Kind == "OUTBOUND").SumAsync(c => c.Amount,ct),
            ["shippingTotal"] = await actualFees.SumAsync(c => c.Amount,ct),
            ["failedReturnFees"] = await actualFees.Where(c => c.Charge.Kind == "RETURN_TO_SENDER").SumAsync(c => c.Amount,ct),
            ["customerReturnFees"] = await actualFees.Where(c => c.Charge.Kind == "CUSTOMER_RETURN").SumAsync(c => c.Amount,ct),
            ["otherShippingFees"] = await actualFees.Where(c => c.Charge.Kind != "OUTBOUND" && c.Charge.Kind != "RETURN_TO_SENDER" && c.Charge.Kind != "CUSTOMER_RETURN").SumAsync(c => c.Amount,ct),
            ["platformShippingCost"] = await actualFees.SumAsync(c => c.PlatformCost,ct),
            ["platformReturnShippingCost"] = await actualFees.Where(c=>c.Charge.Kind=="CUSTOMER_RETURN"||c.Charge.Kind=="RETURN_TO_SENDER").SumAsync(c=>c.PlatformCost,ct),
            ["shopShippingCost"] = await actualFees.SumAsync(c => c.ShopCost,ct),
            ["unassignedShippingCost"] = await actualFees.SumAsync(c=>c.UnassignedCost,ct),
            ["customerShippingCost"] = await actualFees.SumAsync(c => c.CustomerCost,ct),
            ["carrierShippingCost"] = await actualFees.SumAsync(c => c.CarrierCost,ct),
            ["platformFee"] = await economics.Where(e=>e.Type=="PLATFORM_FEE"||e.Type=="FEE_REVERSAL").SumAsync(e=>e.Amount,ct),
            ["compensationReceived"] = await store.Set<CarrierCompensation>().Where(c => c.Status=="PAID" && c.ReceivedAt>=from && c.ReceivedAt<end).SumAsync(c => c.ReceivedCashAmount??c.ApprovedAmount??0,ct),
            ["platformVoucherSubsidy"] = await economics.Where(e=>e.Type=="PLATFORM_VOUCHER_COST"||e.Type=="VOUCHER_COST_REVERSAL").SumAsync(e=>e.Amount,ct),
            ["debtRecovered"] = -(await posted.Where(l => l.Type == "LEGACY_DEBT_RECOVERY").SumAsync(l => l.Amount,ct)) + await posted.Where(l => l.Type == "DEBT_OFFSET").SumAsync(l => l.OffsetAmount,ct),
            ["reconciliationExceptions"] = await batches.Where(b => b.Status == "EXCEPTION" && b.OccurredAt >= from && b.OccurredAt < end).CountAsync(ct)
        };
        period["cashIncoming"] = await periodCash.Where(r => r.Amount > 0).SumAsync(r => r.Amount,ct);
        period["cashOutgoing"] = -await periodCash.Where(r => r.Amount < 0).SumAsync(r => r.Amount,ct);
        period["cashNet"] = period["cashIncoming"]-period["cashOutgoing"];
        period["codCashReceived"]=await periodCash.Where(r=>r.Type=="COD_RECEIPT").SumAsync(r=>r.Amount,ct);
        period["onlineCashReceived"]=await periodCash.Where(r=>r.Type=="ONLINE_RECEIPT").SumAsync(r=>r.Amount,ct);
        period["compensationReceived"]=await periodCash.Where(r=>r.Type=="CARRIER_COMPENSATION").SumAsync(r=>r.Amount,ct);
        period["shopPaid"] = -await periodCash.Where(r=>r.Type=="WITHDRAW_PAID"||r.Type=="LEGACY_SHOP_PAID").SumAsync(r=>r.Amount,ct);
        period["refundCashPaid"] = -await periodCash.Where(r=>r.Type=="REFUND_PAID").SumAsync(r=>r.Amount,ct);
        var completedRefunds=refunds.Where(r=>r.Status=="COMPLETED"&&r.CompletedAt>=from&&r.CompletedAt<end);
        period["codRefundPaid"]=await completedRefunds.Where(r=>r.Destination=="ORIGINAL"&&payments.Any(p=>p.Id==r.PaymentId&&p.PaymentMethod=="COD")).SumAsync(r=>r.Amount-r.ShippingDeductionAmount,ct);
        period["onlineRefundPaid"]=await completedRefunds.Where(r=>r.Destination=="ORIGINAL"&&payments.Any(p=>p.Id==r.PaymentId&&p.PaymentMethod!="COD")).SumAsync(r=>r.Amount-r.ShippingDeductionAmount,ct);
        period["refundGrossEntitlement"]=await completedRefunds.SumAsync(r=>r.Amount,ct);
        period["returnShippingDeducted"]=await completedRefunds.SumAsync(r=>r.ShippingDeductionAmount,ct);
        period["customerPaidNet"] = period["customerPaid"]-period["refundPaid"];
        period["carrierCashPaid"] = -await periodCash.Where(r=>r.Type=="CARRIER_FEE_PAYMENT"||r.Type=="CARRIER_CASH").SumAsync(r=>r.Amount,ct);
        var refundedRounding=refunds.Where(r=>r.Status=="COMPLETED"&&r.CompletedAt>=from&&r.CompletedAt<end);
        var withdrawalRounding=store.Set<ShopWithdrawal>().Where(w=>w.Status=="PAID"&&w.CompletedAt>=from&&w.CompletedAt<end);
        var compensationRounding=store.Set<CarrierCompensation>().Where(c=>c.Status=="PAID"&&c.ReceivedAt>=from&&c.ReceivedAt<end);
        period["roundingGain"] = await compensationRounding.Where(c=>c.RoundingDifference>0).SumAsync(c=>c.RoundingDifference??0,ct)+await refundedRounding.Where(r=>r.RoundingDifference>0).SumAsync(r=>r.RoundingDifference??0,ct)+await withdrawalRounding.Where(w=>w.RoundingDifference>0).SumAsync(w=>w.RoundingDifference??0,ct);
        period["roundingCost"] = -await compensationRounding.Where(c=>c.RoundingDifference<0).SumAsync(c=>c.RoundingDifference??0,ct)+-await refundedRounding.Where(r=>r.RoundingDifference<0).SumAsync(r=>r.RoundingDifference??0,ct)-await withdrawalRounding.Where(w=>w.RoundingDifference<0).SumAsync(w=>w.RoundingDifference??0,ct);
        period["affiliateCashPaid"] = -await periodCash.Where(r => r.Type == "AFFILIATE_PAID").SumAsync(r => r.Amount,ct);
        // Paid COD with successful carrier delivery counts as collected, including legacy
        // deliveries without a separate collection row. Payment status alone is insufficient.
        var codCustomerPayments=collected.Where(p=>p.PaymentMethod=="COD");
        var collections=collectionSource;
        var unverifiedCod=await codCustomerPayments.Select(p=>new{p.Amount,Verified=collections.Where(c=>c.OrderId==p.OrderId&&c.At<at).Sum(c=>(decimal?)c.Amount)??0}).ToArrayAsync(ct);
        period["codPaidUnverified"] = unverifiedCod.Sum(p=>Math.Max(0,p.Amount-p.Verified));
        period["codPaidConfirmed"] = period["codCollected"];
        period["codPaidUnverifiedCount"] = unverifiedCod.Count(p=>p.Amount>p.Verified);
        var shops = ShopBalances(at);if(q.StoreId!=null)shops=shops.Where(s=>s.StoreId==q.StoreId);
        var codPaid = await collectionSource.Where(c=>c.At<at).SumAsync(c=>c.Amount,ct);
        var codMatched = await receipts.Where(r => r.Source == "COD" && r.ReceivedAt < at).SumAsync(r => r.Amount,ct);
        var chargeIds=charges.Select(c=>c.Charge.Id);
        var feeBalances=ShippingChargeRules.BalancesAt(store,at).Where(b=>b.Fee.At!=null&&chargeIds.Contains(b.Fee.Charge.Id));
        var openingFees=ShippingChargeRules.BalancesAt(store,from).Where(b=>b.Fee.At!=null&&chargeIds.Contains(b.Fee.Charge.Id));
        var balances = new Dictionary<string,decimal>
        {
            ["shopAvailable"] = await shops.SumAsync(s => s.Available,ct),["shopPending"] = await shops.SumAsync(s => s.Pending,ct),
            ["shopDisputed"] = await shops.SumAsync(s => s.Disputed,ct),["withdrawalReserved"] = await shops.SumAsync(s => s.Reserved,ct),
            ["shopDebt"] = await shops.SumAsync(s => s.Debt,ct),["codReceivable"] = Math.Max(0,codPaid-codMatched),
            ["carrierPayable"] = await feeBalances.Where(b=>b.Outstanding>0).SumAsync(b=>b.Outstanding,ct),
            ["carrierFeeRefundReceivable"] = -await feeBalances.Where(b=>b.Outstanding<0).SumAsync(b=>b.Outstanding,ct),
            ["unassignedShippingFees"] = await feeBalances.SumAsync(b=>b.Fee.UnassignedCost,ct),
            ["refundPending"] = await OpenRefundsAt(refunds,at).SumAsync(r => r.Amount-r.ShippingDeductionAmount,ct),
            ["unverifiedShippingFees"] = 0m
        };
        balances["openingCodReceivable"]=Math.Max(0,await collectionSource.Where(c=>c.At<from).SumAsync(c=>c.Amount,ct)-await receipts.Where(r=>r.Source=="COD"&&r.ReceivedAt<from).SumAsync(r=>r.Amount,ct));
        balances["openingCarrierPayable"]=await openingFees.Where(b=>b.Outstanding>0).SumAsync(b=>b.Outstanding,ct);
        balances["openingCarrierFeeRefundReceivable"]=-await openingFees.Where(b=>b.Outstanding<0).SumAsync(b=>b.Outstanding,ct);
        if(q.StoreId==null&&q.PaymentMethod is null or "" or "ALL" or "COD"){
            var periodReceipts=CarrierPeriodCashRules.CodReceipts(store);
            period["codMatchedGross"]+=await periodReceipts.Where(r=>r.ReceivedAt>=from&&r.ReceivedAt<end).SumAsync(r=>r.Amount,ct);
            balances["codReceivable"]=Math.Max(0,codPaid-codMatched-await periodReceipts.Where(r=>r.ReceivedAt<at).SumAsync(r=>r.Amount,ct));
            balances["openingCodReceivable"]=Math.Max(0,balances["openingCodReceivable"]-await periodReceipts.Where(r=>r.ReceivedAt<from).SumAsync(r=>r.Amount,ct));
        }
        if(q.StoreId==null&&q.PaymentMethod is null or "" or "ALL"){
            var periodPayments=CarrierPeriodCashRules.FeePayments(store);
            var paidByPeriod=await periodPayments.Where(p=>p.PaidAt<at).SumAsync(p=>p.Amount,ct);
            var openingPaidByPeriod=await periodPayments.Where(p=>p.PaidAt<from).SumAsync(p=>p.Amount,ct);
            // A later invoice credit can turn a paid balance into a refund receivable.
            var net=balances["carrierPayable"]-balances["carrierFeeRefundReceivable"]-paidByPeriod;
            var openingNet=balances["openingCarrierPayable"]-balances["openingCarrierFeeRefundReceivable"]-openingPaidByPeriod;
            if(paidByPeriod>0){balances["carrierPayable"]=Math.Max(0,net);balances["carrierFeeRefundReceivable"]=Math.Max(0,-net);}
            if(openingPaidByPeriod>0){balances["openingCarrierPayable"]=Math.Max(0,openingNet);balances["openingCarrierFeeRefundReceivable"]=Math.Max(0,-openingNet);}
        }
        balances["shippingInvoicePendingCount"]=await Filter("SHIPPING_QUOTES",q with{Search=null,Status="ALL",Page=1}).CountAsync(ct);
        balances["compensationPending"] = await store.Set<CarrierCompensation>().Where(c => c.CreatedAt<at && (c.ResolvedAt==null || c.ResolvedAt>=at || c.Status=="APPROVED" || c.ReceivedAt>=at)).SumAsync(c => c.ResolvedAt < at ? c.ApprovedAmount ?? c.ClaimedAmount : c.ClaimedAmount,ct);
        balances["financialReviewCount"] = await FinancialReviewOrders(at).CountAsync(ct);
        // Group at the database boundary, never from a paginated screen.
        var paidDays = await Filter("PAYMENT_EVENTS",q).GroupBy(p => p.CreatedAt.AddHours(7).Date).Select(g => new { Day = g.Key,Amount = g.Sum(p => p.Amount) }).ToArrayAsync(ct);
        var cashDays = await periodCash.GroupBy(r => r.CreatedAt.AddHours(7).Date).Select(g => new {
            Day=g.Key,Incoming=g.Where(r=>r.Amount>0).Sum(r=>r.Amount),Outgoing=-g.Where(r=>r.Amount<0).Sum(r=>r.Amount),
            Shop=-g.Where(r=>r.Type=="WITHDRAW_PAID"||r.Type=="LEGACY_SHOP_PAID").Sum(r=>r.Amount),
            Shipping=-g.Where(r=>r.Type=="CARRIER_FEE_PAYMENT"||r.Type=="CARRIER_CASH").Sum(r=>r.Amount),
            Refunded=-g.Where(r=>r.Type=="REFUND_PAID").Sum(r=>r.Amount),Affiliate=-g.Where(r=>r.Type=="AFFILIATE_PAID").Sum(r=>r.Amount) }).ToArrayAsync(ct);
        var daily = Enumerable.Range(0,q.To.DayNumber-q.From.DayNumber+1).Select(i => {
            var day = q.From.AddDays(i);var key = day.ToDateTime(TimeOnly.MinValue);
            var cash=cashDays.FirstOrDefault(d=>d.Day==key);
            return new FinanceDayDto(day.ToString("yyyy-MM-dd"),paidDays.FirstOrDefault(d => d.Day == key)?.Amount ?? 0,cash?.Incoming??0,cash?.Shop??0,cash?.Shipping??0,cash?.Refunded??0,cash?.Outgoing??0,cash?.Affiliate??0);
        }).ToArray();
        var recent = await periodCash.OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id).Take(6).ToArrayAsync(ct);
        return new(q.From.ToString("yyyy-MM-dd"),q.To.ToString("yyyy-MM-dd"),at,period,balances,daily,recent,
            ["Shop được cộng số dư sau thời gian bảo vệ ghi trên đơn khi khách đã thanh toán và không còn tranh chấp; không chờ GHN chuyển COD. Công nợ COD đối soát riêng theo đợt.","Số phát sinh tính trong kỳ; số dư tính đến cuối kỳ đã chọn. Tiền tranh chấp gồm khoản chưa quyết toán và khoản tạm giữ từ doanh thu đã vào số dư.","Thanh toán online theo kết quả cổng/webhook; tiền thực về ngân hàng theo chứng từ quyết toán, không yêu cầu xác nhận lại thanh toán của khách."]);
    }
}
