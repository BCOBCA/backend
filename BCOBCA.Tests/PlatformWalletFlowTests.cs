using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed class PlatformWalletFlowTests
{
    private static async Task<Guid> Admin(ApplicationDbContext db)
    {
        var admin = new Account { Email = "wallet-admin@example.test", Role = "Admin", Status = 1 };
        db.Add(admin); await db.SaveChangesAsync(); return admin.Id;
    }
    private static DateOnly Today => CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
    private static PlatformWalletService Wallet(ApplicationDbContext db) => new(new CommerceStore(db));
    private static async Task Fund(PlatformWalletService service, Guid actor, decimal amount)
    {
        var request = await service.CreateRequestAsync(actor, new(Guid.NewGuid(), "TOPUP", amount, "Bổ sung vốn"), default);
        await service.ConfirmAsync(actor, request.Id, "BANK-" + request.Id, default);
    }

    [Fact]
    public async Task TopupRequiresConfirmationAndCannotBeCountedTwice()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var actor = await Admin(db); var service = Wallet(db);
            var command = new PlatformWalletCommand(Guid.NewGuid(), "TOPUP", 2000000, "Nạp thử");
            var request = await service.CreateRequestAsync(actor, command, default);
            Assert.Equal(request.Id, (await service.CreateRequestAsync(actor, command, default)).Id);
            Assert.Equal(0, (await service.OverviewAsync(actor, Today, Today, default)).Available);
            await service.ConfirmAsync(actor, request.Id, "BANK-ONE", default);
            await service.ConfirmAsync(actor, request.Id, "BANK-ONE", default);
            var overview = await service.OverviewAsync(actor, Today, Today, default);
            Assert.Equal(2000000, overview.Available); Assert.Equal(0, overview.Period.Income); Assert.Equal(2000000, overview.Period.Topups);
            Assert.Single(overview.Recent);
            await Assert.ThrowsAsync<BusinessException>(() => service.CreateRequestAsync(actor, command with { Amount = 1 }, default));
        });
    }

    [Fact]
    public async Task WithdrawalReservesThenCancelsOrCompletesWithoutDoubleDebit()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var actor = await Admin(db); var service = Wallet(db);
            await service.SaveBankAsync(actor, new("Ngân hàng thử", "123456789", "VI SAN"), default); await Fund(service, actor, 1000000);
            var request = await service.CreateRequestAsync(actor, new(Guid.NewGuid(), "WITHDRAW", 400000, "Rút tiền"), default);
            var pending = await service.OverviewAsync(actor, Today, Today, default);
            Assert.Equal(600000, pending.Available); Assert.Equal(400000, pending.Held);
            await service.CancelAsync(actor, request.Id, default); await service.CancelAsync(actor, request.Id, default);
            Assert.Equal(1000000, (await service.OverviewAsync(actor, Today, Today, default)).Available);
            db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(() => service.CreateRequestAsync(actor, new(Guid.NewGuid(), "WITHDRAW", 1000001, "Vượt số dư"), default));
            db.ChangeTracker.Clear();
            var paid = await service.CreateRequestAsync(actor, new(Guid.NewGuid(), "WITHDRAW", 300000, "Rút thực tế"), default);
            await service.ConfirmAsync(actor, paid.Id, "BANK-OUT", default); await service.ConfirmAsync(actor, paid.Id, "BANK-OUT", default);
            var final = await service.OverviewAsync(actor, Today, Today, default);
            Assert.Equal(700000, final.Total); Assert.Equal(0, final.Held); Assert.Equal(0, final.Period.Cost); Assert.Equal(300000, final.Period.Withdrawals);
        });
    }

    [Fact]
    public async Task VoucherIssuanceIsAtomicAndExpiryReleasesUnusedBudget()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var actor = await Admin(db); var service = Wallet(db);
            var catalog = new AdminCatalogService(new CommerceStore(db));
            var input = new VoucherInput("WALLET20K", "Voucher", "Ngân sách thử", "FIXED", 20000, 0, 1, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1), [], UsageLimit: 100);
            await Assert.ThrowsAsync<BusinessException>(() => catalog.SaveVoucherAsync(actor, null, input, default));
            db.ChangeTracker.Clear(); Assert.False(await db.Vouchers.AnyAsync(v => v.Code == "WALLET20K"));
            await Fund(service, actor, 3000000);
            var id = await catalog.SaveVoucherAsync(actor, null, input, default);
            var held = await service.OverviewAsync(actor, Today, Today, default);
            Assert.Equal(1000000, held.Available); Assert.Equal(2000000, held.Held); Assert.Single(held.Holds);
            (await db.Vouchers.SingleAsync(v => v.Id == id)).ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1); await db.SaveChangesAsync();
            var released = await service.OverviewAsync(actor, Today, Today, default);
            Assert.Equal(3000000, released.Available); Assert.Equal(0, released.Held); Assert.Equal(0, released.Period.Cost);
            Assert.Contains(released.Recent, r => r.Type == "RELEASE");
        });
    }

    [Fact]
    public async Task ManualExpenseIsCountedOnlyAfterConfirmationAndDoesNotRequireOwnReceivingBank()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var actor = await Admin(db); var service = Wallet(db); await Fund(service, actor, 1000000);
            var request = await service.CreateRequestAsync(actor, new(Guid.NewGuid(), "EXPENSE", 250000, "Thanh toán dịch vụ bên ngoài"), default);
            var pending = await service.OverviewAsync(actor, Today, Today, default);
            Assert.Equal(750000, pending.Available); Assert.Equal(0, pending.Period.Cost); Assert.Empty(request.Bank.AccountNumber);
            await service.ConfirmAsync(actor, request.Id, "EXPENSE-REFERENCE", default);
            var paid = await service.OverviewAsync(actor, Today, Today, default);
            Assert.Equal(750000, paid.Available); Assert.Equal(250000, paid.Period.Cost); Assert.Equal(-250000, paid.Period.Net); Assert.Equal(0, paid.Held);
        });
    }

    [Fact]
    public async Task ConcurrentWithdrawalsCannotSpendTheSameBalance()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var actor = await Admin(db); var service = Wallet(db);
            await service.SaveBankAsync(actor, new("Ngân hàng thử", "123456789", "VI SAN"), default); await Fund(service, actor, 1000000);
            async Task<bool> Attempt() {
                await using var concurrent = new ApplicationDbContext(options);
                try { await Wallet(concurrent).CreateRequestAsync(actor, new(Guid.NewGuid(), "WITHDRAW", 700000, "Rút đồng thời"), default); return true; }
                catch (BusinessException e) when (e.StatusCode == 409) { return false; }
                catch (Exception e) when (DatabaseConflicts.IsConcurrency(e)) { return false; }
            }
            var results = await Task.WhenAll(Attempt(), Attempt()); Assert.Single(results, x => x);
            db.ChangeTracker.Clear(); var balance = await service.OverviewAsync(actor, Today, Today, default);
            Assert.Equal(300000, balance.Available); Assert.Equal(700000, balance.Held);
        });
    }

    [Fact]
    public async Task UnauthorizedAccountCannotReadWalletAndBankReferenceCannotBeReused()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var actor = await Admin(db); var service = Wallet(db);
            await Assert.ThrowsAsync<BusinessException>(() => service.OverviewAsync(Guid.NewGuid(), Today, Today, default));
            await Fund(service, actor, 1000);
            var first = await service.CreateRequestAsync(actor, new(Guid.NewGuid(), "TOPUP", 500, "Một"), default);
            var second = await service.CreateRequestAsync(actor, new(Guid.NewGuid(), "TOPUP", 500, "Hai"), default);
            await service.ConfirmAsync(actor, first.Id, "SAME-REFERENCE", default);
            await Assert.ThrowsAsync<BusinessException>(() => service.ConfirmAsync(actor, second.Id, "SAME-REFERENCE", default));
        });
    }
}
