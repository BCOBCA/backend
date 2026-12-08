using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Microsoft.Extensions.Configuration;
using System.Security.Cryptography;

namespace BCOBCA.Tests;

public sealed partial class UserWalletFlowTests
{
    private static readonly IConfiguration Config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Security:BankDataKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) }).Build();
    private static UserWalletService Service(ApplicationDbContext db) => new(new CommerceStore(db), Config);
    private static async Task<(Guid User, Guid Other, Guid Source)> Seed(ApplicationDbContext db)
    {
        var account = new Account { Email = "wallet@example.test", Status = 1 };
        var otherAccount = new Account { Email = "other-wallet@example.test", Status = 1 };
        var user = new User { AccountId = account.Id, Nickname = "Wallet tester", ReferralCode = "WALLET-TEST", DateOfBirth = new(2000, 1, 1) };
        var other = new User { AccountId = otherAccount.Id, ReferralCode = "WALLET-OTHER", DateOfBirth = new(2000, 1, 1) };
        var profile = new AffiliateProfile { UserId = user.Id, AffiliateCode = "WALLET-TEST", Status = "ACTIVE", JoinedAt = DateTimeOffset.UtcNow };
        var source = new AffiliateWallet { AffiliateProfileId = profile.Id, AvailableBalance = 1000, PendingBalance = 500, Currency = "VND", UpdatedAt = DateTimeOffset.UtcNow };
        db.AddRange(account, otherAccount, user, other, profile, source);
        await db.SaveChangesAsync(); return (user.Id, other.Id, source.Id);
    }

    [Fact]
    public async Task TransferIsAtomicIdempotentAndOwnedWithSeparateLedgers()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var seeded = await Seed(db); var service = Service(db);
            Assert.Equal(0, (await service.GetAsync(seeded.User, default)).AvailableBalance);
            var id = await service.TransferAffiliateAsync(seeded.User, "transfer-one", new(300), default);
            Assert.Equal(id, await service.TransferAffiliateAsync(seeded.User, "transfer-one", new(300.00m), default));
            var conflict = await Assert.ThrowsAsync<BusinessException>(() => service.TransferAffiliateAsync(seeded.User, "transfer-one", new(301), default));
            Assert.Equal(409, conflict.StatusCode);
            Assert.Equal(700, (await db.Set<AffiliateWallet>().SingleAsync(w => w.Id == seeded.Source)).AvailableBalance);
            Assert.Equal(300, (await service.GetAsync(seeded.User, default)).AvailableBalance);
            Assert.Equal(0, (await service.GetAsync(seeded.Other, default)).AvailableBalance);
            var transfer = await db.Set<AffiliateWalletTransfer>().SingleAsync(); Assert.Equal(id, transfer.Id);
            var outgoing = await db.Set<AffiliateWalletTransaction>().SingleAsync(t => t.ReferenceId == id);
            var incoming = await db.Set<UserWalletTransaction>().SingleAsync(t => t.ReferenceId == id);
            Assert.Equal(-300, outgoing.Amount); Assert.Equal(300, incoming.Amount); Assert.Equal(0, outgoing.Amount + incoming.Amount);
            Assert.Single((await service.TransactionsAsync(seeded.User, new CatalogQuery(), default)).Items);
            Assert.Empty((await service.TransactionsAsync(seeded.Other, new CatalogQuery(), default)).Items);
            await Assert.ThrowsAsync<BusinessException>(() => service.TransferAffiliateAsync(seeded.Other, "other-user", new(10), default));
            Assert.Single(await db.Set<AffiliateWalletTransfer>().ToArrayAsync());
        });
    }

    [Fact]
    public async Task UnsettledFundsDebtAndInvalidAmountsCannotBeTransferred()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var seeded = await Seed(db); var service = Service(db);
            foreach (var amount in new[] { 0m, -1m, .001m, 1001m })
                await Assert.ThrowsAsync<BusinessException>(() => service.TransferAffiliateAsync(seeded.User, "invalid-" + amount, new(amount), default));
            var source = await db.Set<AffiliateWallet>().SingleAsync(w => w.Id == seeded.Source);
            source.DebtBalance = 1; await db.SaveChangesAsync();
            await Assert.ThrowsAsync<BusinessException>(() => service.TransferAffiliateAsync(seeded.User, "debt", new(1), default));
            Assert.Equal(1000, source.AvailableBalance); Assert.Equal(500, source.PendingBalance);
            Assert.Empty(await db.Set<UserWalletTransaction>().ToArrayAsync());
        });
    }

    [Fact]
    public async Task UserWithdrawalHoldsFundsAndRejectionReturnsThemOnlyToTheUserWallet()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var seeded = await Seed(db); var service = Service(db);
            var admin = new Account { Email = "wallet-admin@example.test", Role = "Admin", Status = 1 }; db.Add(admin);
            var settings = await db.Set<WithdrawalConfiguration>().SingleAsync();
            settings.FeeAmount = 100; settings.MinimumAmount = 200; settings.MaximumAmount = 1000000; settings.Revision = Guid.NewGuid();
            await db.SaveChangesAsync();
            await service.TransferAffiliateAsync(seeded.User, "fund-withdrawal", new(500), default);
            var input = new WithdrawalRequest(300, "VCB", "0123456789", "NGUYEN VAN A", ExpectedConfigurationRevision: settings.Revision);
            var requestId = await service.WithdrawAsync(seeded.User, "withdrawal-one", input, default);
            Assert.Equal(requestId, await service.WithdrawAsync(seeded.User, "withdrawal-one", input, default));
            var snapshot = await service.GetAsync(seeded.User, default);
            Assert.Equal(200, snapshot.AvailableBalance); Assert.Equal(300, snapshot.PendingBalance);
            var request = await db.Set<AffiliateWithdrawal>().SingleAsync(w => w.Id == requestId);
            Assert.Null(request.WalletId); Assert.NotNull(request.UserWalletId);
            Assert.Equal(100, request.FeeAmount); Assert.Equal(200, request.NetAmount);
            var list = await service.WithdrawalsAsync(seeded.User, new CatalogQuery(), default);
            Assert.Single(list.Items); Assert.DoesNotContain("0123456789", list.Items[0].AccountNumber);
            Assert.Empty((await service.WithdrawalsAsync(seeded.Other, new CatalogQuery(), default)).Items);
            var finance = new FinanceService(new CommerceStore(db), Config);
            await finance.SetWithdrawalStatusAsync(admin.Id, requestId, new("REJECTED", RejectionReason: "Thông tin cần kiểm tra lại"), default);
            await finance.SetWithdrawalStatusAsync(admin.Id, requestId, new("REJECTED", RejectionReason: "Thông tin cần kiểm tra lại"), default);
            snapshot = await service.GetAsync(seeded.User, default);
            Assert.Equal(500, snapshot.AvailableBalance); Assert.Equal(0, snapshot.PendingBalance);
            Assert.Equal(500, (await db.Set<AffiliateWallet>().SingleAsync(w => w.Id == seeded.Source)).AvailableBalance);
            Assert.Single(await db.Set<UserWalletTransaction>().Where(t => t.ReferenceId == requestId && t.Type == "WITHDRAWAL_RELEASE").ToArrayAsync());
            var paidId = await service.WithdrawAsync(seeded.User, "withdrawal-paid", input with { Amount = 200 }, default);
            await finance.SetWithdrawalStatusAsync(admin.Id, paidId, new("APPROVED"), default);
            await finance.SaveWithdrawalProofAsync(admin.Id, paidId, Proof, default);
            await finance.SetWithdrawalStatusAsync(admin.Id, paidId, new("PAID", "USER-WALLET-PAYOUT"), default);
            snapshot = await service.GetAsync(seeded.User, default);
            Assert.Equal(300, snapshot.AvailableBalance); Assert.Equal(0, snapshot.PendingBalance);
            var queue = await finance.AdminUserWithdrawalsAsync(admin.Id, new(Status: "PAID"), default);
            Assert.Equal(paidId, Assert.Single(queue.Items).Id);
            Assert.StartsWith("****", queue.Items[0].AccountNumber);
            Assert.Empty((await service.WithdrawalsAsync(seeded.Other, new(), default)).Items);
            var forbidden = await Assert.ThrowsAsync<BusinessException>(() => finance.AdminUserWithdrawalsAsync(seeded.Other, new(), default));
            Assert.Equal(403, forbidden.StatusCode);
        });
    }

    [Fact]
    public async Task NewDirectAffiliateWithdrawalRequestsAreRejectedAtTheApiBoundary()
    {
        var controller = new BCOBCA.API.Controllers.FinanceController(null!, null!);
        var failure = await Assert.ThrowsAsync<BusinessException>(() => controller.Withdraw(new(100), default));
        Assert.Equal(409, failure.StatusCode);
    }

    [Fact]
    public async Task ConcurrentTransfersCannotSpendTheSameAffiliateBalanceTwice()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            Guid user, source;
            await using (var seed = new ApplicationDbContext(options))
            {
                var data = await Seed(seed); user = data.User; source = data.Source;
                await Service(seed).GetAsync(user, default);
            }
            async Task<bool> Transfer(string key)
            {
                await using var db = new ApplicationDbContext(options);
                try { await Service(db).TransferAffiliateAsync(user, key, new(700), default); return true; }
                catch (BusinessException) { return false; }
                catch (Exception e) when (DatabaseConflicts.IsConcurrency(e)) { return false; }
            }
            var results = await Task.WhenAll(Transfer("concurrent-a"), Transfer("concurrent-b"));
            Assert.Single(results, success => success);
            await using var check = new ApplicationDbContext(options);
            var affiliate = await check.Set<AffiliateWallet>().SingleAsync(w => w.Id == source);
            var wallet = await check.Set<UserWallet>().SingleAsync(w => w.UserId == user);
            Assert.Equal(300, affiliate.AvailableBalance); Assert.Equal(700, wallet.AvailableBalance);
            Assert.Equal(1000, affiliate.AvailableBalance + wallet.AvailableBalance);
            Assert.Single(await check.Set<AffiliateWalletTransfer>().ToArrayAsync());
        });
    }
}
