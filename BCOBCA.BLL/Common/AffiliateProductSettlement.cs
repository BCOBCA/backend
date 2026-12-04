using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;

namespace BCOBCA.BLL.Common;

public static class AffiliateProductSettlement
{
    // Account/profile review holds apply to the frozen beneficiary, not current product enrollment.
    public static IQueryable<Guid> HeldOrderIds(ICommerceStore store) =>
        from item in store.Set<OrderItem>()
        join profile in store.Set<AffiliateProfile>() on item.AffiliateProfileIdSnapshot equals profile.Id
        join user in store.Set<User>() on profile.UserId equals user.Id
        join account in store.Set<Account>() on user.AccountId equals account.Id
        where item.AffiliatePolicyVersion == AffiliateV2Rules.Policy && (profile.Status != "ACTIVE" || account.Status != 1)
        select item.OrderId;
}
