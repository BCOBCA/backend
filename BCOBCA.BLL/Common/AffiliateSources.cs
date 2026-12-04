using System.Security.Cryptography;
using System.Text;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace BCOBCA.BLL.Common;

public static class AffiliateSources
{
    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public static async Task CaptureAsync(ICommerceStore store, Order order, IReadOnlyList<OrderItem> lines, string? token, CancellationToken ct, IConfiguration? config = null)
    {
        if (config is not null && AffiliateV2Rules.Active(config, DateTimeOffset.UtcNow))
        { await AffiliateProductSources.CaptureAsync(store, order, lines, token, ct); return; }
        if (!store.HasTransaction) throw new InvalidOperationException("Attribution requires the checkout transaction.");
        if(lines.Any(l=>l.AffiliateCommissionRateSnapshot!=null))throw new InvalidOperationException("Original Affiliate snapshots are immutable.");
        foreach(var line in lines){line.AffiliateCommissionRateSnapshot=0;line.AffiliateCommissionAmountSnapshot=0;line.AffiliateRankNameSnapshot="";}
        if (token is { Length: 96 })
        {
            var hash = Hash(token);
            var visit = await store.Set<AffiliateVisit>().SingleOrDefaultAsync(x => x.TokenHash == hash && x.ExpiresAt > DateTimeOffset.UtcNow, ct);
            if (visit is not null && (visit.UserId is null || visit.UserId == order.UserId))
            {
                var link = await store.Set<AffiliateLink>().SingleAsync(x => x.Id == visit.AffiliateLinkId, ct);
                var profile = await store.Set<AffiliateProfile>().SingleOrDefaultAsync(x => x.Id == link.AffiliateProfileId && x.Status == "ACTIVE" && x.UserId != order.UserId, ct);
                if (profile is not null && link.ProductId is not null && lines.Any(x => x.ProductId == link.ProductId)
                    && await (from user in store.Set<User>() join account in store.Set<Account>() on user.AccountId equals account.Id where user.Id == profile.UserId && account.Status == 1 select user.Id).AnyAsync(ct))
                {
                    visit.UserId = order.UserId;
                    store.Set<AffiliateAttribution>().Add(new AffiliateAttribution { OrderId = order.Id, AffiliateProfileId = profile.Id, AffiliateLinkId = link.Id, CreatedAt = DateTimeOffset.UtcNow });
                    await FreezeAsync(store,profile,lines.Where(l=>l.ProductId==link.ProductId).ToArray(),ct);
                    return;
                }
            }
        }
        // Preserve legacy one-level member referral attribution when no valid product source applies.
        var referrer = await store.Set<User>().Where(x => x.Id == order.UserId).Select(x => x.ReferredByUserId).SingleAsync(ct);
        if (referrer is null || referrer == order.UserId) return;
        var legacy = await store.Set<AffiliateProfile>().SingleOrDefaultAsync(x => x.UserId == referrer && x.Status == "ACTIVE", ct);
        if (legacy is not null){
            store.Set<AffiliateAttribution>().Add(new AffiliateAttribution { OrderId = order.Id, AffiliateProfileId = legacy.Id, CreatedAt = DateTimeOffset.UtcNow });
            await FreezeAsync(store,legacy,lines,ct);
        }
    }

    private static async Task FreezeAsync(ICommerceStore store,AffiliateProfile profile,IReadOnlyList<OrderItem> lines,CancellationToken ct)
    {
        var rank=await LoyaltyQueries.AffiliateRankAsync(store,profile.UserId,ct);
        var ids=lines.Select(l=>l.ProductId).Distinct().ToArray();
        var products=await store.Set<Product>().Where(p=>ids.Contains(p.Id)).ToDictionaryAsync(p=>p.Id,ct);
        // Unaccrued placements reserve the same budget as delivered commissions. Original
        // cancelled orders release reservation; recorded reversals release only their portion.
        var reserved=await (from item in store.Set<OrderItem>() join order in store.Set<Order>() on item.OrderId equals order.Id
            where ids.Contains(item.ProductId)&&order.Status!="CANCELLED"&&item.AffiliateCommissionAmountSnapshot!=null
            let reversed=store.Set<AffiliateCommission>().Where(c=>c.OrderItemId==item.Id).Sum(c=>(decimal?)(c.Status=="REVERSED"?c.CommissionAmount:c.ReversedAmount))??0
            select new{item.ProductId,Amount=item.AffiliateCommissionAmountSnapshot!.Value-reversed}).ToArrayAsync(ct);
        var legacy=await (from commission in store.Set<AffiliateCommission>() join item in store.Set<OrderItem>() on commission.OrderItemId equals item.Id
            where ids.Contains(item.ProductId)&&item.AffiliateCommissionAmountSnapshot==null&&commission.Status!="REVERSED"
            select new{item.ProductId,Amount=commission.CommissionAmount-commission.ReversedAmount}).ToArrayAsync(ct);
        var spent=reserved.Concat(legacy).GroupBy(x=>x.ProductId).ToDictionary(g=>g.Key,g=>g.Sum(x=>Math.Max(0,x.Amount)));
        foreach(var line in lines.OrderBy(l=>l.ProductId).ThenBy(l=>l.VariantId).ThenBy(l=>l.Id))
        {
            if(!products.TryGetValue(line.ProductId,out var product)||!product.AffiliateEnabled)continue;
            var rate=Math.Min(rank.CommissionRate,product.AffiliateMaxRate??1m);
            var amount=decimal.Round(line.TotalPrice*rate,2,MidpointRounding.AwayFromZero);
            if(product.AffiliateBudget is decimal budget)amount=Math.Min(amount,Math.Max(0,budget-spent.GetValueOrDefault(product.Id)));
            line.AffiliateCommissionRateSnapshot=rate;line.AffiliateCommissionAmountSnapshot=amount;
            line.AffiliateRankSnapshot=rank.Rank;line.AffiliateRankNameSnapshot=rank.Name;
            spent[line.ProductId]=spent.GetValueOrDefault(line.ProductId)+amount;
        }
    }
}
