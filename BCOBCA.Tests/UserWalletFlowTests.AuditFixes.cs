using System.Text.Json;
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
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AuditWithdrawalOtherOperatorCannotReleaseOrStartAnOwnedBankPayout(bool readBank)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var data = await AuditWithdrawalAsync(db);
            var otherAdmin = new Account { Email = "other-payout-admin@example.test", Role = "Admin", Status = 1 };
            db.Add(otherAdmin); await db.SaveChangesAsync();
            var finance = new FinanceService(new CommerceStore(db), Config);
            if (readBank)
            {
                await Assert.ThrowsAsync<BusinessException>(() => finance.BankDetailsAsync(otherAdmin.Id, data.Withdrawal, default));
                await Assert.ThrowsAsync<BusinessException>(() => finance.SaveWithdrawalProofAsync(otherAdmin.Id, data.Withdrawal, Proof, default));
                await Assert.ThrowsAsync<BusinessException>(() => finance.SetWithdrawalStatusAsync(otherAdmin.Id, data.Withdrawal, new("APPROVED"), default));
                Assert.False(Assert.Single((await finance.AdminUserWithdrawalsAsync(otherAdmin.Id, new(), default)).Items).CanProcessPayout);
                Assert.True(Assert.Single((await finance.AdminUserWithdrawalsAsync(data.Admin, new(), default)).Items).CanProcessPayout);
            }
            else
                await Assert.ThrowsAsync<BusinessException>(() => finance.SetWithdrawalStatusAsync(otherAdmin.Id, data.Withdrawal, AuditWithdrawalStatus("REJECTED", failedVerified: true), default));
            db.ChangeTracker.Clear();
            Assert.Equal("APPROVED", (await db.Set<AffiliateWithdrawal>().SingleAsync()).Status);
            Assert.Equal(400, (await Service(db).GetAsync(data.User, default)).AvailableBalance);
        });
    }

    private static WithdrawalStatusRequest AuditWithdrawalStatus(string status, DateTimeOffset? executedAt = null, bool failedVerified = false)
        => JsonSerializer.Deserialize<WithdrawalStatusRequest>(JsonSerializer.Serialize(new {
            Status = status, TransactionReference = status == "PAID" ? "AUDIT-BANK-PAID" : "",
            RejectionReason = "Đã đối chiếu kết quả ngân hàng", ExecutedAt = executedAt,
            BankPaymentFailedVerified = failedVerified
        }))!;

    private static async Task<(Guid Admin, Guid Withdrawal, Guid User, Guid Source)> AuditWithdrawalAsync(ApplicationDbContext db, bool approved = true)
    {
        var data = await Seed(db);
        var admin = new Account { Email = "audit-withdrawal@example.test", Role = "Admin", Status = 1 };
        db.Add(admin);
        var settings = await db.Set<WithdrawalConfiguration>().SingleAsync();
        settings.MinimumAmount = 100; settings.MaximumAmount = 1000; settings.FeeAmount = 10; settings.Revision = Guid.NewGuid();
        await db.SaveChangesAsync();
        var userWallet = Service(db);
        await userWallet.TransferAffiliateAsync(data.User, "audit-fund", new(700), default);
        var id = await userWallet.WithdrawAsync(data.User, "audit-withdraw", new(300, "VCB", "0123456789", "NGUYEN VAN A", ExpectedConfigurationRevision: settings.Revision), default);
        if (approved) await new FinanceService(new CommerceStore(db), Config).SetWithdrawalStatusAsync(admin.Id, id, new("APPROVED"), default);
        return (admin.Id, id, data.User, data.Source);
    }

    [Fact]
    public async Task AuditWithdrawalSuccessProofCannotReleaseHeldMoneyEvenWhenFailureIsClaimed()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var data = await AuditWithdrawalAsync(db);
            var finance = new FinanceService(new CommerceStore(db), Config);
            await finance.SaveWithdrawalProofAsync(data.Admin, data.Withdrawal, Proof, default);
            await Assert.ThrowsAsync<BusinessException>(() => finance.SetWithdrawalStatusAsync(data.Admin, data.Withdrawal,
                AuditWithdrawalStatus("REJECTED", failedVerified: true), default));
            db.ChangeTracker.Clear();
            Assert.Equal("APPROVED", (await db.Set<AffiliateWithdrawal>().SingleAsync()).Status);
            Assert.Equal(400, (await Service(db).GetAsync(data.User, default)).AvailableBalance);
            Assert.False(await db.Set<UserWalletTransaction>().AnyAsync(t => t.Type == "WITHDRAWAL_RELEASE"));
        });
    }

    [Fact]
    public async Task AuditWithdrawalUnknownBankResultCannotReleaseApprovedMoney()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var data = await AuditWithdrawalAsync(db);
            var finance = new FinanceService(new CommerceStore(db), Config);
            await Assert.ThrowsAsync<BusinessException>(() => finance.SetWithdrawalStatusAsync(data.Admin, data.Withdrawal,
                AuditWithdrawalStatus("REJECTED"), default));
            db.ChangeTracker.Clear();
            Assert.Equal(400, (await Service(db).GetAsync(data.User, default)).AvailableBalance);
            Assert.Equal(300, (await Service(db).GetAsync(data.User, default)).PendingBalance);
        });
    }

    [Fact]
    public async Task AuditWithdrawalVerifiedFailureWithoutSuccessProofReleasesExactlyOnce()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var data = await AuditWithdrawalAsync(db);
            var finance = new FinanceService(new CommerceStore(db), Config);
            var input = AuditWithdrawalStatus("REJECTED", failedVerified: true);
            await finance.SetWithdrawalStatusAsync(data.Admin, data.Withdrawal, input, default);
            await finance.SetWithdrawalStatusAsync(data.Admin, data.Withdrawal, input, default);
            Assert.Equal(700, (await Service(db).GetAsync(data.User, default)).AvailableBalance);
            Assert.Single(await db.Set<UserWalletTransaction>().Where(t => t.Type == "WITHDRAWAL_RELEASE").ToArrayAsync());
        });
    }

    [Fact]
    public async Task AuditWithdrawalDebtBlocksApprovalInsteadOfBlockingAnAlreadyExecutedPayment()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var data = await AuditWithdrawalAsync(db, approved: false);
            (await db.Set<AffiliateWallet>().SingleAsync(w => w.Id == data.Source)).DebtBalance = 500;
            await db.SaveChangesAsync();
            var finance = new FinanceService(new CommerceStore(db), Config);
            await Assert.ThrowsAsync<BusinessException>(() => finance.SetWithdrawalStatusAsync(data.Admin, data.Withdrawal, new("APPROVED"), default));
        });
    }

    [Fact]
    public async Task AuditWithdrawalBankSuccessIsRecordedWhenDebtArisesAfterApproval()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var data = await AuditWithdrawalAsync(db);
            var finance = new FinanceService(new CommerceStore(db), Config);
            await finance.SaveWithdrawalProofAsync(data.Admin, data.Withdrawal, Proof, default);
            (await db.Set<AffiliateWallet>().SingleAsync(w => w.Id == data.Source)).DebtBalance = 500;
            await db.SaveChangesAsync();
            var input = AuditWithdrawalStatus("PAID", DateTimeOffset.UtcNow);
            await finance.SetWithdrawalStatusAsync(data.Admin, data.Withdrawal, input, default);
            await finance.SetWithdrawalStatusAsync(data.Admin, data.Withdrawal, input, default);
            db.ChangeTracker.Clear();
            Assert.Equal("PAID", (await db.Set<AffiliateWithdrawal>().SingleAsync()).Status);
            Assert.Equal(500, (await db.Set<AffiliateWallet>().SingleAsync(w => w.Id == data.Source)).DebtBalance);
            Assert.Equal(400, (await Service(db).GetAsync(data.User, default)).AvailableBalance);
            Assert.Equal(0, (await Service(db).GetAsync(data.User, default)).PendingBalance);
            Assert.False(await db.Set<UserWalletTransaction>().AnyAsync(t => t.Type == "WITHDRAWAL_RELEASE"));
        });
    }

    [Fact]
    public async Task AuditWithdrawalAutomaticallyUsesFirstSuccessfulProofTime()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var data = await AuditWithdrawalAsync(db);
            var finance = new FinanceService(new CommerceStore(db), Config);
            var before = DateTimeOffset.UtcNow.AddSeconds(-1);
            await finance.SaveWithdrawalProofAsync(data.Admin, data.Withdrawal, Proof, default);
            db.ChangeTracker.Clear();
            var confirmedAt = (await db.Set<AffiliateWithdrawal>().SingleAsync()).BankConfirmedAt;
            Assert.NotNull(confirmedAt); Assert.True(confirmedAt >= before && confirmedAt <= DateTimeOffset.UtcNow);
            // Unknown client timestamp fields cannot override the server confirmation clock.
            await finance.SetWithdrawalStatusAsync(data.Admin, data.Withdrawal, AuditWithdrawalStatus("PAID", DateTimeOffset.UtcNow.AddYears(10)), default);
            db.ChangeTracker.Clear();
            var saved = await db.Set<AffiliateWithdrawal>().SingleAsync();
            Assert.Equal(confirmedAt, saved.ProcessedAt); Assert.Equal(confirmedAt, saved.BankConfirmedAt);
        });
    }

    [Fact]
    public async Task AuditWithdrawalProofReplacementAndStatusRetryKeepFirstConfirmation()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var data = await AuditWithdrawalAsync(db);
            var finance = new FinanceService(new CommerceStore(db), Config);
            await finance.SaveWithdrawalProofAsync(data.Admin, data.Withdrawal, Proof, default);
            db.ChangeTracker.Clear();
            var first = (await db.Set<AffiliateWithdrawal>().SingleAsync()).BankConfirmedAt;
            await finance.SaveWithdrawalProofAsync(data.Admin, data.Withdrawal, Proof, default);
            db.ChangeTracker.Clear();
            var replaced = await db.Set<AffiliateWithdrawal>().SingleAsync();
            Assert.Equal(first, replaced.BankConfirmedAt); Assert.True(replaced.ProofUploadedAt >= first);
            var proof = await finance.WithdrawalProofAsync(data.Admin, data.Withdrawal, default);
            Assert.Equal(first, proof.BankConfirmedAt);
            await finance.SetWithdrawalStatusAsync(data.Admin, data.Withdrawal, AuditWithdrawalStatus("PAID"), default);
            db.ChangeTracker.Clear();
            await finance.SetWithdrawalStatusAsync(data.Admin, data.Withdrawal, AuditWithdrawalStatus("PAID", DateTimeOffset.UtcNow.AddYears(-10)), default);
            Assert.Equal(first, (await db.Set<AffiliateWithdrawal>().SingleAsync()).BankConfirmedAt);
            Assert.Equal(400, (await Service(db).GetAsync(data.User, default)).AvailableBalance);
            Assert.Single(await db.Set<AuditLog>().Where(a => a.EntityId == data.Withdrawal && a.Action == "WITHDRAWAL_PAID").ToArrayAsync());
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AuditWithdrawalCrossMonthAutomaticProofTimePreservesClosedHistoryAndLinksPosting(bool closed)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var data = await AuditWithdrawalAsync(db);
            var month = CarrierMonthlyRules.CurrentMonth(DateTimeOffset.UtcNow);
            var proofAt = new DateTimeOffset(month.Year, month.Month, 1, 0, 0, 0, TimeSpan.FromHours(7)).AddMinutes(-10).ToUniversalTime();
            var withdrawal = await db.Set<AffiliateWithdrawal>().SingleAsync();
            withdrawal.RequestedAt = proofAt.AddHours(-2); withdrawal.ConfirmedAt = proofAt.AddHours(-1);
            // Historical server-saved proof, before the additive confirmation-clock field existed.
            withdrawal.ProofImage = Convert.FromBase64String(Proof.ImageBase64); withdrawal.ProofContentType = Proof.ContentType;
            withdrawal.ProofUploadedAt = proofAt; withdrawal.ProofUploadedByAccountId = data.Admin;
            if (closed) db.Add(new ClosedFinancePeriod { Month = month.AddMonths(-1), ClosedByAccountId = data.Admin, Reference = "AUDIT-BANK-PERIOD", Reason = "Old period closed before status confirmation" });
            await db.SaveChangesAsync();
            var repo = new CommerceStore(db); var finance = new FinanceService(repo, Config);
            var reports = new AdminFinanceService(repo, new MarketplaceLedgerService(repo, Config, finance));
            var oldPeriod = new FinancePeriod(month.AddMonths(-1), month.AddDays(-1));
            var oldBefore = await reports.OverviewAsync(data.Admin, oldPeriod, default);
            await finance.SaveWithdrawalProofAsync(data.Admin, data.Withdrawal, Proof, default);
            var input = AuditWithdrawalStatus("PAID");
            await finance.SetWithdrawalStatusAsync(data.Admin, data.Withdrawal, input, default);
            db.ChangeTracker.Clear();
            var saved = await db.Set<AffiliateWithdrawal>().SingleAsync();
            Assert.Equal(proofAt, saved.BankConfirmedAt);
            await finance.SetWithdrawalStatusAsync(data.Admin, data.Withdrawal, input, default);
            var oldAfter = await reports.OverviewAsync(data.Admin, oldPeriod, default);
            var current = await reports.OverviewAsync(data.Admin, new FinancePeriod(month, CommerceRules.VietnamDate(DateTimeOffset.UtcNow)), default);
            Assert.Equal(closed ? oldBefore.Period["cashOutgoing"] : 290, oldAfter.Period["cashOutgoing"]);
            Assert.Equal(closed ? 290 : 0, current.Period["cashOutgoing"]);
            if (closed)
            {
                Assert.True(saved.ProcessedAt > proofAt);
                var audit = Assert.Single(await db.Set<AuditLog>().Where(a => a.Action == "LATE_WITHDRAWAL_POSTED" && a.EntityId == saved.Id).ToArrayAsync());
                Assert.Contains("BankConfirmedAt", audit.Details);
            }
            else Assert.Equal(proofAt, saved.ProcessedAt);
        });
    }
}
