using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Common;

public static class UserWalletLedger
{
    public static async Task<decimal> AffiliateDebtAsync(ICommerceStore store, Guid userId, CancellationToken ct)
        => await (from profile in store.Set<AffiliateProfile>() join affiliate in store.Set<AffiliateWallet>() on profile.Id equals affiliate.AffiliateProfileId
            where profile.UserId == userId select (decimal?)affiliate.DebtBalance).SingleOrDefaultAsync(ct) ?? 0;

    public static async Task<decimal> SpendableBalanceAsync(ICommerceStore store, UserWallet wallet, CancellationToken ct)
        => Math.Max(0, wallet.AvailableBalance - await AffiliateDebtAsync(store, wallet.UserId, ct));

    public static void Amount(decimal amount)
    {
        MarketplaceMoneyRules.Money(amount);
        if (amount <= 0) throw new BusinessException("Số tiền phải lớn hơn 0.");
    }
    public static async Task<UserWallet> GetOrCreateAsync(ICommerceStore store, Guid userId, CancellationToken ct)
    {
        if (!store.HasTransaction) throw new InvalidOperationException("User wallet changes require a transaction.");
        var wallet = store.Set<UserWallet>().Local.FirstOrDefault(w => w.UserId == userId) ?? await store.Set<UserWallet>().SingleOrDefaultAsync(w => w.UserId == userId, ct);
        if (wallet != null) return wallet;
        if (await store.Set<User>().Where(u => u.Id == userId).ExecuteUpdateAsync(s => s.SetProperty(u => u.Nickname, u => u.Nickname), ct) != 1) throw new BusinessException("Không tìm thấy người dùng.", 404);
        wallet = new UserWallet { UserId = userId };
        store.Set<UserWallet>().Add(wallet); return wallet;
    }
    public static void Credit(ICommerceStore store, UserWallet wallet, decimal amount, string type, string referenceType, Guid referenceId)
    {
        Amount(amount); MarketplaceMoneyRules.Money(wallet.AvailableBalance + amount); wallet.AvailableBalance += amount;
        Entry(store, wallet, amount, type, referenceType, referenceId);
    }
    public static void Debit(ICommerceStore store, UserWallet wallet, decimal amount, string type, string referenceType, Guid referenceId)
    {
        Amount(amount);
        if (wallet.AvailableBalance < amount) throw new BusinessException("Số dư ví người dùng không đủ.", 409);
        wallet.AvailableBalance -= amount; Entry(store, wallet, -amount, type, referenceType, referenceId);
    }
    private static void Entry(ICommerceStore store, UserWallet wallet, decimal amount, string type, string referenceType, Guid referenceId)
    {
        if (!store.HasTransaction) throw new InvalidOperationException("User wallet changes require a transaction.");
        wallet.UpdatedAt = DateTimeOffset.UtcNow;
        store.Set<UserWalletTransaction>().Add(new() { WalletId = wallet.Id, Type = type, Amount = amount, BalanceAfter = wallet.AvailableBalance, ReferenceType = referenceType, ReferenceId = referenceId });
    }
}
