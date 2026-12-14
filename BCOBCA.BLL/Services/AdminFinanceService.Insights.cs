using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class AdminFinanceService
{
    public async Task<FinanceInsightsDto> InsightsAsync(Guid actor,FinancePeriod q,CancellationToken ct)
    {
        // Overview owns a serializable snapshot. Enrich inside that same transaction.
        return await OverviewWithInsightsAsync(actor,q with {SettledFeesOnly=true},ct);
    }

    private async Task<FinanceInsightsDto> BuildInsightsAsync(FinanceOverviewDto overview,FinancePeriod q,CancellationToken ct)
    {
        var (from,end,_)=Range(q);var at=overview.AsOf;var economics=Filter("ECONOMICS",q);
        var totals=await economics.GroupBy(r=>r.Type).Select(g=>new{Type=g.Key,Amount=g.Sum(r=>r.Amount)}).ToDictionaryAsync(g=>g.Type,g=>g.Amount,ct);
        var recognized=totals.GetValueOrDefault("PLATFORM_FEE");var adjustments=totals.GetValueOrDefault("FEE_REVERSAL");
        var voucher=totals.GetValueOrDefault("PLATFORM_VOUCHER_COST")+totals.GetValueOrDefault("VOUCHER_COST_REVERSAL");
        var shipping=totals.GetValueOrDefault("PLATFORM_SHIPPING_COST");var affiliate=totals.GetValueOrDefault("AFFILIATE_COST")+totals.GetValueOrDefault("AFFILIATE_COST_REVERSAL");
        var costs=voucher+shipping+affiliate;var revenue=recognized+adjustments;
        var eligible=EarningsAt(at);if(q.StoreId!=null)eligible=eligible.Where(e=>e.StoreId==q.StoreId);
        if(q.PaymentMethod is not(null or "" or "ALL"))eligible=eligible.Where(e=>store.Set<Payment>().Any(p=>p.OrderId==e.OrderId&&p.PaymentMethod==q.PaymentMethod));
        var earnings=await eligible.Where(e=>e.CreatedAt>=from&&e.CreatedAt<end).SumAsync(e=>e.Net,ct);
        var performance=new FinancePerformanceDto(recognized,adjustments,revenue,earnings,voucher,shipping,affiliate,null,null,costs,revenue-costs,revenue==0?null:costs/revenue*100);
        var economicsDays=await economics.GroupBy(r=>r.CreatedAt.AddHours(7).Date).Select(g=>new{Day=g.Key,Revenue=g.Where(r=>r.Category=="REVENUE").Sum(r=>r.Amount),Cost=g.Where(r=>r.Category=="COST").Sum(r=>r.Amount)}).ToArrayAsync(ct);
        var collections=CarrierCollections();if(q.StoreId!=null)collections=collections.Where(c=>store.Set<OrderItem>().Any(i=>i.OrderId==c.OrderId&&i.StoreId==q.StoreId));
        if(q.PaymentMethod is not(null or "" or "ALL" or "COD"))collections=collections.Where(c=>false);
        var receipts=store.Set<PlatformReceipt>().Where(r=>r.Source=="COD");
        if(q.StoreId!=null)receipts=receipts.Where(r=>store.Set<Payment>().Any(p=>p.Id==r.PaymentId&&store.Set<OrderItem>().Any(i=>i.OrderId==p.OrderId&&i.StoreId==q.StoreId)));
        if(q.PaymentMethod is not(null or "" or "ALL" or "COD"))receipts=receipts.Where(r=>false);
        var periodReceipts=CarrierPeriodCashRules.CodReceipts(store);
        if(q.StoreId!=null||q.PaymentMethod is not(null or "" or "ALL" or "COD"))periodReceipts=periodReceipts.Where(r=>false);
        var remittances=receipts.Select(r=>new{At=r.ReceivedAt,r.Amount})
            .Concat(periodReceipts.Select(r=>new{At=r.ReceivedAt!.Value,r.Amount}));
        var outstanding=await collections.Where(c=>c.At<from).SumAsync(c=>c.Amount,ct)-await remittances.Where(r=>r.At<from).SumAsync(r=>r.Amount,ct);
        var codDays=await collections.Where(c=>c.At>=from&&c.At<end).GroupBy(c=>c.At.AddHours(7).Date).Select(g=>new{Day=g.Key,Amount=g.Sum(c=>c.Amount)}).ToArrayAsync(ct);
        var remittanceDays=await remittances.Where(r=>r.At>=from&&r.At<end).GroupBy(r=>r.At.AddHours(7).Date).Select(g=>new{Day=g.Key,Amount=g.Sum(r=>r.Amount)}).ToArrayAsync(ct);
        var onlineDays=await Filter("ONLINE_PAYMENTS",q).GroupBy(r=>r.CreatedAt.AddHours(7).Date).Select(g=>new{Day=g.Key,Amount=g.Sum(r=>r.Amount)}).ToArrayAsync(ct);
        var days=overview.Daily.Select(day=>{
            var date=DateOnly.ParseExact(day.Date,"yyyy-MM-dd").ToDateTime(TimeOnly.MinValue);var c=codDays.FirstOrDefault(d=>d.Day==date)?.Amount??0;
            outstanding+=c-(remittanceDays.FirstOrDefault(d=>d.Day==date)?.Amount??0);var econ=economicsDays.FirstOrDefault(d=>d.Day==date);
            return new FinanceAnalyticDay(day.Date,econ?.Revenue??0,econ?.Cost??0,Math.Max(0,outstanding),onlineDays.FirstOrDefault(d=>d.Day==date)?.Amount??0,c);
        }).ToArray();
        var alerts=new List<FinanceAlertDto>();var b=overview.Balances;
        if(b["shippingInvoicePendingCount"]>0)alerts.Add(new("SHIPPING_QUOTES","Vận đơn chờ phí GHN thực tế",0,(int)b["shippingInvoicePendingCount"],"SHIPPING_QUOTES","ALL","warning"));
        if(b["unassignedShippingFees"]>0)alerts.Add(new("UNASSIGNED_SHIPPING","Phí vận chuyển chờ xác định trách nhiệm",b["unassignedShippingFees"],0,"UNASSIGNED_SHIPPING","ALL","warning"));
        var withdrawals=store.Set<ShopWithdrawal>().Where(w=>w.CreatedAt<at&&(w.CompletedAt==null||w.CompletedAt>=at));if(q.StoreId!=null)withdrawals=withdrawals.Where(w=>w.StoreId==q.StoreId);
        if(b["withdrawalReserved"]>0)alerts.Add(new("WITHDRAWALS","Yêu cầu rút tiền cần xử lý",b["withdrawalReserved"],await withdrawals.CountAsync(ct),"WITHDRAWALS","ACTIVE","warning"));
        if(b["refundPending"]>0)alerts.Add(new("REFUNDS","Hoàn tiền cần xử lý",b["refundPending"],0,"REFUNDS","ACTIVE","warning"));
        if(b["carrierPayable"]>0)alerts.Add(new("CARRIER_FEES","Phí vận chuyển còn phải trả",b["carrierPayable"],0,"CARRIER_FEES","ALL","warning"));
        if(b["shopDebt"]>0)alerts.Add(new("DEBTS","Công nợ cần thu hồi từ cửa hàng",b["shopDebt"],0,"DEBTS","ALL","warning"));
        if(b["financialReviewCount"]>0)alerts.Add(new("REVIEW","Đơn cần rà soát dữ liệu tài chính",0,(int)b["financialReviewCount"],"SETTLEMENTS","FINANCE_REVIEW","error"));
        if(overview.Period["codPaidUnverified"]>0)alerts.Add(new("COD_EVIDENCE","COD thiếu bằng chứng thu hộ",overview.Period["codPaidUnverified"],(int)overview.Period["codPaidUnverifiedCount"],"PAYMENTS","ALL","error"));
        var exceptions=store.Set<CarrierReconciliation>().Where(r=>r.OccurredAt<at&&r.Status=="EXCEPTION");
        if(q.StoreId==null&&await exceptions.AnyAsync(ct))alerts.Add(new("RECONCILIATION","Chênh lệch đối soát cần kiểm tra",await exceptions.SumAsync(r=>Math.Abs(r.Difference),ct),await exceptions.CountAsync(ct),"CARRIER","EXCEPTION","error"));
        var transfers=store.Set<MarketplaceTransfer>().Where(t=>t.CreatedAt<at&&(t.Status=="VERIFIED_FAILED"||t.Status=="FAILED"||t.Status=="UNKNOWN")
            &&!store.Set<MarketplaceTransfer>().Any(later=>later.SubjectType==t.SubjectType&&later.SubjectId==t.SubjectId&&later.CreatedAt>t.CreatedAt));
        if(q.StoreId!=null)transfers=transfers.Where(t=>t.StoreId==q.StoreId);
        foreach(var subject in new[]{"WITHDRAWAL","REFUND"}){
            var failed=transfers.Where(t=>t.SubjectType==subject);
            if(subject=="WITHDRAWAL")failed=failed.Where(t=>store.Set<ShopWithdrawal>().Any(w=>w.Id==t.SubjectId&&w.Status!="PAID"&&w.Status!="REJECTED"));
            else failed=failed.Where(t=>store.Set<Refund>().Any(r=>r.Id==t.SubjectId&&r.Status!="COMPLETED"&&r.Status!="REJECTED"));
            if(await failed.AnyAsync(ct))alerts.Add(new("EXECUTION_"+subject,"Chuy\u1ec3n ti\u1ec1n th\u1ea5t b\u1ea1i / ch\u01b0a r\u00f5 k\u1ebft qu\u1ea3",await failed.SumAsync(t=>t.Amount,ct),await failed.CountAsync(ct),subject=="REFUND"?"REFUNDS":"WITHDRAWALS","FAILED_OR_UNKNOWN","error"));
        }
        return new(overview,performance,days,alerts.ToArray(),[
            "Tiền online chờ cổng chuyển: chưa có dữ liệu quyết toán cổng đầy đủ, không suy từ trạng thái khách đã trả.",
            "Chưa có số dư ngân hàng đầu kỳ và hạn đối soát/thanh toán theo hợp đồng; không tự kết luận thiếu nguồn tiền hoặc quá hạn.",
            "Phí cổng thanh toán và chi phí vận hành khác chưa có sổ ghi nhận riêng; kết quả tạm tính chỉ trừ các chi phí đã ghi nhận.",
            "Bản ghi cũ thiếu mốc đóng/duyệt hoặc lịch sử phân bổ không đủ để tái dựng toàn bộ trạng thái trong quá khứ; không suy trạng thái cũ từ trạng thái hiện tại.",
        ]);
    }

    public async Task<PageResult<FinanceShopPortfolioDto>> PortfolioAsync(Guid actor,FinancePeriod q,CancellationToken ct)
    {
        await using var tx=await store.BeginTransactionAsync(ct);await ledger.RequireAdminAsync(actor,ct);
        var source=PortfolioSource(q);var total=await source.CountAsync(ct);
        var rows=await source.Skip((q.Page-1)*q.PageSize).Take(q.PageSize).ToArrayAsync(ct);
        await tx.CommitAsync(ct);return new(rows,q.Page,q.PageSize,total);
    }

    private IQueryable<FinanceShopPortfolioDto> PortfolioSource(FinancePeriod q)
    {
        var(from,end,at)=Range(q);
        var shops=ShopBalances(at);if(q.StoreId!=null)shops=shops.Where(s=>s.StoreId==q.StoreId);if(!string.IsNullOrWhiteSpace(q.Search))shops=shops.Where(s=>s.StoreName.Contains(q.Search.Trim()));
        var earnings=EarningsAt(at);if(q.PaymentMethod is not(null or "" or "ALL"))earnings=earnings.Where(e=>store.Set<Payment>().Any(p=>p.OrderId==e.OrderId&&p.PaymentMethod==q.PaymentMethod));var economics=Filter("ECONOMICS",q);
        var items=from i in store.Set<OrderItem>() join p in store.Set<Payment>() on i.OrderId equals p.OrderId where p.PaidAt>=@from&&p.PaidAt<end select i;
        if(q.PaymentMethod is not(null or "" or "ALL"))items=items.Where(i=>store.Set<Payment>().Any(p=>p.OrderId==i.OrderId&&p.PaymentMethod==q.PaymentMethod));
        return shops.OrderBy(s=>s.StoreName).ThenBy(s=>s.StoreId).Select(s=>new FinanceShopPortfolioDto(
            s.StoreId,s.StoreName,store.Set<Store>().IgnoreQueryFilters().Where(shop=>shop.Id==s.StoreId).Select(shop=>shop.LogoUrl).FirstOrDefault()??"",items.Where(i=>i.StoreId==s.StoreId).Sum(i=>(decimal?)(i.UnitPrice*i.Quantity))??0,
            items.Where(i=>i.StoreId==s.StoreId).Sum(i=>(decimal?)(i.DiscountAmount-i.PlatformVoucherSubsidy))??0,
            economics.Where(e=>e.StoreId==s.StoreId&&e.Category=="REVENUE").Sum(e=>(decimal?)e.Amount)??0,
            earnings.Where(e=>e.StoreId==s.StoreId&&e.CreatedAt>=from&&e.CreatedAt<end).Sum(e=>(decimal?)e.Net)??0,
            s.Pending,s.Available,s.Disputed,s.Reserved,s.Paid,s.Debt,at){
                SettledInPeriod=store.Set<ShopLedgerEntry>().Where(l=>l.StoreId==s.StoreId&&l.Type=="SETTLEMENT_CREDIT"&&l.CreatedAt>=from&&l.CreatedAt<end).Sum(l=>(decimal?)l.Amount)??0,
                PaidInPeriod=(store.Set<ShopWithdrawal>().Where(w=>w.StoreId==s.StoreId&&w.Status=="PAID"&&w.CompletedAt>=from&&w.CompletedAt<end).Sum(w=>(decimal?)(w.ActualCashAmount??w.Amount))??0)
                    +(store.Set<SellerSettlement>().Where(settlement=>settlement.StoreId==s.StoreId&&settlement.Status=="PAID"&&settlement.PaidAt>=from&&settlement.PaidAt<end).Sum(settlement=>(decimal?)settlement.PaidAmount)??0)
            });
    }
}
