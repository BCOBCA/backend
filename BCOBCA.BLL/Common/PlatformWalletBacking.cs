using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Common;

public static class PlatformWalletBacking
{
    public static async Task<decimal> CashAsync(ICommerceStore store,CancellationToken ct)
    {
        var economics = PlatformEconomicEvents.Query(store,true).Where(e => e.CreatedAt <= DateTimeOffset.UtcNow);
        var manual = await store.Set<PlatformWalletEntry>().SumAsync(e => e.CashDelta,ct);
        // Reversing book outflow is not evidence that its bank money was recovered.
        var unverifiedCorrections = await store.Set<PlatformWalletEntry>().Where(e => e.ReversalOfEntryId != null && e.CashDelta > 0).SumAsync(e => e.CashDelta,ct);
        var received = await store.Set<PlatformWalletCashReceipt>().SumAsync(e => e.Amount,ct);
        var costs = await economics.Where(e => e.Category == "COST" && e.Amount > 0).SumAsync(e => e.Amount,ct);
        var feeReversals = await economics.Where(e => e.Category == "REVENUE" && e.Amount < 0).SumAsync(e => e.Amount,ct);
        return manual - unverifiedCorrections + received - costs + feeReversals;
    }
    public static async Task<decimal> HeldAsync(ICommerceStore store,CancellationToken ct)
        => await store.Set<PlatformWalletEntry>().SumAsync(e => e.HeldDelta,ct)
            + await store.Set<AffiliateSponsorship>().Where(s => !store.Set<PlatformWalletReserve>().Any(r => r.Kind == "AFFILIATE" && r.SourceId == s.Id && r.IsFunded)).SumAsync(s => s.CommittedAmount,ct);
    public static async Task<bool> CoversCommitmentsAsync(ICommerceStore store,CancellationToken ct)
        => await CashAsync(store,ct) >= await HeldAsync(store,ct);
    public static async Task CoordinateAsync(ICommerceStore store,CancellationToken ct)
    {
        if (!store.HasTransaction) throw new InvalidOperationException("Platform funding coordination requires a transaction.");
        var wallet = await store.Set<PlatformWallet>().FromSqlInterpolated($"SELECT * FROM \"PlatformWallets\" WHERE \"Id\" = {PlatformWallet.SingletonId} FOR UPDATE").SingleAsync(ct);
        wallet.Revision = Guid.NewGuid();wallet.UpdatedAt = DateTimeOffset.UtcNow;
    }
}
