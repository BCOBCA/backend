using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class UserWalletFlowTests
{
    private static readonly WithdrawalProofRequest Proof = new("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a0e8AAAAASUVORK5CYII=", "image/png");

    [Fact]
    public async Task UserWithdrawalManagementRequiresEvidenceAndReasonsAndNotifiesWithoutDoubleMoneyMovement()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var data = await Seed(db); var service = Service(db);
            var admin = new Account { Email = "withdrawal-reviewer@example.test", Role = "Admin", Status = 1 }; db.Add(admin);
            var settings = await db.Set<WithdrawalConfiguration>().SingleAsync(); settings.MinimumAmount = 100; settings.MaximumAmount = 1000; settings.FeeAmount = 10; settings.Revision = Guid.NewGuid(); await db.SaveChangesAsync();
            await service.TransferAffiliateAsync(data.User, "manage-fund", new(700), default);
            var input = new WithdrawalRequest(300, "MBBank", "0123456789", "NGUYEN VAN A", ExpectedConfigurationRevision: settings.Revision);
            var id = await service.WithdrawAsync(data.User, "manage-withdrawal", input, default);
            Assert.Equal(id, await service.WithdrawAsync(data.User, "manage-withdrawal", input, default));
            Assert.Single(await db.Set<Notification>().Where(n => n.RecipientAccountId == admin.Id && n.TargetId == id).ToArrayAsync());
            var finance = new FinanceService(new CommerceStore(db), Config);
            await Assert.ThrowsAsync<BusinessException>(() => finance.SaveWithdrawalProofAsync(admin.Id, id, Proof, default));
            await finance.SetWithdrawalStatusAsync(admin.Id, id, new("APPROVED"), default);
            await finance.SetWithdrawalStatusAsync(admin.Id, id, new("APPROVED"), default);
            Assert.Equal("APPROVED", Assert.Single((await service.HistoryAsync(data.User, new(), default, direction: "out")).Items).Status);
            await Assert.ThrowsAsync<BusinessException>(() => finance.SetWithdrawalStatusAsync(admin.Id, id, new("PAID", "PAYOUT-MANAGE"), default));
            await Assert.ThrowsAsync<BusinessException>(() => finance.SaveWithdrawalProofAsync(data.Other, id, Proof, default));
            await Assert.ThrowsAsync<BusinessException>(() => finance.WithdrawalProofAsync(data.Other, id, default));
            await Assert.ThrowsAsync<BusinessException>(() => finance.SaveWithdrawalProofAsync(admin.Id, id, new("PGh0bWw+", "image/png"), default));
            await Assert.ThrowsAsync<BusinessException>(() => finance.SaveWithdrawalProofAsync(admin.Id, id, Proof with { ContentType = "text/html" }, default));
            await Assert.ThrowsAsync<BusinessException>(() => finance.SaveWithdrawalProofAsync(admin.Id, id, new(new string('A', 6990509), "image/png"), default));
            await finance.SaveWithdrawalProofAsync(admin.Id, id, Proof, default);
            Assert.Equal(Proof.ImageBase64, (await finance.WithdrawalProofAsync(admin.Id, id, default)).ImageBase64);
            var paidInput = new WithdrawalStatusRequest("PAID", "PAYOUT-MANAGE");
            await finance.SetWithdrawalStatusAsync(admin.Id, id, paidInput, default);
            await finance.SetWithdrawalStatusAsync(admin.Id, id, paidInput, default);
            await Assert.ThrowsAsync<BusinessException>(() => finance.SaveWithdrawalProofAsync(admin.Id, id, Proof, default));
            var paid = Assert.Single((await finance.AdminUserWithdrawalsAsync(admin.Id, new(Status: "PAID", Search: "PAYOUT-MANAGE"), default)).Items);
            Assert.True(paid.HasProof); Assert.NotNull(paid.ConfirmedAt); Assert.Equal(290, paid.NetAmount);
            Assert.Equal(400, (await service.GetAsync(data.User, default)).AvailableBalance);
            var rejected = await service.WithdrawAsync(data.User, "manage-rejection", input, default);
            await Assert.ThrowsAsync<BusinessException>(() => finance.SetWithdrawalStatusAsync(admin.Id, rejected, new("REJECTED"), default));
            await Assert.ThrowsAsync<BusinessException>(() => finance.SetWithdrawalStatusAsync(admin.Id, rejected, new("REJECTED", RejectionReason: new string('x', 1001)), default));
            await finance.SetWithdrawalStatusAsync(admin.Id, rejected, new("REJECTED", RejectionReason: "Thông tin tài khoản không đúng"), default);
            await finance.SetWithdrawalStatusAsync(admin.Id, rejected, new("REJECTED", RejectionReason: "Thông tin tài khoản không đúng"), default);
            var row = Assert.Single((await service.HistoryAsync(data.User, new(), default)).Items, x => x.Id == rejected);
            Assert.Equal("REFUNDED", row.Status); Assert.Equal("Thông tin tài khoản không đúng", row.RejectionReason);
            Assert.Equal(400, (await service.GetAsync(data.User, default)).AvailableBalance);
            var userAccount = await db.Set<User>().Where(u => u.Id == data.User).Select(u => u.AccountId).SingleAsync();
            var notices = await db.Set<Notification>().Where(n => n.RecipientAccountId == userAccount && (n.TargetId == id || n.TargetId == rejected)).ToArrayAsync();
            Assert.Equal(3, notices.Length); Assert.Single(notices, n => n.Type == "USER_WITHDRAWAL_REJECTED" && n.Body.Contains("Thông tin tài khoản không đúng"));
            Assert.Single(await db.Set<UserWalletTransaction>().Where(t => t.ReferenceId == rejected && t.Type == "WITHDRAWAL_RELEASE").ToArrayAsync());
            Assert.Empty((await service.HistoryAsync(data.Other, new(), default)).Items);
        });
    }

    [Fact]
    public async Task CompetingWithdrawalPayoutAndRejectionCannotBothCompleteOrReleaseMoneyTwice()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var data = await Seed(db); var service = Service(db);
            var admin = new Account { Email = "withdrawal-race@example.test", Role = "Admin", Status = 1 }; db.Add(admin);
            var settings = await db.Set<WithdrawalConfiguration>().SingleAsync(); settings.MinimumAmount = 100; settings.MaximumAmount = 1000; settings.FeeAmount = 10; settings.Revision = Guid.NewGuid(); await db.SaveChangesAsync();
            await service.TransferAffiliateAsync(data.User, "race-fund", new(700), default);
            var id = await service.WithdrawAsync(data.User, "race-withdraw", new(300, "VCB", "0123456789", "NGUYEN VAN A", ExpectedConfigurationRevision: settings.Revision), default);
            var finance = new FinanceService(new CommerceStore(db), Config);
            await finance.SetWithdrawalStatusAsync(admin.Id, id, new("APPROVED"), default); await finance.SaveWithdrawalProofAsync(admin.Id, id, Proof, default);
            async Task<Exception?> Change(WithdrawalStatusRequest request)
            {
                await using var competing = new ApplicationDbContext(options);
                try { await new FinanceService(new CommerceStore(competing), Config).SetWithdrawalStatusAsync(admin.Id, id, request, default); return null; }
                catch (Exception e) { return e; }
            }
            var results = await Task.WhenAll(Change(new("PAID", "RACE-PAYOUT")), Change(new("REJECTED", RejectionReason: "Chuyển khoản không thành công", BankPaymentFailedVerified: true)));
            Assert.Single(results, e => e == null);
            Assert.All(results.Where(e => e != null), e => Assert.True(e is BusinessException || DatabaseConflicts.IsConcurrency(e!)));
            db.ChangeTracker.Clear(); var final = await db.Set<AffiliateWithdrawal>().SingleAsync(w => w.Id == id);
            var release = await db.Set<UserWalletTransaction>().CountAsync(t => t.ReferenceId == id && t.Type == "WITHDRAWAL_RELEASE");
            Assert.Equal("PAID", final.Status);
            Assert.Equal(0, release);
            Assert.Equal(400, (await service.GetAsync(data.User, default)).AvailableBalance);
            Assert.Equal(0, (await service.GetAsync(data.User, default)).PendingBalance);
        });
    }
}
