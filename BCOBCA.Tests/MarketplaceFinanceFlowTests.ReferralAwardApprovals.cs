using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    private static async Task ApproveFrozenAwardsForTest(ReferralService service, Guid actor)
    {
        foreach (var period in await service.AwardPeriodsAsync(actor, null, null, default))
        {
            var preview = await service.AwardPreviewAsync(actor, period.Id, default);
            if (preview.AwaitingApprovalCount > 0)
                await service.ApproveAwardsAsync(actor, new(period.Id, preview.Revision, preview.GrantCount, preview.TotalValue), default);
        }
    }

    private static async Task<(ReferralService Service, Guid MonthlyId, Guid AnnualId)> InlineAwardPeriods(ApplicationDbContext db, Fixture f)
    {
        var service = new ReferralService(f.Repo, ProductProgramConfig());
        var presets = await service.CreatePolicyPresetsAsync(f.Admin.Id, default);
        var annual = presets.Single(p => p.PeriodType == ReferralProgramRules.AnnualRank);
        var monthly = presets.Single(p => p.PeriodType == ReferralProgramRules.MonthlyTop);
        await service.ApplyPolicyToCurrentPeriodAsync(f.Admin.Id, annual.Id, annual.Revision, default);
        await service.ApplyPolicyToCurrentPeriodAsync(f.Admin.Id, monthly.Id, monthly.Revision, default); db.ChangeTracker.Clear();
        var year = await db.Set<ReferralPeriod>().SingleAsync(p => p.PeriodType == ReferralProgramRules.AnnualRank);
        var month = await db.Set<ReferralPeriod>().SingleAsync(p => p.PeriodType == ReferralProgramRules.MonthlyTop);
        var at = DateTimeOffset.UtcNow.AddDays(-1);
        year.PublishedAt = year.StartsAt; month.PublishedAt = month.StartsAt;
        year.EndsAt = DateTimeOffset.UtcNow.AddMinutes(-1); month.EndsAt = year.EndsAt;
        var owner = await AddProductAffiliate(db, "MANUAL-AWARDS-OWNER");
        for (var i = 0; i < annual.Configuration.Ranks.Min(r => r.MinSuccessfulReferrals); i++)
        {
            var account = new Account { Email = $"manual-award-{i}@example.test", Status = 1 };
            var buyer = new User { AccountId = account.Id, ReferralCode = "MANUALBUYER" + i };
            db.AddRange(account, buyer, new AffiliateReferral { ReferrerUserId = owner.User.Id, ReferredUserId = buyer.Id, ReferralCode = owner.User.ReferralCode, Status = "QUALIFIED", QualifiedAt = at, QualifiedOrderAmount = 100000, QualifiedPeriodId = year.Id });
        }
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        await service.CloseAsync(null, month.Id, default); db.ChangeTracker.Clear();
        await service.CloseAsync(null, year.Id, default); db.ChangeTracker.Clear();
        return (service, month.Id, year.Id);
    }

    [Fact]
    public async Task ReferralAwardApprovalCreatesNoVouchersUntilExplicitApprovalThenIssuesInlineUnitsOnce()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, monthId, yearId) = await InlineAwardPeriods(db, f);
            Assert.Empty(await db.Vouchers.Where(v => v.ReferralRewardGrantId != null).ToArrayAsync()); Assert.Empty(await db.UserVouchers.ToArrayAsync());
            Assert.All(await db.Set<ReferralRewardGrant>().ToArrayAsync(), g => Assert.Equal("AWAITING_APPROVAL", g.Status));
            Assert.False(await service.IssueOneAsync(default));
            await Assert.ThrowsAsync<BusinessException>(() => service.AwardPreviewAsync(f.BuyerAccount.Id, monthId, default));
            foreach (var id in new[] { monthId, yearId })
            {
                var preview = await service.AwardPreviewAsync(f.Admin.Id, id, default);
                Assert.Equal(1, preview.GrantCount); Assert.Equal(1, preview.RecipientCount); Assert.Equal(1, preview.AwaitingApprovalCount);
                var request = new ReferralAwardApprovalRequest(id, preview.Revision, preview.GrantCount, preview.TotalValue);
                await Assert.ThrowsAsync<BusinessException>(() => service.ApproveAwardsAsync(f.Admin.Id, request with { ExpectedTotalValue = preview.TotalValue + 1 }, default)); db.ChangeTracker.Clear();
                await Assert.ThrowsAsync<BusinessException>(() => service.ApproveAwardsAsync(f.Admin.Id, request with { ExpectedRevision = preview.Revision + 1 }, default)); db.ChangeTracker.Clear();
                var approved = await service.ApproveAwardsAsync(f.Admin.Id, request, default); db.ChangeTracker.Clear();
                Assert.Equal(1, approved.ApprovedGrantCount); Assert.Equal(0, approved.AwaitingApprovalCount);
                await service.ApproveAwardsAsync(f.Admin.Id, request, default); db.ChangeTracker.Clear();
            }
            Assert.Empty(await db.Vouchers.Where(v => v.ReferralRewardGrantId != null).ToArrayAsync());
            Assert.True(await service.IssueOneAsync(default)); db.ChangeTracker.Clear();
            Assert.True(await service.IssueOneAsync(default)); db.ChangeTracker.Clear();
            Assert.False(await service.IssueOneAsync(default));
            var grants = await db.Set<ReferralRewardGrant>().ToArrayAsync();
            var expectedUnits = (await service.AwardPreviewAsync(f.Admin.Id, monthId, default)).Grants.Sum(g => g.Quantity) + (await service.AwardPreviewAsync(f.Admin.Id, yearId, default)).Grants.Sum(g => g.Quantity);
            Assert.Equal(expectedUnits, await db.Vouchers.CountAsync(v => v.ReferralRewardGrantId != null)); Assert.Equal(expectedUnits, await db.UserVouchers.CountAsync());
            Assert.All(await db.Vouchers.Where(v => v.ReferralRewardGrantId != null).ToArrayAsync(), v => { Assert.Equal("ACTIVE", v.Status); Assert.NotNull(v.RewardOwnerUserId); Assert.Null(v.RewardTemplateId); });
            Assert.All(grants, g => { Assert.Equal("ISSUED", g.Status); Assert.Equal(f.Admin.Id, g.ApprovedByAccountId); Assert.NotNull(g.ApprovedAt); });
            Assert.Equal(2, await db.Set<AuditLog>().CountAsync(a => a.Action == "APPROVE_REFERRAL_AWARDS"));
        });
    }

    [Fact]
    public async Task ReferralAwardApprovalBlocksUnapprovedLegacyPendingAndFailedRetries()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, monthId, _) = await InlineAwardPeriods(db, f);
            var grant = await db.Set<ReferralRewardGrant>().SingleAsync(g => g.PeriodId == monthId);
            grant.Status = "PENDING"; await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            Assert.False(await service.IssueOneAsync(default));
            grant = await db.Set<ReferralRewardGrant>().SingleAsync(g => g.PeriodId == monthId); grant.Status = "FAILED"; await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(() => service.RetryGrantAsync(f.Admin.Id, grant.Id, default)); db.ChangeTracker.Clear();
            var preview = await service.AwardPreviewAsync(f.Admin.Id, monthId, default);
            await service.ApproveAwardsAsync(f.Admin.Id, new(monthId, preview.Revision, preview.GrantCount, preview.TotalValue), default); db.ChangeTracker.Clear();
            grant = await db.Set<ReferralRewardGrant>().SingleAsync(g => g.PeriodId == monthId);
            var approvedAt = grant.ApprovedAt; grant.Status = "FAILED"; await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            await service.RetryGrantAsync(f.Admin.Id, grant.Id, default); db.ChangeTracker.Clear();
            Assert.Equal(approvedAt, (await db.Set<ReferralRewardGrant>().SingleAsync(g => g.Id == grant.Id)).ApprovedAt);
            Assert.True(await service.IssueOneAsync(default));
        });
    }
    [Fact]
    public async Task ReferralAwardApprovalRejectsHeldOnlyPeriodWithoutApprovingOrIssuing()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, monthId, _) = await InlineAwardPeriods(db, f);
            foreach (var grant in await db.Set<ReferralRewardGrant>().ToArrayAsync()) grant.Status = "REVIEW_REQUIRED";
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var preview = await service.AwardPreviewAsync(f.Admin.Id, monthId, default);
            Assert.Equal(1, preview.GrantCount); Assert.Equal(0, preview.AwaitingApprovalCount); Assert.Equal(0, preview.ApprovedGrantCount);
            Assert.All(preview.Grants, grant => Assert.Equal("REVIEW_REQUIRED", grant.Status));
            var error = await Assert.ThrowsAsync<BusinessException>(() => service.ApproveAwardsAsync(f.Admin.Id, new(monthId, preview.Revision, preview.GrantCount, preview.TotalValue), default));
            Assert.Equal(409, error.StatusCode); db.ChangeTracker.Clear();
            Assert.False(await service.IssueOneAsync(default));
            Assert.All(await db.Set<ReferralRewardGrant>().ToArrayAsync(), grant => { Assert.Null(grant.ApprovedAt); Assert.Null(grant.ApprovedByAccountId); Assert.Equal("REVIEW_REQUIRED", grant.Status); });
            Assert.Empty(await db.Vouchers.Where(v => v.ReferralRewardGrantId != null).ToArrayAsync());
            Assert.False(await db.Set<AuditLog>().AnyAsync(a => a.Action == "APPROVE_REFERRAL_AWARDS"));
        });
    }

    [Fact]
    public async Task ReferralAwardApprovalConcurrentConfirmationAuditsOnce()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            Guid actor; ReferralAwardApprovalRequest request;
            await using (var db = new ApplicationDbContext(options))
            {
                var f = new Fixture(db); await f.Initialize(platformCapital: 100000000); actor = f.Admin.Id;
                var (service, monthId, _) = await InlineAwardPeriods(db, f);
                var preview = await service.AwardPreviewAsync(actor, monthId, default);
                request = new(monthId, preview.Revision, preview.GrantCount, preview.TotalValue);
            }
            static bool Conflict(Exception error) => error is Npgsql.PostgresException { SqlState: "40001" } || error is DbUpdateConcurrencyException || error.InnerException is { } inner && Conflict(inner);
            async Task Approve()
            {
                await using var db = new ApplicationDbContext(options);
                try { await new ReferralService(new CommerceStore(db), ProductProgramConfig()).ApproveAwardsAsync(actor, request, default); }
                catch (Exception error) when (Conflict(error)) { }
            }
            await Task.WhenAll(Approve(), Approve());
            await using var check = new ApplicationDbContext(options);
            Assert.Equal(1, await check.Set<AuditLog>().CountAsync(a => a.Action == "APPROVE_REFERRAL_AWARDS"));
            Assert.Equal(1, await check.Set<ReferralRewardGrant>().CountAsync(g => g.ApprovedAt != null));
            Assert.Empty(await check.Vouchers.Where(v => v.ReferralRewardGrantId != null).ToArrayAsync());
        });
    }

    [Fact]
    public async Task ReferralAwardApprovalMigrationNeverApprovesExistingQueuesAndProtectsAuditEvidence()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, monthId, _) = await InlineAwardPeriods(db, f);
            var grant = await db.Set<ReferralRewardGrant>().SingleAsync(g => g.PeriodId == monthId);
            grant.Status = "PENDING"; await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var migrator = db.Database.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>();
            await migrator.MigrateAsync("20261205100000_InlineReferralRewardDefinitions");
            await migrator.MigrateAsync(); db.ChangeTracker.Clear();
            grant = await db.Set<ReferralRewardGrant>().SingleAsync(g => g.PeriodId == monthId);
            Assert.Equal("AWAITING_APPROVAL", grant.Status); Assert.Null(grant.ApprovedAt); Assert.Null(grant.ApprovedByAccountId);
            Assert.False(await service.IssueOneAsync(default));
            var preview = await service.AwardPreviewAsync(f.Admin.Id, monthId, default);
            await service.ApproveAwardsAsync(f.Admin.Id, new(monthId, preview.Revision, preview.GrantCount, preview.TotalValue), default); db.ChangeTracker.Clear();
            var error = await Assert.ThrowsAnyAsync<Exception>(() => migrator.MigrateAsync("20261205100000_InlineReferralRewardDefinitions"));
            Assert.Contains("Cannot downgrade", error.ToString());
            Assert.False(db.Database.HasPendingModelChanges());
        });
    }

}
