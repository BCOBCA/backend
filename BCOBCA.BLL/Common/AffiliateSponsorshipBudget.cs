using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Common;

public static class AffiliateSponsorshipBudget
{
    public static IQueryable<AffiliateSponsorship> Available(ICommerceStore store, Product product, DateTimeOffset now)
        => store.Set<AffiliateSponsorship>().Where(s => s.Status == "ACTIVE" && s.StartsAt <= now && s.EndsAt > now
            && store.Set<PlatformWalletReserve>().Any(r => r.Kind == "AFFILIATE" && r.SourceId == s.Id && r.IsFunded && r.HeldAmount > s.CommittedAmount)
            && s.Budget > s.CommittedAmount + s.SettledAmount
            && (s.Scope == "ALL" || store.Set<AffiliateSponsorshipTarget>().Any(t => t.SponsorshipId == s.Id
                && (s.Scope == "PRODUCT" && t.ProductId == product.Id || s.Scope == "STORE" && t.StoreId == product.StoreId
                    || s.Scope == "CATEGORY" && t.CategoryId == product.CategoryId))))
            .OrderByDescending(s => s.Rate).ThenByDescending(s => s.Priority).ThenBy(s => s.Id);

    public static async Task<AffiliateSponsorship?> QuoteAsync(ICommerceStore store, Product product, decimal basis, DateTimeOffset now, CancellationToken ct)
    {
        if (!await PlatformWalletBacking.CoversCommitmentsAsync(store,ct)) return null;
        foreach (var sponsor in await Available(store, product, now).ToArrayAsync(ct))
        {
            var amount = Math.Min(AffiliateV2Rules.Money(basis * sponsor.Rate), sponsor.PerOrderCap ?? decimal.MaxValue);
            if (amount > 0 && await FundedRemainingAsync(store,sponsor,ct) >= amount) return sponsor;
        }
        return null;
    }

    public static async Task<decimal> FundedRemainingAsync(ICommerceStore store,AffiliateSponsorship sponsor,CancellationToken ct)
    {
        var held = await store.Set<PlatformWalletReserve>().Where(r => r.Kind == "AFFILIATE" && r.SourceId == sponsor.Id && r.IsFunded).Select(r => (decimal?)r.HeldAmount).SingleOrDefaultAsync(ct) ?? 0;
        return Math.Max(0,Math.Min(sponsor.Budget - sponsor.SettledAmount,held) - sponsor.CommittedAmount);
    }

    public static void Entry(ICommerceStore store, AffiliateSponsorship sponsor, OrderItem line, string type, string reference, decimal amount)
        => store.Set<AffiliateBudgetEntry>().Add(new() { SponsorshipId = sponsor.Id, OrderItemId = line.Id, Type = type, Reference = reference, Amount = amount, CreatedAt = DateTimeOffset.UtcNow });

    public static async Task SettleAsync(ICommerceStore store, AffiliateCommission commission, CancellationToken ct)
    {
        if (commission.SponsorshipId is not { } sponsorId) return;
        var key = "settle:" + commission.Id;
        if (await store.Set<AffiliateBudgetEntry>().AnyAsync(e => e.Reference == key, ct)) return;
        var sponsor = await store.Set<AffiliateSponsorship>().SingleAsync(s => s.Id == sponsorId, ct);
        var amount = commission.PlatformCommissionAmount - commission.ReversedPlatformAmount;
        if (amount < 0 || sponsor.CommittedAmount < amount) throw new BusinessException("Cam kết tài trợ không khớp quyết toán.", 409);
        sponsor.CommittedAmount -= amount; sponsor.SettledAmount += amount;
        var line = await store.Set<OrderItem>().SingleAsync(i => i.Id == commission.OrderItemId, ct);
        Entry(store, sponsor, line, "SETTLE", key, amount);
    }

    public static async Task ReverseAsync(ICommerceStore store, AffiliateCommission commission, decimal amount, bool settled, Guid refundId, CancellationToken ct)
    {
        if (amount <= 0 || commission.SponsorshipId is not { } sponsorId) return;
        var key = $"refund:{refundId}:{commission.Id}";
        if (await store.Set<AffiliateBudgetEntry>().AnyAsync(e => e.Reference == key, ct)) return;
        var sponsor = await store.Set<AffiliateSponsorship>().SingleAsync(s => s.Id == sponsorId, ct);
        if (settled) { if (sponsor.SettledAmount < amount) throw new BusinessException("Khoản tài trợ đã quyết toán không khớp.", 409); sponsor.SettledAmount -= amount; }
        else { if (sponsor.CommittedAmount < amount) throw new BusinessException("Khoản tài trợ đang giữ không khớp.", 409); sponsor.CommittedAmount -= amount; }
        sponsor.ReleasedAmount += amount;
        Entry(store, sponsor, await store.Set<OrderItem>().SingleAsync(i => i.Id == commission.OrderItemId, ct), settled ? "REVERSAL" : "RELEASE", key, amount);
    }

    // Close unaccrued commitments for cancellations and unpaid COD returns.
    // Keep the existing unique CANCEL_RELEASE marker for both terminal paths,
    // so retries or a subsequent status change cannot release the same line twice.
    public static async Task<bool> ReleaseCancelledOneAsync(ICommerceStore store, CancellationToken ct)
    {
        await using var tx = await store.BeginTransactionAsync(ct);
        var line = await (from item in store.Set<OrderItem>() join order in store.Set<Order>() on item.OrderId equals order.Id
            where item.AffiliateSponsorshipIdSnapshot != null && item.AffiliatePlatformAmountSnapshot > 0
                && (order.Status == "CANCELLED" || order.Status == "RETURNED"
                    && store.Set<Payment>().Any(p=>p.OrderId==order.Id&&p.PaymentMethod=="COD"&&p.Status=="PENDING"&&p.PaidAt==null)
                    && store.Set<Shipment>().Any(s=>s.OrderId==order.Id&&s.Status=="returned")
                    && !store.Set<AffiliateCommission>().Any(c=>c.OrderItemId==item.Id))
                && !store.Set<AffiliateBudgetEntry>().Any(e => e.OrderItemId == item.Id && e.Type == "CANCEL_RELEASE")
            orderby item.Id select item).FirstOrDefaultAsync(ct);
        if (line is null) return false;
        var sponsor = await store.Set<AffiliateSponsorship>().SingleAsync(s => s.Id == line.AffiliateSponsorshipIdSnapshot, ct);
        // A cancellation cannot also refund a paid/settled commission through this path.
        if (await store.Set<AffiliateCommission>().AnyAsync(c => c.OrderItemId == line.Id, ct))
            throw new BusinessException("Đơn đã có hoa hồng cần xử lý hoàn tiền thay vì hủy trực tiếp.", 409);
        var previouslyReleased = await store.Set<AffiliateBudgetEntry>().Where(e => e.OrderItemId == line.Id && e.Type == "RELEASE").SumAsync(e => e.Amount, ct);
        var remaining = Math.Max(0, line.AffiliatePlatformAmountSnapshot - previouslyReleased);
        if (sponsor.CommittedAmount < remaining) throw new BusinessException("Cam kết tài trợ còn lại không khớp đơn hủy.", 409);
        sponsor.CommittedAmount -= remaining;
        sponsor.ReleasedAmount += remaining;
        Entry(store, sponsor, line, "CANCEL_RELEASE", "cancel:" + line.Id, remaining);
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct); return true;
    }
}
