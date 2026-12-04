using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class AdminFinanceService
{
    private sealed record ReferralVoucherEvidence(Voucher Voucher, Guid GrantId, Guid PeriodId, string Month, string RewardType, string GrantStatus, string PeriodType);
    private static decimal ReferralFace(Voucher voucher) => voucher.DiscountType == "PERCENT" ? voucher.MaxDiscount ?? 0 : voucher.DiscountValue;

    public async Task<ReferralFinanceReportDto> ReferralRewardsAsync(Guid actor, FinancePeriod query, CancellationToken ct)
    {
        await using var tx = await store.BeginTransactionAsync(ct); await ledger.RequireAdminAsync(actor, ct);
        var (rangeStart, end, asOf) = Range(query);
        if (query.Status is not (null or "" or "ALL" or "ISSUED" or "USED_SUBSIDY" or "REFUND_REVERSAL" or "EXPIRED_UNUSED")) throw new BusinessException("Loại sự kiện thưởng giới thiệu không hợp lệ.", 400);
        if (query.StoreId is not null || query.PaymentMethod is not (null or "" or "ALL")) throw new BusinessException("Báo cáo thưởng giới thiệu sử dụng khoảng ngày và loại sự kiện.");
        var periodExpenses = EconomicEvents().Where(e => e.OrderId != null && e.CreatedAt >= rangeStart && e.CreatedAt < asOf
            && (e.Type == "PLATFORM_VOUCHER_COST" || e.Type == "VOUCHER_COST_REVERSAL" || e.Type == "PLATFORM_SHIPPING_COST"));
        var expenseApplications = from expense in periodExpenses join application in store.Set<OrderVoucherApplication>() on expense.OrderId equals application.OrderId
            join voucher in store.Set<Voucher>() on application.VoucherId equals voucher.Id
            where voucher.ReferralRewardGrantId != null && voucher.StoreId == null select application;
        var expenseVoucherIds = expenseApplications.Select(a => a.VoucherId);
        var orderIds = await expenseApplications.Select(a => a.OrderId).Distinct().ToArrayAsync(ct);
        var evidenceRows = await (from voucher in store.Set<Voucher>().AsNoTracking()
            join grant in store.Set<ReferralRewardGrant>() on voucher.ReferralRewardGrantId equals grant.Id
            join period in store.Set<ReferralPeriod>() on grant.PeriodId equals period.Id
            where voucher.StoreId == null && voucher.RewardOwnerUserId == grant.UserId && voucher.CreatedAt < asOf
                && (voucher.CreatedAt >= rangeStart || voucher.ExpiresAt >= rangeStart && voucher.ExpiresAt < end || expenseVoucherIds.Contains(voucher.Id)
                    || voucher.ExpiresAt >= asOf && !store.Set<OrderVoucherApplication>().Any(a => a.VoucherId == voucher.Id
                        && store.Set<Order>().Any(o => o.Id == a.OrderId && o.CreatedAt < asOf && (o.CancelledAt == null || o.CancelledAt >= asOf))))
            select new { Voucher = voucher, GrantId = grant.Id, PeriodId = period.Id, period.Month, RewardType = grant.Type, GrantStatus = grant.Status, period.PeriodType }).ToArrayAsync(ct);
        var evidence = evidenceRows.Select(e => new ReferralVoucherEvidence(e.Voucher, e.GrantId, e.PeriodId, e.Month, e.RewardType, e.GrantStatus, e.PeriodType)).ToDictionary(e => e.Voucher.Id);
        var voucherIds = evidence.Keys.ToArray();
        var committedVoucherIds = (await (from application in store.Set<OrderVoucherApplication>().AsNoTracking()
            join order in store.Set<Order>() on application.OrderId equals order.Id
            where voucherIds.Contains(application.VoucherId) && order.CreatedAt < asOf && (order.CancelledAt == null || order.CancelledAt >= asOf)
            select application.VoucherId).Distinct().ToArrayAsync(ct)).ToHashSet();
        var originalApplications = await (from application in store.Set<OrderVoucherApplication>().AsNoTracking()
            join voucher in store.Set<Voucher>() on application.VoucherId equals voucher.Id
            where orderIds.Contains(application.OrderId) && voucher.StoreId == null
            select new { Application = application, Shipping = voucher.DiscountType == "SHIPPING" }).ToArrayAsync(ct);
        var goodsFunding = await store.Set<OrderItem>().Where(i => orderIds.Contains(i.OrderId)).GroupBy(i => i.OrderId)
            .Select(g => new { OrderId = g.Key, Amount = g.Sum(i => i.PlatformVoucherSubsidy) }).ToDictionaryAsync(g => g.OrderId, g => g.Amount, ct);
        var economic = await EconomicEvents().Where(e => e.OrderId != null && orderIds.Contains(e.OrderId.Value) && e.CreatedAt < asOf
            && (e.Type == "PLATFORM_SHIPPING_COST" || e.CreatedAt >= rangeStart && (e.Type == "PLATFORM_VOUCHER_COST" || e.Type == "VOUCHER_COST_REVERSAL")))
            .OrderBy(e => e.CreatedAt).ThenBy(e => e.Id).ToArrayAsync(ct);
        var rows = new List<ReferralFinanceRowDto>(); var warnings = new HashSet<string>(); decimal unallocated = 0;
        if (query.To < CommerceRules.VietnamDate(DateTimeOffset.UtcNow)) warnings.Add("Mệnh giá chưa dùng của kỳ lịch sử được đối chiếu theo hạn cuối kỳ và trạng thái voucher hiện có; lịch sử trạng thái chưa đủ để khôi phục đầy đủ các lần tạm giữ hoặc thu hồi. Chi phí vẫn dùng chứng từ và ngày gốc.");
        void Add(ReferralVoucherEvidence item, string id, string type, DateTimeOffset at, decimal expense, Guid? orderId, string? orderCode, string reference)
        {
            if (at >= rangeStart && at < end && at <= asOf) rows.Add(new(id, type, at, item.Month, item.PeriodId, item.GrantId, item.RewardType,
                item.Voucher.Id, item.Voucher.Code, ReferralFace(item.Voucher), expense, orderId, orderCode, reference, item.PeriodType));
        }
        foreach (var item in evidence.Values)
        {
            Add(item, "issued:" + item.Voucher.Id, "ISSUED", item.Voucher.CreatedAt, 0, null, null, "grant:" + item.GrantId);
            if (!committedVoucherIds.Contains(item.Voucher.Id) && item.Voucher.Status is not ("REFERRAL_HOLD" or "REVOKED") && item.GrantStatus is not ("REVIEW_REQUIRED" or "REVOKED")
                && (item.Voucher.DisabledAt is null || item.Voucher.DisabledAt >= item.Voucher.ExpiresAt))
                Add(item, "expired:" + item.Voucher.Id, "EXPIRED_UNUSED", item.Voucher.ExpiresAt, 0, null, null, "voucher:" + item.Voucher.Id);
        }
        var shippingCosts = new Dictionary<Guid, decimal>();
        foreach (var movement in economic)
        {
            var orderId = movement.OrderId!.Value; var shipping = movement.Type == "PLATFORM_SHIPPING_COST";
            var sources = originalApplications.Where(a => a.Application.OrderId == orderId && a.Shipping == shipping && a.Application.DiscountAmount > 0).ToArray();
            var referralSources = sources.Where(a => evidence.ContainsKey(a.Application.VoucherId)).ToArray();
            if (referralSources.Length == 0) continue;
            // Checkout allows one platform merchandise source plus one shipping source per child order.
            // Unknown imported allocations must be reviewed; do not invent voucher-specific refund shares.
            if (sources.Length != 1 || !shipping && goodsFunding.GetValueOrDefault(orderId) != sources[0].Application.DiscountAmount)
            {
                if (movement.CreatedAt >= rangeStart && movement.CreatedAt < end) unallocated += movement.Amount;
                warnings.Add("Có nguồn trợ giá cũ không khớp một voucher gốc; khoản này chưa được phân loại vào chi phí thưởng giới thiệu."); continue;
            }
            decimal amount;
            if (shipping)
            {
                var before = shippingCosts.GetValueOrDefault(orderId); var after = before + movement.Amount; shippingCosts[orderId] = after;
                var applied = sources[0].Application.DiscountAmount;
                amount = Math.Min(applied, Math.Max(0, after)) - Math.Min(applied, Math.Max(0, before));
            }
            else amount = movement.Amount;
            if (amount == 0) continue;
            Add(evidence[sources[0].Application.VoucherId], "expense:" + movement.Id, amount > 0 ? "USED_SUBSIDY" : "REFUND_REVERSAL",
                movement.CreatedAt, amount, orderId, movement.Code, movement.Reference);
        }
        var issued = evidence.Values.Where(e => e.Voucher.CreatedAt >= rangeStart && e.Voucher.CreatedAt < end).ToArray();
        var expired = rows.Where(r => r.Type == "EXPIRED_UNUSED").ToArray();
        var outstanding = evidence.Values.Where(e => e.Voucher.ExpiresAt >= asOf && !committedVoucherIds.Contains(e.Voucher.Id) && e.Voucher.Status == "ACTIVE" && e.GrantStatus == "ISSUED"
            && (e.Voucher.DisabledAt is null || e.Voucher.DisabledAt >= asOf)).ToArray();
        var held = evidence.Values.Where(e => e.Voucher.ExpiresAt >= asOf && !committedVoucherIds.Contains(e.Voucher.Id)
            && e.Voucher.Status != "REVOKED" && e.GrantStatus != "REVOKED" && (e.Voucher.Status == "REFERRAL_HOLD" || e.GrantStatus == "REVIEW_REQUIRED")).ToArray();
        var used = rows.Where(r => r.ExpenseAmount > 0).Sum(r => r.ExpenseAmount);
        var reversed = -rows.Where(r => r.ExpenseAmount < 0).Sum(r => r.ExpenseAmount);
        var totals = new ReferralFinanceTotalsDto(issued.Length, issued.Sum(e => ReferralFace(e.Voucher)), used, reversed, used - reversed,
            expired.Length, expired.Sum(e => e.FaceValue), outstanding.Length, outstanding.Sum(e => ReferralFace(e.Voucher)), unallocated, held.Length, held.Sum(e => ReferralFace(e.Voucher)));
        IEnumerable<ReferralFinanceRowDto> filtered = rows;
        if (query.Status is not (null or "" or "ALL")) filtered = filtered.Where(r => r.Type == query.Status);
        if (!string.IsNullOrWhiteSpace(query.Search)) { var term = query.Search.Trim(); filtered = filtered.Where(r => r.Month.Contains(term, StringComparison.OrdinalIgnoreCase) || r.VoucherCode.Contains(term, StringComparison.OrdinalIgnoreCase) || r.OrderCode?.Contains(term, StringComparison.OrdinalIgnoreCase) == true); }
        var ordered = filtered.OrderByDescending(r => r.OccurredAt).ThenBy(r => r.Id, StringComparer.Ordinal).ToArray();
        var page = new PageResult<ReferralFinanceRowDto>(ordered.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToArray(), query.Page, query.PageSize, ordered.Length);
        await tx.CommitAsync(ct);
        return new(query.From, query.To, asOf, totals, page, warnings.ToArray());
    }
}
