using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;

namespace BCOBCA.BLL.Common;

public static class ProductAffiliateScope
{
    public static IQueryable<Product> Available(ICommerceStore store) => ProductCatalogScope.Available(store)
        .Where(p => !p.IsDeleted && p.AffiliateV2Enabled && !p.AffiliateSuspended && p.AffiliateShopRate > 0 && p.AffiliateShopRate <= .15m
            && store.Set<Store>().Any(s => s.Id == p.StoreId && !s.AffiliateSuspended));
}
