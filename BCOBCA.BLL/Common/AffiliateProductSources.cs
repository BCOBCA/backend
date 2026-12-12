using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Common;

public static class AffiliateProductSources
{
    public static async Task CaptureAsync(ICommerceStore store, Order order, IReadOnlyList<OrderItem> lines, string? token, CancellationToken ct)
    {
        if (!store.HasTransaction) throw new InvalidOperationException("Affiliate placement requires checkout transaction.");
        foreach (var line in lines)
        {
            if (line.AffiliateCommissionRateSnapshot != null) throw new InvalidOperationException("Affiliate snapshots are immutable.");
            line.AffiliatePolicyVersion = AffiliateV2Rules.Policy;
            line.AffiliateCommissionRateSnapshot = 0; line.AffiliateCommissionAmountSnapshot = 0;
            line.AffiliateRankNameSnapshot = "";
        }
        if (token is not { Length: 96 }) return;
        var now = DateTimeOffset.UtcNow;
        var hash = AffiliateSources.Hash(token);
        var session = await store.Set<AffiliateTrackingSession>().SingleOrDefaultAsync(s => s.TokenHash == hash && s.ExpiresAt > now, ct);
        if (session is null || session.UserId is not null && session.UserId != order.UserId) return;
        await PlatformWalletBacking.CoordinateAsync(store,ct);
        session.UserId = order.UserId;
        var products = await ProductAffiliateScope.Available(store).Where(p => lines.Select(l => l.ProductId).Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var caps = new Dictionary<Guid, decimal>();
        var productSponsors = new Dictionary<Guid, AffiliateSponsorship?>();
        foreach (var line in lines.OrderBy(l => l.ProductId).ThenBy(l => l.Id))
        {
            if (!products.TryGetValue(line.ProductId, out var product)) continue;
            var source = await (from visit in store.Set<AffiliateVisit>() join link in store.Set<AffiliateLink>() on visit.AffiliateLinkId equals link.Id
                join profile in store.Set<AffiliateProfile>() on link.AffiliateProfileId equals profile.Id
                join user in store.Set<User>() on profile.UserId equals user.Id join account in store.Set<Account>() on user.AccountId equals account.Id
                where visit.TrackingSessionId == session.Id && visit.ExpiresAt > now && link.ProductId == product.Id
                    && profile.Status == "ACTIVE" && profile.UserId != order.UserId && account.Status == 1
                    && !store.Set<Store>().Any(s => s.Id == product.StoreId && (s.OwnerAccountId == account.Id || store.Set<User>().Any(b => b.Id == order.UserId && b.AccountId == s.OwnerAccountId)))
                orderby visit.CreatedAt descending, visit.Id descending select new { Visit = visit, Link = link, Profile = profile }).FirstOrDefaultAsync(ct);
            if (source is null) continue;
            var basis = line.TotalPrice + line.PlatformVoucherSubsidy;
            if (!productSponsors.TryGetValue(product.Id, out var sponsor))
            {
                sponsor = await AffiliateSponsorshipBudget.QuoteAsync(store, product, basis, now, ct);
                productSponsors[product.Id] = sponsor;
            }
            var cap = sponsor?.PerOrderCap is { } maximum ? Math.Max(0, maximum - caps.GetValueOrDefault(sponsor.Id)) : (decimal?)null;
            var amounts = AffiliateV2Rules.Calculate(line.TotalPrice, line.PlatformVoucherSubsidy, product.AffiliateShopRate!.Value, sponsor?.Rate ?? 0, cap);
            if (sponsor is not null && await AffiliateSponsorshipBudget.FundedRemainingAsync(store,sponsor,ct) < amounts.PlatformAmount)
            { sponsor = null; amounts = AffiliateV2Rules.Calculate(line.TotalPrice, line.PlatformVoucherSubsidy, product.AffiliateShopRate.Value, 0); }
            if (sponsor is not null && amounts.PlatformAmount > 0)
            {
                sponsor.CommittedAmount += amounts.PlatformAmount; caps[sponsor.Id] = caps.GetValueOrDefault(sponsor.Id) + amounts.PlatformAmount;
                AffiliateSponsorshipBudget.Entry(store, sponsor, line, "COMMIT", "commit:" + line.Id, amounts.PlatformAmount);
            }
            line.AffiliateProfileIdSnapshot = source.Profile.Id; line.AffiliateLinkIdSnapshot = source.Link.Id;
            line.AffiliateVisitIdSnapshot = source.Visit.Id; line.AffiliateSponsorshipIdSnapshot = amounts.PlatformAmount > 0 ? sponsor?.Id : null;
            line.AffiliateBaseSnapshot = amounts.BaseAmount; line.AffiliateShopRateSnapshot = product.AffiliateShopRate.Value;
            line.AffiliatePlatformRateSnapshot = amounts.PlatformAmount > 0 ? sponsor?.Rate ?? 0 : 0;
            line.AffiliateShopAmountSnapshot = amounts.ShopAmount; line.AffiliatePlatformAmountSnapshot = amounts.PlatformAmount;
            line.AffiliateCommissionRateSnapshot = line.AffiliateShopRateSnapshot + line.AffiliatePlatformRateSnapshot;
            line.AffiliateCommissionAmountSnapshot = amounts.TotalAmount; line.AffiliateCapturedAt = now;
            store.Set<AffiliateAttribution>().Add(new() { OrderId = order.Id, OrderItemId = line.Id, AffiliateProfileId = source.Profile.Id,
                AffiliateLinkId = source.Link.Id, AffiliateVisitId = source.Visit.Id, CreatedAt = now });
        }
    }
}
