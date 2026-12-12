using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Theory]
    [InlineData("TOPUP")]
    [InlineData("EXPENSE")]
    [InlineData("WITHDRAW")]
    public async Task PlatformWalletManualCashCanBeReversedOnlyOnceAndHoldCannotBeReversed(string kind)
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db);
            await f.Initialize(platformCapital: 100000);
            var wallet = new PlatformWalletService(f.Repo);
            await wallet.SaveBankAsync(f.Admin.Id, new("Ngân hàng kiểm thử", "123456789", "SAN KIEM THU"), default);
            var commandId = Guid.NewGuid();
            await wallet.CreateRequestAsync(f.Admin.Id, new(commandId, kind, 20000, "Giao dịch kiểm thử điều chỉnh"), default);
            if (kind != "TOPUP")
            {
                var hold = await db.Set<PlatformWalletEntry>().AsNoTracking()
                    .SingleAsync(e => e.SourceId == commandId && e.Type == "HOLD");
                await Assert.ThrowsAsync<BusinessException>(() => wallet.ReverseEntryAsync(
                    f.Admin.Id, hold.Id, "Không được đảo khoản giữ cam kết", default));
                db.ChangeTracker.Clear();
            }
            await wallet.ConfirmAsync(f.Admin.Id, commandId, "BANK-CONTROL-" + commandId, default);
            db.ChangeTracker.Clear();
            var cashEntry = await db.Set<PlatformWalletEntry>().AsNoTracking()
                .SingleAsync(e => e.SourceId == commandId && e.Type == kind);

            await wallet.ReverseEntryAsync(f.Admin.Id, cashEntry.Id, "Điều chỉnh giao dịch nhập nhầm đã xác minh", default);
            db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(() => wallet.ReverseEntryAsync(
                f.Admin.Id, cashEntry.Id, "Không được đảo giao dịch thêm một lần", default));
            db.ChangeTracker.Clear();

            Assert.Single(await db.Set<PlatformWalletEntry>().AsNoTracking()
                .Where(e => e.ReversalOfEntryId == cashEntry.Id).ToArrayAsync());
            var overview = await wallet.OverviewAsync(f.Admin.Id, WalletRegressionToday, WalletRegressionToday, default);
            Assert.Equal(100000m, overview.Total);
            Assert.Equal(0m, overview.Held);
            Assert.Equal(100000m, overview.Period.Topups);
            Assert.Equal(0m, overview.Period.Withdrawals);
            Assert.Equal(0m, overview.Period.Cost);
            Assert.All(overview.Daily, day => Assert.Equal(0m, day.Cost));
        });
    }

    [Fact]
    public async Task PlatformWalletIncreasingTrackedAffiliateBudgetCannotBypassAvailableCashAndRollbackPreservesFunding()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db);
            await f.Initialize(platformCapital: 100000);
            var wallet = new PlatformWalletService(f.Repo);
            var program = new AffiliateSponsorship
            {
                Name = "Ngân sách đã cấp vốn", Status = "ACTIVE", Rate = .05m, Budget = 70000,
                StartsAt = DateTimeOffset.UtcNow.AddDays(-1), EndsAt = DateTimeOffset.UtcNow.AddDays(1)
            };
            db.Add(program);
            await db.SaveChangesAsync();
            await f.FundSponsorshipsAsync();
            db.ChangeTracker.Clear();
            Assert.Equal(70000m, (await db.Set<PlatformWalletReserve>().AsNoTracking()
                .SingleAsync(r => r.SourceId == program.Id)).HeldAmount);

            await using (var tx = await f.Repo.BeginTransactionAsync(default))
            {
                var edited = await db.Set<AffiliateSponsorship>().SingleAsync(p => p.Id == program.Id);
                // Production updates this tracked entity before asking the wallet
                // to approve its increased funding within the same transaction.
                edited.Budget = 120000;
                await Assert.ThrowsAsync<BusinessException>(() =>
                    wallet.FundAffiliateAsync(f.Admin.Id, edited, default));
            }
            db.ChangeTracker.Clear();

            Assert.Equal(70000m, (await db.Set<AffiliateSponsorship>().AsNoTracking()
                .SingleAsync(p => p.Id == program.Id)).Budget);
            Assert.Equal(70000m, (await db.Set<PlatformWalletReserve>().AsNoTracking()
                .SingleAsync(r => r.SourceId == program.Id)).HeldAmount);
            var overview = await wallet.OverviewAsync(f.Admin.Id, WalletRegressionToday, WalletRegressionToday, default);
            Assert.Equal(70000m, overview.Held);
            Assert.Equal(30000m, overview.Available);
            Assert.Equal(70000m, await db.Set<PlatformWalletEntry>().SumAsync(e => e.HeldDelta));
        });
    }

    [Fact]
    public async Task PlatformWalletCashReceiptCapsRecognizedFeeAndDoesNotRecordBookIncomeTwice()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db);
            await f.Initialize();
            await f.Add("WALLET-CASH-CONTROL", 8, "ONLINE");
            Assert.True(await f.Ledger.SettleOneAsync(default));
            db.ChangeTracker.Clear();
            var wallet = new PlatformWalletService(f.Repo);
            var source = Assert.Single(await PlatformEconomicEvents.Query(f.Repo, true)
                .Where(e => e.Category == "REVENUE" && e.Amount > 0).ToArrayAsync());
            var before = await wallet.OverviewAsync(f.Admin.Id, WalletRegressionToday, WalletRegressionToday, default);
            Assert.Equal(5000m, before.Total);
            await Assert.ThrowsAsync<BusinessException>(() => wallet.CreateRequestAsync(f.Admin.Id,
                new(Guid.NewGuid(), "EXPENSE", 1000, "Phí mới ghi nhận chưa thực thu"), default));
            db.ChangeTracker.Clear();

            await wallet.RecordCashReceiptAsync(f.Admin.Id, new("FEE", source.Reference, 3000, "BANK-FEE-FIRST"), default);
            db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(() => wallet.RecordCashReceiptAsync(
                f.Admin.Id, new("FEE", source.Reference, 2100, "BANK-FEE-EXCESS"), default));
            db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(() => wallet.RecordCashReceiptAsync(
                f.Admin.Id, new("FEE", source.Reference, 1000, "BANK-FEE-FIRST"), default));
            db.ChangeTracker.Clear();
            await wallet.RecordCashReceiptAsync(f.Admin.Id, new("FEE", source.Reference, 2000, "BANK-FEE-REMAINDER"), default);
            db.ChangeTracker.Clear();

            Assert.Equal(5000m, await db.Set<PlatformWalletCashReceipt>().SumAsync(r => r.Amount));
            var after = await wallet.OverviewAsync(f.Admin.Id, WalletRegressionToday, WalletRegressionToday, default);
            Assert.Equal(before.Total, after.Total);
            Assert.Equal(before.Period.Income, after.Period.Income);
            var expense = await wallet.CreateRequestAsync(f.Admin.Id,
                new(Guid.NewGuid(), "EXPENSE", 5000, "Chi bằng khoản phí đã đối soát thực thu"), default);
            Assert.Equal("PENDING", expense.Status);
        });
    }

    [Fact]
    public async Task PlatformWalletVoucherPublicationNeedsActualCashBackingBeyondRecognizedIncome()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db);
            await f.Initialize();
            await f.Add("WALLET-VOUCHER-CASH", 8, "ONLINE");
            Assert.True(await f.Ledger.SettleOneAsync(default));
            db.ChangeTracker.Clear();

            await Assert.ThrowsAsync<BusinessException>(() =>
                IssueWalletRegressionVoucher(f, "CASHBACKEDVOUCHER", value: 1000));
            db.ChangeTracker.Clear();
            Assert.Empty(await db.Set<PlatformVoucherBudget>().AsNoTracking().ToArrayAsync());
            var wallet = new PlatformWalletService(f.Repo);
            var fee = Assert.Single(await PlatformEconomicEvents.Query(f.Repo, true)
                .Where(e => e.Category == "REVENUE" && e.Amount > 0).ToArrayAsync());
            await wallet.RecordCashReceiptAsync(f.Admin.Id,
                new("FEE", fee.Reference, 1000, "BANK-VOUCHER-FUNDING"), default);
            db.ChangeTracker.Clear();
            await IssueWalletRegressionVoucher(f, "CASHBACKEDVOUCHER", value: 1000);

            var overview = await wallet.OverviewAsync(f.Admin.Id, WalletRegressionToday, WalletRegressionToday, default);
            Assert.Equal(1000m, overview.Held);
            Assert.Equal(5000m, overview.Total);
            await Assert.ThrowsAsync<BusinessException>(() => wallet.CreateRequestAsync(f.Admin.Id,
                new(Guid.NewGuid(), "EXPENSE", 1000, "Không chi lại phần tiền đã giữ voucher"), default));
        });
    }

    [Fact]
    public async Task PlatformWalletFundsRemainingAffiliateBudgetAndPauseKeepsOnlyCommittedMoney()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db);
            await f.Initialize(platformCapital: 100000);
            var wallet = new PlatformWalletService(f.Repo);
            var program = new AffiliateSponsorship
            {
                Name = "Tài trợ có tiền bảo đảm", Status = "ACTIVE", Scope = "ALL", Rate = .05m,
                Budget = 80000, SettledAmount = 10000, CommittedAmount = 20000,
                StartsAt = DateTimeOffset.UtcNow.AddDays(-1), EndsAt = DateTimeOffset.UtcNow.AddDays(1)
            };
            db.Add(program);
            await db.SaveChangesAsync();
            Assert.False(await AffiliateSponsorshipBudget.Available(f.Repo, f.Product, DateTimeOffset.UtcNow)
                .AnyAsync(p => p.Id == program.Id));
            await Assert.ThrowsAsync<InvalidOperationException>(() => wallet.FundAffiliateAsync(f.Admin.Id, program, default));
            await using (var tx = await f.Repo.BeginTransactionAsync(default))
            {
                await wallet.FundAffiliateAsync(f.Admin.Id, program, default);
                await f.Repo.SaveChangesAsync(default);
                await tx.CommitAsync(default);
            }
            db.ChangeTracker.Clear();
            var reserve = await db.Set<PlatformWalletReserve>().AsNoTracking().SingleAsync(r => r.SourceId == program.Id);
            Assert.True(reserve.IsFunded);
            Assert.Equal(70000m, reserve.HeldAmount);
            Assert.True(await AffiliateSponsorshipBudget.Available(f.Repo, f.Product, DateTimeOffset.UtcNow)
                .AnyAsync(p => p.Id == program.Id));
            var activeOverview = await wallet.OverviewAsync(f.Admin.Id, WalletRegressionToday, WalletRegressionToday, default);
            Assert.Equal(70000m, activeOverview.Held);
            Assert.Equal(70000m, Assert.Single(activeOverview.Holds, h => h.Kind == "AFFILIATE" && h.Id == program.Id).Amount);

            await using (var tx = await f.Repo.BeginTransactionAsync(default))
            {
                var competing = new AffiliateSponsorship
                {
                    Name = "Chương trình vượt số dư", Status = "ACTIVE", Rate = .05m, Budget = 50000,
                    StartsAt = DateTimeOffset.UtcNow.AddDays(-1), EndsAt = DateTimeOffset.UtcNow.AddDays(1)
                };
                db.Add(competing);
                await f.Repo.SaveChangesAsync(default);
                await Assert.ThrowsAsync<BusinessException>(() => wallet.FundAffiliateAsync(f.Admin.Id, competing, default));
            }
            db.ChangeTracker.Clear();
            await using (var tx = await f.Repo.BeginTransactionAsync(default))
            {
                var paused = await db.Set<AffiliateSponsorship>().SingleAsync(p => p.Id == program.Id);
                paused.Status = "PAUSED";
                await f.Repo.SaveChangesAsync(default);
                await wallet.FundAffiliateAsync(f.Admin.Id, paused, default);
                await f.Repo.SaveChangesAsync(default);
                await tx.CommitAsync(default);
            }
            db.ChangeTracker.Clear();

            var overview = await wallet.OverviewAsync(f.Admin.Id, WalletRegressionToday, WalletRegressionToday, default);
            Assert.Equal(20000m, overview.Held);
            Assert.Equal(80000m, overview.Available);
            Assert.Equal(20000m, Assert.Single(overview.Holds, h => h.Kind == "AFFILIATE" && h.Id == program.Id).Amount);
            Assert.Equal(20000m, (await db.Set<PlatformWalletReserve>().AsNoTracking()
                .SingleAsync(r => r.SourceId == program.Id)).HeldAmount);
            Assert.False(await AffiliateSponsorshipBudget.Available(f.Repo, f.Product, DateTimeOffset.UtcNow)
                .AnyAsync(p => p.Id == program.Id));
        });
    }
}
