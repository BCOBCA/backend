using BCOBCA.DAL.Context;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed class UserWalletModelTests
{
    [Fact]
    public void WithdrawalsKeepAnExplicitUserWalletSourceSeparateFromLegacyAffiliateWallets()
    {
        using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql("Host=127.0.0.1;Database=model_only;Username=postgres").Options);
        var withdrawal = db.Model.FindEntityType(typeof(BCOBCA.DAL.Entities.AffiliateWithdrawal))!;
        Assert.NotNull(withdrawal.FindProperty("UserWalletId"));
        Assert.True(withdrawal.FindProperty("WalletId")!.IsNullable);
    }
    [Fact]
    public void UserMoneyHasSeparateWalletLedgerAndTransferRecords()
    {
        using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql("Host=127.0.0.1;Database=model_only;Username=postgres").Options);
        var names = db.Model.GetEntityTypes().Select(t => t.ClrType.Name).ToArray();
        Assert.Contains("UserWallet", names);
        Assert.Contains("UserWalletTransaction", names);
        Assert.Contains("AffiliateWalletTransfer", names);
    }
}
