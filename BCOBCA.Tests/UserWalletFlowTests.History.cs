using BCOBCA.BLL.Common;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class UserWalletFlowTests
{
    [Fact]
    public async Task UnifiedUserHistoryDeduplicatesWithdrawalsAndSeparatesIncomingOutgoingMoney()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var data = await Seed(db); var service = Service(db);
            var admin = new Account { Email = "unified-wallet-admin@example.test", Role = "Admin", Status = 1 }; db.Add(admin);
            var settings = await db.Set<WithdrawalConfiguration>().SingleAsync(); settings.FeeAmount = 10; settings.MinimumAmount = 100; settings.MaximumAmount = 1000; settings.Revision = Guid.NewGuid();
            await db.SaveChangesAsync();
            await service.TransferAffiliateAsync(data.User, "unified-funding", new(700), default);
            var pending = await service.WithdrawAsync(data.User, "unified-pending", new(300, "VCB", "0123456789", "NGUYEN VAN A", ExpectedConfigurationRevision: settings.Revision), default);
            var rejected = await service.WithdrawAsync(data.User, "unified-rejected", new(200, "VCB", "0123456789", "NGUYEN VAN A", ExpectedConfigurationRevision: settings.Revision), default);
            var finance = new FinanceService(new BCOBCA.DAL.Repositories.CommerceStore(db), Config);
            await finance.SetWithdrawalStatusAsync(admin.Id, rejected, new("REJECTED", RejectionReason: "Thông tin cần kiểm tra lại"), default);
            var paid = await service.WithdrawAsync(data.User, "unified-paid", new(200, "VCB", "0123456789", "NGUYEN VAN A", ExpectedConfigurationRevision: settings.Revision), default);
            await finance.SetWithdrawalStatusAsync(admin.Id, paid, new("APPROVED"), default);
            await finance.SaveWithdrawalProofAsync(admin.Id, paid, Proof, default);
            await finance.SetWithdrawalStatusAsync(admin.Id, paid, new("PAID", "UNIFIED-BANK-PAID"), default);
            var ledgerCount = await db.Set<UserWalletTransaction>().CountAsync();
            var history = await service.HistoryAsync(data.User, new(PageSize: 20), default);
            Assert.Equal(4, history.TotalItems); Assert.Equal(4, history.Items.Select(x => x.Id).Distinct().Count());
            Assert.DoesNotContain(history.Items, x => x.Type is "WITHDRAWAL_HOLD" or "WITHDRAWAL_RELEASE");
            var incoming = Assert.Single(history.Items, x => x.Direction == "IN"); Assert.Equal(700, incoming.Amount); Assert.Equal("SUCCESS", incoming.Status);
            Assert.Equal("PENDING", Assert.Single(history.Items, x => x.Id == pending).Status);
            Assert.Equal("REFUNDED", Assert.Single(history.Items, x => x.Id == rejected).Status);
            var payout = Assert.Single(history.Items, x => x.Id == paid);
            Assert.Equal(-200, payout.Amount); Assert.Equal(10, payout.FeeAmount); Assert.Equal(190, payout.NetAmount); Assert.Equal("PAID", payout.Status);
            Assert.StartsWith("****", payout.AccountNumber); Assert.Equal("UNIFIED-BANK-PAID", payout.ReferenceCode);
            Assert.Equal(3, (await service.HistoryAsync(data.User, new(PageSize: 1), default, direction: "out")).TotalItems);
            Assert.Equal(1, (await service.HistoryAsync(data.User, new(), default, direction: "in")).TotalItems);
            Assert.Single((await service.HistoryAsync(data.User, new(Search: "UNIFIED-BANK-PAID"), default)).Items);
            var first = await service.HistoryAsync(data.User, new(PageSize: 2), default);
            var second = await service.HistoryAsync(data.User, new(Page: 2, PageSize: 2), default);
            Assert.Equal(2, second.Items.Count); Assert.Empty(first.Items.Select(x => x.Id).Intersect(second.Items.Select(x => x.Id)));
            Assert.Empty((await service.HistoryAsync(data.Other, new(), default)).Items);
            await Assert.ThrowsAsync<BusinessException>(() => service.HistoryAsync(data.User, new(), default, direction: "invalid"));
            Assert.Equal(ledgerCount, await db.Set<UserWalletTransaction>().CountAsync());
            Assert.Equal(200, (await service.GetAsync(data.User, default)).AvailableBalance);
        });
    }
}
