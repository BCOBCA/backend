using System.Text.Json;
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
    [Fact]
    public async Task PoliciesBootstrapWithoutChangingExistingPeriodsAndRejectStaleDrafts()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, yearId, template) = await NewReferralYearAsync(db, f);
            var monthId = await NewReferralTopMonthAsync(service, f, template);
            var original = await db.Set<ReferralPeriod>().AsNoTracking().SingleAsync(p => p.Id == yearId);
            for (var i = 0; i < 12 && await service.EnsurePolicyRuntimeAsync(default); i++) db.ChangeTracker.Clear();
            var policies = await service.PoliciesAsync(f.Admin.Id, default);
            Assert.NotNull(policies.ActiveAnnual); Assert.NotNull(policies.ActiveMonthly);
            Assert.Equal(2, await db.Set<ReferralPolicy>().CountAsync());
            var unchanged = await db.Set<ReferralPeriod>().AsNoTracking().SingleAsync(p => p.Id == yearId);
            Assert.Equal(original.ConfigurationJson, unchanged.ConfigurationJson); Assert.Null(unchanged.PolicyId);
            var next = ReferralProgramRules.Range(ReferralProgramRules.Year(DateTimeOffset.UtcNow), ReferralProgramRules.AnnualRank).End;
            var draft = await service.SavePolicyAsync(f.Admin.Id, null, new(ReferralProgramRules.AnnualRank, "Next annual", next, policies.ActiveAnnual!.Configuration, "Updated annual rewards", policies.ActiveAnnual.Id), default);
            await Assert.ThrowsAsync<BusinessException>(() => service.SavePolicyAsync(f.Admin.Id, draft.Id, new(draft.PeriodType, draft.Name, draft.EffectiveFrom, draft.Configuration, draft.Announcement, ExpectedRevision: 99), default));
            db.ChangeTracker.Clear();
            var scheduled = await service.ChangePolicyStatusAsync(f.Admin.Id, draft.Id, draft.Revision, true, default);
            Assert.Equal("SCHEDULED", scheduled.Status);
            await Assert.ThrowsAsync<BusinessException>(() => service.SavePolicyAsync(f.Admin.Id, draft.Id, new(draft.PeriodType, draft.Name, draft.EffectiveFrom, draft.Configuration, draft.Announcement, ExpectedRevision: scheduled.Revision), default));
            db.ChangeTracker.Clear();
            await service.ChangePolicyStatusAsync(f.Admin.Id, draft.Id, scheduled.Revision, false, default);
            Assert.Equal("CANCELLED", (await service.PoliciesAsync(f.Admin.Id, default)).History.Single(p => p.Id == draft.Id).Status);
        });
    }

    [Fact]
    public async Task PoliciesCatchUpBothPeriodTypesAndKeepClosedSnapshotsAndNotificationsStable()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, yearId, template) = await NewReferralYearAsync(db, f);
            await NewReferralTopMonthAsync(service, f, template);
            var annual = await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == yearId);
            var monthly = await db.Set<ReferralPeriod>().SingleAsync(p => p.PeriodType == ReferralProgramRules.MonthlyTop);
            var now = DateTimeOffset.UtcNow;
            var yearStart = ReferralProgramRules.Range(ReferralProgramRules.Year(now), ReferralProgramRules.AnnualRank).Start;
            var monthStart = ReferralProgramRules.Range(ReferralProgramRules.Month(now), ReferralProgramRules.MonthlyTop).Start;
            db.AddRange(new ReferralPolicy { Name = "Annual continuous", PeriodType = ReferralProgramRules.AnnualRank, Version = 1, EffectiveFrom = yearStart.AddYears(-1), Status = "SCHEDULED", PublishedAt = yearStart.AddYears(-1), ConfigurationJson = annual.ConfigurationJson, VoucherSnapshotsJson = annual.VoucherSnapshotsJson },
                new ReferralPolicy { Name = "Monthly continuous", PeriodType = ReferralProgramRules.MonthlyTop, Version = 1, EffectiveFrom = monthStart.AddMonths(-1), Status = "SCHEDULED", PublishedAt = monthStart.AddMonths(-1), ConfigurationJson = monthly.ConfigurationJson, VoucherSnapshotsJson = monthly.VoucherSnapshotsJson });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            for (var i = 0; i < 30 && await service.EnsurePolicyRuntimeAsync(default); i++) db.ChangeTracker.Clear();
            var pastMonth = await db.Set<ReferralPeriod>().SingleAsync(p => p.Month == ReferralProgramRules.Month(monthStart.AddMonths(-1)) && p.PeriodType == ReferralProgramRules.MonthlyTop);
            Assert.Equal("PUBLISHED", pastMonth.Status); Assert.Equal(1, pastMonth.PolicyVersion); Assert.NotNull(pastMonth.ParentAnnualId);
            await service.CloseAsync(null, pastMonth.Id, default); db.ChangeTracker.Clear();
            var snapshot = await db.Set<ReferralPeriod>().AsNoTracking().SingleAsync(p => p.Id == pastMonth.Id);
            Assert.Equal("CLOSED", snapshot.Status);
            var count = await db.Set<Notification>().CountAsync(n => n.TargetType == "ReferralPolicy");
            for (var i = 0; i < 4; i++) { Assert.False(await service.EnsurePolicyRuntimeAsync(default)); db.ChangeTracker.Clear(); }
            Assert.Equal(count, await db.Set<Notification>().CountAsync(n => n.TargetType == "ReferralPolicy"));
            Assert.Equal(snapshot.ConfigurationJson, (await db.Set<ReferralPeriod>().AsNoTracking().SingleAsync(p => p.Id == pastMonth.Id)).ConfigurationJson);
        });
    }

    [Fact]
    public async Task PolicyMonthlyBundleUsesFrozenTemplatesAndIssuesEveryUnitOnce()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, yearId, template) = await NewReferralYearAsync(db, f);
            var second = new Voucher { Code = "BUNDLE-SECOND", Description = "Second", DiscountType = "FIXED", DiscountValue = 2000, MinOrderAmount = 12345, Status = "ACTIVE", StartsAt = DateTimeOffset.UtcNow.AddDays(-1), ExpiresAt = DateTimeOffset.UtcNow.AddYears(1) };
            db.Add(second); await db.SaveChangesAsync();
            var key = ReferralProgramRules.Month(DateTimeOffset.UtcNow);
            var current = ReferralProgramRules.Range(key, ReferralProgramRules.MonthlyTop);
            var first = new ReferralRewardDto(template.Id, null, 0, 2, 30, 1);
            var top = new ReferralTopRewardDto(Guid.NewGuid(), "Bundle", 1, 50, 1, first, [first, new(second.Id, null, 0, 1, 60, 1)]);
            var draft = await service.SavePolicyAsync(f.Admin.Id, null, new(ReferralProgramRules.MonthlyTop, "Monthly bundles", current.Start, new(0, 0, 0, [], [top]), "Monthly voucher bundle"), default);
            var published = await service.ChangePolicyStatusAsync(f.Admin.Id, draft.Id, draft.Revision, true, default);
            Assert.Equal(200000, published.Configuration.Budget);
            var policy = await db.Set<ReferralPolicy>().SingleAsync(p => p.Id == draft.Id);
            policy.EffectiveFrom = current.Start.AddMonths(-1); policy.PublishedAt = policy.EffectiveFrom;
            var owner = await AddProductAffiliate(db, "POLICY-BUNDLE-OWNER");
            db.Add(new AffiliateReferral { ReferrerUserId = owner.User.Id, ReferredUserId = f.Buyer.Id, ReferralCode = owner.User.ReferralCode, Status = "QUALIFIED", QualifiedPeriodId = yearId, QualifiedAt = current.Start.AddDays(-2) });
            second.DiscountValue = 9000;
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            for (var i = 0; i < 16 && await service.EnsurePolicyRuntimeAsync(default); i++) db.ChangeTracker.Clear();
            var period = await db.Set<ReferralPeriod>().SingleAsync(p => p.PeriodType == ReferralProgramRules.MonthlyTop && p.Month == ReferralProgramRules.Month(current.Start.AddDays(-2)));
            await service.CloseAsync(null, period.Id, default); db.ChangeTracker.Clear();
            await ApproveFrozenAwardsForTest(service, f.Admin.Id); Assert.True(await service.IssueOneAsync(default)); db.ChangeTracker.Clear();
            Assert.False(await service.IssueOneAsync(default));
            var units = await db.Vouchers.Where(v => v.ReferralRewardGrantId != null).ToArrayAsync();
            Assert.Equal(3, units.Length); Assert.Equal(4000, units.Sum(v => v.DiscountValue));
            Assert.Equal(12345, units.Single(v => v.RewardTemplateId == second.Id).MinOrderAmount);
            Assert.Equal(1, await db.Set<ReferralResult>().CountAsync(r => r.PeriodId == period.Id));
            Assert.Equal(1, await db.Set<ReferralRewardGrant>().CountAsync(g => g.PeriodId == period.Id));
        });
    }

    [Fact]
    public async Task PolicyMigrationPreservesLegacySnapshotsAndRefusesDestructiveDowngrade()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, yearId, _) = await NewReferralYearAsync(db, f);
            var migrator = db.Database.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>();
            var old = await db.Set<ReferralPeriod>().AsNoTracking().SingleAsync(p => p.Id == yearId);
            await migrator.MigrateAsync("20261204074021_SplitMonthlyTopAndAnnualReferralRanks");
            await migrator.MigrateAsync(); db.ChangeTracker.Clear();
            var restored = await db.Set<ReferralPeriod>().AsNoTracking().SingleAsync(p => p.Id == yearId);
            Assert.Equal(old.ConfigurationJson, restored.ConfigurationJson); Assert.Equal(old.VoucherSnapshotsJson, restored.VoucherSnapshotsJson); Assert.Equal(old.PublishedAt, restored.PublishedAt);
            await service.EnsurePolicyRuntimeAsync(default); db.ChangeTracker.Clear();
            var error = await Assert.ThrowsAnyAsync<Exception>(() => migrator.MigrateAsync("20261204074021_SplitMonthlyTopAndAnnualReferralRanks"));
            Assert.Contains("Cannot downgrade", error.ToString());
            Assert.False(db.Database.HasPendingModelChanges());
        });
    }

    [Fact]
    public async Task PolicyAnnualMinimumDoesNotBlockClosingOnPermanentlySubminimumOrder()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, yearId, _) = await NewReferralYearAsync(db, f);
            var owner = await AddProductAffiliate(db, "MINIMUM-CLOSE-OWNER");
            db.Add(new AffiliateReferral { ReferrerUserId = owner.User.Id, ReferredUserId = f.Buyer.Id, ReferralCode = owner.User.ReferralCode, Status = "PENDING" });
            await db.SaveChangesAsync(); await f.Add("SUBMINIMUM-CLOSE", 8, earnings: false);
            var annual = await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == yearId);
            var cfg = JsonSerializer.Deserialize<ReferralConfigurationDto>(annual.ConfigurationJson, new JsonSerializerOptions(JsonSerializerDefaults.Web))! with { MinOrderAmount = 200000 };
            var policy = new ReferralPolicy { PeriodType = ReferralProgramRules.AnnualRank, Name = "Minimum", Version = 1, EffectiveFrom = annual.StartsAt, ConfigurationJson = JsonSerializer.Serialize(cfg, new JsonSerializerOptions(JsonSerializerDefaults.Web)) };
            db.Add(policy); annual.PolicyId = policy.Id; annual.ConfigurationJson = policy.ConfigurationJson; annual.EndsAt = DateTimeOffset.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            Assert.False(await service.QualifyOneAsync(default));
            await service.CloseAsync(null, yearId, default); db.ChangeTracker.Clear();
            Assert.Equal("CLOSED", (await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == yearId)).Status);
            Assert.Equal("PENDING", (await db.AffiliateReferrals.SingleAsync()).Status);
        });
    }

    [Fact]
    public async Task PolicyMonthlyUsesPublicationBoundaryAndImmutableQualifiedAmount()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, yearId, template) = await NewReferralYearAsync(db, f);
            var monthId = await NewReferralTopMonthAsync(service, f, template);
            var month = await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == monthId);
            var cfg = JsonSerializer.Deserialize<ReferralConfigurationDto>(month.ConfigurationJson, new JsonSerializerOptions(JsonSerializerDefaults.Web))! with { MinOrderAmount = 100000 };
            var policy = new ReferralPolicy { PeriodType = ReferralProgramRules.MonthlyTop, Name = "Minimum", Version = 1, EffectiveFrom = month.StartsAt };
            db.Add(policy); month.PolicyId = policy.Id; month.PolicyVersion = 1; month.ConfigurationJson = JsonSerializer.Serialize(cfg, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var owner = await AddProductAffiliate(db, "MONTH-MINIMUM-OWNER");
            for (var i = 0; i < 4; i++)
            {
                var account = new Account { Email = $"monthly-min-{i}@example.test", Status = 1 }; var buyer = new User { AccountId = account.Id, ReferralCode = $"MONTHMIN{i}" };
                db.AddRange(account, buyer, new AffiliateReferral { ReferrerUserId = owner.User.Id, ReferredUserId = buyer.Id, ReferralCode = owner.User.ReferralCode, Status = "QUALIFIED", QualifiedPeriodId = yearId,
                    QualifiedAt = month.PublishedAt!.Value.AddSeconds(i == 0 ? -1 : 1), QualifiedOrderAmount = i == 0 ? 200000 : i == 1 ? null : i == 2 ? 50000 : 100000 });
            }
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var entries = await service.LeaderboardAsync(null, month.Month, new(), default, ReferralProgramRules.MonthlyTop);
            Assert.Single(entries.Items); Assert.Equal(1, entries.Items[0].SuccessfulReferrals);
            var annual = await service.LeaderboardAsync(null, ReferralProgramRules.Year(DateTimeOffset.UtcNow), new(), default, ReferralProgramRules.AnnualRank);
            Assert.Equal(4, annual.Items.Single().SuccessfulReferrals);
        });
    }

    [Fact]
    public async Task PolicyMonthlyCatchupSkipsMissingParentYearAndCreatesLaterYear()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, yearId, template) = await NewReferralYearAsync(db, f);
            var monthId = await NewReferralTopMonthAsync(service, f, template);
            var month = await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == monthId);
            var year = await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == yearId);
            db.AddRange(new ReferralPolicy { PeriodType = ReferralProgramRules.AnnualRank, Name = "Annual", Version = 1, Status = "ACTIVE", EffectiveFrom = year.StartsAt, PublishedAt = year.StartsAt, ConfigurationJson = year.ConfigurationJson, VoucherSnapshotsJson = year.VoucherSnapshotsJson },
                new ReferralPolicy { PeriodType = ReferralProgramRules.MonthlyTop, Name = "Monthly", Version = 1, Status = "ACTIVE", EffectiveFrom = year.StartsAt.AddMonths(-1), PublishedAt = year.StartsAt.AddMonths(-1), ConfigurationJson = month.ConfigurationJson, VoucherSnapshotsJson = month.VoucherSnapshotsJson });
            db.Remove(month); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            for (var i = 0; i < 20 && await service.EnsurePolicyRuntimeAsync(default); i++) db.ChangeTracker.Clear();
            Assert.False(await db.Set<ReferralPeriod>().AnyAsync(p => p.PeriodType == ReferralProgramRules.MonthlyTop && p.StartsAt < year.StartsAt));
            Assert.True(await db.Set<ReferralPeriod>().AnyAsync(p => p.PeriodType == ReferralProgramRules.MonthlyTop && p.StartsAt == year.StartsAt && p.ParentAnnualId == yearId));
        });
    }

    [Fact]
    public async Task PolicyQualificationCapturesMerchandiseAmountOnce()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, _, _) = await NewReferralYearAsync(db, f);
            var owner = await AddProductAffiliate(db, "QUALIFIED-AMOUNT-OWNER");
            db.Add(new AffiliateReferral { ReferrerUserId = owner.User.Id, ReferredUserId = f.Buyer.Id, ReferralCode = owner.User.ReferralCode, Status = "PENDING" });
            await db.SaveChangesAsync(); var order = await f.Add("QUALIFIED-AMOUNT", 8, earnings: false);
            Assert.True(await service.QualifyOneAsync(default)); db.ChangeTracker.Clear();
            Assert.Equal(100000, (await db.AffiliateReferrals.SingleAsync()).QualifiedOrderAmount);
            (await db.OrderItems.SingleAsync(i => i.OrderId == order.Order.Id)).TotalPrice = 20000;
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            Assert.False(await service.QualifyOneAsync(default));
            Assert.Equal(100000, (await db.AffiliateReferrals.SingleAsync()).QualifiedOrderAmount);
        });
    }

    [Fact]
    public async Task PolicyFailedClosureCanBeSkippedWithoutBlockingLaterPeriod()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, yearId, _) = await NewReferralYearAsync(db, f);
            var annual = await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == yearId);
            annual.EndsAt = DateTimeOffset.UtcNow.AddMinutes(-1);
            var broken = new ReferralPeriod { Month = "2001-01", PeriodType = ReferralProgramRules.MonthlyTop, Status = "PUBLISHED", StartsAt = DateTimeOffset.UtcNow.AddYears(-20), EndsAt = DateTimeOffset.UtcNow.AddYears(-19), PublishedAt = DateTimeOffset.UtcNow.AddYears(-20) };
            db.Add(broken); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var attempted = new HashSet<Guid>();
            await Assert.ThrowsAsync<BusinessException>(() => service.CloseOneAsync(default, attempted)); db.ChangeTracker.Clear();
            Assert.Contains(broken.Id, attempted);
            Assert.True(await service.CloseOneAsync(default, attempted)); db.ChangeTracker.Clear();
            Assert.Equal("CLOSED", (await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == yearId)).Status);
            Assert.False(await service.CloseOneAsync(default, attempted));
        });
    }

    [Fact]
    public async Task ReferralUserEvidenceMigrationPreservesOldUsersWithoutInventingEvidence()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var original = await db.Users.AsNoTracking().SingleAsync(u => u.Id == f.Buyer.Id);
            var migrator = db.Database.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>();
            await migrator.MigrateAsync("20261205030902_CaptureReferralQualificationAmount");
            await migrator.MigrateAsync(); db.ChangeTracker.Clear();
            var restored = await db.Users.SingleAsync(u => u.Id == original.Id);
            Assert.Equal(original.ReferralCode, restored.ReferralCode); Assert.Equal(original.AccountId, restored.AccountId); Assert.Equal(original.CreatedAt, restored.CreatedAt);
            Assert.Null(restored.RegistrationDeviceId); Assert.Null(restored.RegistrationIpAddress); Assert.Null(restored.RegistrationPlatform); Assert.Null(restored.RegistrationOs);
            restored.RegistrationDeviceId = "registration-evidence-device";
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var error = await Assert.ThrowsAnyAsync<Exception>(() => migrator.MigrateAsync("20261205030902_CaptureReferralQualificationAmount"));
            Assert.Contains("Cannot downgrade", error.ToString());
            Assert.Equal("registration-evidence-device", (await db.Users.SingleAsync(u => u.Id == original.Id)).RegistrationDeviceId);
            Assert.False(db.Database.HasPendingModelChanges());
        });
    }

    [Fact]
    public async Task PolicyConcurrentWorkersCreateOneVersionAndOnePeriod()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using (var db = new ApplicationDbContext(options))
            {
                var f = new Fixture(db); await f.Initialize(platformCapital: 100000000); await NewReferralYearAsync(db, f);
            }
            async Task Run()
            {
                for (var i = 0; i < 8; i++)
                {
                    await using var db = new ApplicationDbContext(options);
                    try { await new ReferralService(new CommerceStore(db), ProductProgramConfig()).EnsurePolicyRuntimeAsync(default); }
                    catch (Exception e) when (IsSerializationConflict(e)) { }
                }
            }
            static bool IsSerializationConflict(Exception error) => error is Npgsql.PostgresException { SqlState: "40001" or "23505" } || error.InnerException is { } inner && IsSerializationConflict(inner);
            await Task.WhenAll(Run(), Run());
            await using var check = new ApplicationDbContext(options);
            Assert.Single(await check.Set<ReferralPolicy>().ToArrayAsync());
            Assert.Single(await check.Set<ReferralPeriod>().Where(p => p.PeriodType == ReferralProgramRules.AnnualRank).ToArrayAsync());
            var notifications = await check.Set<Notification>().Where(n => n.TargetType == "ReferralPolicy").ToArrayAsync();
            Assert.Equal(notifications.Length, notifications.Select(n => (n.RecipientAccountId, n.Type, n.TargetId)).Distinct().Count());
        });
    }
}
