using System.Text.Json;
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
    private sealed record ReferralYearReviewFixture(User Owner, AffiliateReferral DecemberReferral, AffiliateReferral NovemberReferral, AffiliateReferral LegacyReferral,
        Dictionary<string, ReferralPeriod> Periods, Dictionary<string, ReferralRewardGrant> Grants, Dictionary<string, Voucher> Vouchers,
        Voucher ManualVoucher, Dictionary<Guid, string> Snapshots);

    private static async Task<ReferralYearReviewFixture> ReferralYearReviewData(ApplicationDbContext db, Fixture fixture)
    {
        var year = CommerceRules.VietnamDate(DateTimeOffset.UtcNow).Year - 1;
        DateTimeOffset At(int month, int day = 1) => new DateTimeOffset(year, month, day, 0, 0, 0, TimeSpan.FromHours(7)).ToUniversalTime();
        var owner = (await AddProductAffiliate(db, "YEAR-REVIEW-OWNER")).User;
        var friendAccount = new Account { Email = "year-review-friend@example.test", Status = 1 };
        var friend = new User { AccountId = friendAccount.Id, ReferralCode = "YEAR-REVIEW-FRIEND", FullName = "November friend" };
        var legacyAccount = new Account { Email = "year-review-legacy@example.test", Status = 1 };
        var legacyFriend = new User { AccountId = legacyAccount.Id, ReferralCode = "YEAR-REVIEW-LEGACY", FullName = "Legacy friend" };
        var annual = new ReferralPeriod { Month = year.ToString(), PeriodType = "ANNUAL_RANK", StartsAt = At(1), EndsAt = At(1).AddYears(1), Status = "CLOSED", ClosedAt = At(1).AddYears(1) };
        var legacy = new ReferralPeriod { Month = $"{year}-12", PeriodType = "LEGACY_MONTHLY", StartsAt = At(12), EndsAt = At(12).AddMonths(1), Status = "CLOSED", ClosedAt = At(12).AddMonths(1) };
        var december = new ReferralPeriod { Month = $"{year}-12", PeriodType = "MONTHLY_TOP", ParentAnnualId = annual.Id, StartsAt = At(12), EndsAt = At(12).AddMonths(1), Status = "CLOSED", ClosedAt = At(12).AddMonths(1) };
        var november = new ReferralPeriod { Month = $"{year}-11", PeriodType = "MONTHLY_TOP", ParentAnnualId = annual.Id, StartsAt = At(11), EndsAt = At(12), Status = "CLOSED", ClosedAt = At(12) };
        var periods = new Dictionary<string, ReferralPeriod> { ["annual"] = annual, ["legacy"] = legacy, ["december"] = december, ["november"] = november };
        var decemberReferral = new AffiliateReferral { ReferrerUserId = owner.Id, ReferredUserId = fixture.Buyer.Id, ReferralCode = owner.ReferralCode, Status = "QUALIFIED", CreatedAt = At(12, 5), QualifiedAt = At(12, 15), QualifiedPeriodId = annual.Id };
        var novemberReferral = new AffiliateReferral { ReferrerUserId = owner.Id, ReferredUserId = friend.Id, ReferralCode = owner.ReferralCode, Status = "QUALIFIED", CreatedAt = At(11, 5), QualifiedAt = At(11, 15), QualifiedPeriodId = annual.Id };
        var legacyReferral = new AffiliateReferral { ReferrerUserId = owner.Id, ReferredUserId = legacyFriend.Id, ReferralCode = owner.ReferralCode, Status = "QUALIFIED", CreatedAt = At(12, 6), QualifiedAt = At(12, 16), QualifiedPeriodId = legacy.Id };
        var template = new Voucher { Code = "YEAR-REVIEW-TEMPLATE", DiscountType = "FIXED", DiscountValue = 2000, Status = "ACTIVE", StartsAt = At(1), ExpiresAt = DateTimeOffset.UtcNow.AddDays(30), PerUserLimit = 1 };
        db.AddRange(friendAccount, friend, legacyAccount, legacyFriend, annual, legacy, december, november, decemberReferral, novemberReferral, legacyReferral, template);
        var grants = new Dictionary<string, ReferralRewardGrant>(); var vouchers = new Dictionary<string, Voucher>(); var snapshots = new Dictionary<Guid, string>();
        foreach (var (key, period) in periods)
        {
            var rankReward = new ReferralRewardDto(template.Id, "Rank snapshot", 2000, period.PeriodType == "ANNUAL_RANK" ? 2 : 1, 30, 1);
            var topReward = new ReferralRewardDto(template.Id, "Top snapshot", 500, 1, 30, 1);
            var entry = new ReferralEntryDto(owner.Id, "Snapshot owner", "", 1, 2, 2, "Bạc", "medal", "#D32630", topReward, rankReward);
            var result = new ReferralResult { PeriodId = period.Id, UserId = owner.Id, Position = 1, SuccessfulReferrals = 2, AchievedAt = period.StartsAt.AddDays(2), SnapshotJson = JsonSerializer.Serialize(entry, new JsonSerializerOptions(JsonSerializerDefaults.Web)), CreatedAt = period.EndsAt };
            snapshots[result.Id] = result.SnapshotJson;
            var reward = period.PeriodType == "MONTHLY_TOP" ? topReward : rankReward;
            var grant = new ReferralRewardGrant { PeriodId = period.Id, UserId = owner.Id, ResultId = result.Id, VoucherTemplateId = template.Id,
                Type = period.PeriodType == "LEGACY_MONTHLY" ? "RANK" : period.PeriodType, Status = "ISSUED", Attempts = 1, CreatedAt = period.EndsAt, IssuedAt = period.EndsAt, ExpiresAt = DateTimeOffset.UtcNow.AddDays(30),
                RewardJson = JsonSerializer.Serialize(reward, new JsonSerializerOptions(JsonSerializerDefaults.Web)) };
            var voucher = new Voucher { Code = "YEAR-REVIEW-" + key.ToUpperInvariant(), ReferralRewardGrantId = grant.Id, RewardOwnerUserId = owner.Id,
                RewardUnitIndex = 0, RewardTemplateId = template.Id, DiscountType = "FIXED", DiscountValue = reward.Value, Status = "ACTIVE", PerUserLimit = 1, UsageLimit = 1,
                CreatedAt = period.EndsAt, StartsAt = period.EndsAt, ExpiresAt = grant.ExpiresAt.Value };
            db.AddRange(result, grant, voucher, new UserVoucher { UserId = owner.Id, VoucherId = voucher.Id, Status = "AVAILABLE", ClaimedAt = period.EndsAt }); grants[key] = grant; vouchers[key] = voucher;
        }
        var manual = new Voucher { Code = "YEAR-MANUAL-DISABLED", ReferralRewardGrantId = grants["annual"].Id, RewardOwnerUserId = owner.Id, RewardUnitIndex = 1, RewardTemplateId = template.Id,
            DiscountType = "FIXED", DiscountValue = 2000, Status = "DISABLED", StartsAt = annual.EndsAt, ExpiresAt = DateTimeOffset.UtcNow.AddDays(30), PerUserLimit = 1, CreatedAt = annual.EndsAt,
            DisabledAt = annual.EndsAt, DisabledByAccountId = fixture.Admin.Id, DisabledReason = "Independent manual decision" };
        db.Add(manual); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        foreach (var result in await db.Set<ReferralResult>().AsNoTracking().ToArrayAsync()) snapshots[result.Id] = result.SnapshotJson;
        return new(owner, decemberReferral, novemberReferral, legacyReferral, periods, grants, vouchers, manual, snapshots);
    }

    [Fact]
    public async Task ReferralYearReviewRespectsQualificationLineageThenRestoresOnlyUnblockedPeriods()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var fixture = new Fixture(db); await fixture.Initialize();
            var data = await ReferralYearReviewData(db, fixture); var service = new ReferralService(fixture.Repo, fixture.Config);
            var originalQualifiedAt = data.DecemberReferral.QualifiedAt; var originalIssuedAt = data.Grants["annual"].IssuedAt;
            await service.ReviewAsync(fixture.Admin.Id, data.LegacyReferral.Id, new("INVALID", "Legacy qualification under its original policy"), default); db.ChangeTracker.Clear();
            Assert.Equal("REVIEW_REQUIRED", (await db.Set<ReferralRewardGrant>().SingleAsync(g => g.Id == data.Grants["legacy"].Id)).Status);
            foreach (var key in new[] { "december", "annual", "november" }) Assert.Equal("ISSUED", (await db.Set<ReferralRewardGrant>().SingleAsync(g => g.Id == data.Grants[key].Id)).Status);
            await service.ReviewAsync(fixture.Admin.Id, data.LegacyReferral.Id, new("QUALIFIED", "Legacy evidence restored only to its original period"), default); db.ChangeTracker.Clear();
            await service.ReviewAsync(fixture.Admin.Id, data.DecemberReferral.Id, new("INVALID", "December evidence under review"), default); db.ChangeTracker.Clear();
            foreach (var key in new[] { "december", "annual" }) Assert.Equal("REVIEW_REQUIRED", (await db.Set<ReferralRewardGrant>().SingleAsync(g => g.Id == data.Grants[key].Id)).Status);
            Assert.Equal("ISSUED", (await db.Set<ReferralRewardGrant>().SingleAsync(g => g.Id == data.Grants["legacy"].Id)).Status);
            Assert.Equal("ISSUED", (await db.Set<ReferralRewardGrant>().SingleAsync(g => g.Id == data.Grants["november"].Id)).Status);
            await service.ReviewAsync(fixture.Admin.Id, data.NovemberReferral.Id, new("HELD", "Independent November review"), default); db.ChangeTracker.Clear();
            await service.ReviewAsync(fixture.Admin.Id, data.LegacyReferral.Id, new("INVALID", "Independent legacy review remains open"), default); db.ChangeTracker.Clear();
            await service.ReviewAsync(fixture.Admin.Id, data.DecemberReferral.Id, new("QUALIFIED", "December evidence restored"), default); db.ChangeTracker.Clear();
            Assert.Equal("ISSUED", (await db.Set<ReferralRewardGrant>().SingleAsync(g => g.Id == data.Grants["december"].Id)).Status); Assert.Equal("ACTIVE", (await db.Vouchers.SingleAsync(v => v.Id == data.Vouchers["december"].Id)).Status);
            Assert.Equal("REVIEW_REQUIRED", (await db.Set<ReferralRewardGrant>().SingleAsync(g => g.Id == data.Grants["legacy"].Id)).Status);
            Assert.Equal("REVIEW_REQUIRED", (await db.Set<ReferralRewardGrant>().SingleAsync(g => g.Id == data.Grants["annual"].Id)).Status);
            await service.ReviewAsync(fixture.Admin.Id, data.NovemberReferral.Id, new("QUALIFIED", "November evidence restored"), default); db.ChangeTracker.Clear();
            Assert.Equal("ISSUED", (await db.Set<ReferralRewardGrant>().SingleAsync(g => g.Id == data.Grants["annual"].Id)).Status);
            Assert.Equal("ACTIVE", (await db.Vouchers.SingleAsync(v => v.Id == data.Vouchers["annual"].Id)).Status);
            Assert.Equal("REVIEW_REQUIRED", (await db.Set<ReferralRewardGrant>().SingleAsync(g => g.Id == data.Grants["legacy"].Id)).Status);
            var manual = await db.Vouchers.SingleAsync(v => v.Id == data.ManualVoucher.Id); Assert.Equal("DISABLED", manual.Status); Assert.Equal("Independent manual decision", manual.DisabledReason);
            Assert.Equal(originalQualifiedAt, (await db.AffiliateReferrals.SingleAsync(r => r.Id == data.DecemberReferral.Id)).QualifiedAt);
            Assert.Equal(originalIssuedAt, (await db.Set<ReferralRewardGrant>().SingleAsync(g => g.Id == data.Grants["annual"].Id)).IssuedAt);
            foreach (var result in await db.Set<ReferralResult>().ToArrayAsync()) Assert.Equal(data.Snapshots[result.Id], result.SnapshotJson);
            Assert.Empty(await db.Set<AffiliateWalletTransaction>().ToArrayAsync());
        });
    }

    [Fact]
    public async Task ReferralYearReviewRestoresOriginalFailureAndLeavesIndependentManualHoldsUntouched()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var fixture = new Fixture(db); await fixture.Initialize();
            var data = await ReferralYearReviewData(db, fixture); var service = new ReferralService(fixture.Repo, fixture.Config);
            var failed = await db.Set<ReferralRewardGrant>().SingleAsync(g => g.Id == data.Grants["annual"].Id); failed.Status = "FAILED"; failed.Error = "Original issuance failure"; failed.IssuedAt = null;
            var manualGrant = await db.Set<ReferralRewardGrant>().SingleAsync(g => g.Id == data.Grants["december"].Id); manualGrant.Status = "REVIEW_REQUIRED"; manualGrant.Error = "Independent grant review";
            var disabledVoucher = await db.Vouchers.SingleAsync(v => v.Id == data.Vouchers["december"].Id); disabledVoucher.Status = "DISABLED"; disabledVoucher.DisabledReason = "Independent voucher decision";
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            await service.ReviewAsync(fixture.Admin.Id, data.DecemberReferral.Id, new("INVALID", "Referral evidence needs review"), default); db.ChangeTracker.Clear();
            await service.ReviewAsync(fixture.Admin.Id, data.DecemberReferral.Id, new("QUALIFIED", "Referral evidence restored"), default); db.ChangeTracker.Clear();
            failed = await db.Set<ReferralRewardGrant>().SingleAsync(g => g.Id == data.Grants["annual"].Id); Assert.Equal("FAILED", failed.Status); Assert.Equal("Original issuance failure", failed.Error); Assert.Null(failed.IssuedAt);
            manualGrant = await db.Set<ReferralRewardGrant>().SingleAsync(g => g.Id == data.Grants["december"].Id); Assert.Equal("REVIEW_REQUIRED", manualGrant.Status); Assert.Equal("Independent grant review", manualGrant.Error);
            disabledVoucher = await db.Vouchers.SingleAsync(v => v.Id == data.Vouchers["december"].Id); Assert.Equal("DISABLED", disabledVoucher.Status); Assert.Equal("Independent voucher decision", disabledVoucher.DisabledReason);
        });
    }

    [Fact]
    public async Task ReferralYearHistoryAndFinanceRetainAnnualMonthlyAndLegacySnapshotKinds()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var fixture = new Fixture(db); await fixture.Initialize();
            var data = await ReferralYearReviewData(db, fixture); var service = new ReferralService(fixture.Repo, fixture.Config);
            var history = await service.RewardHistoryAsync(data.Owner.Id, new(PageSize: 20), default); Assert.Equal(4, history.TotalItems);
            var annual = Assert.Single(history.Items, row => row.PeriodType == "ANNUAL_RANK"); Assert.Equal(data.Periods["annual"].Month, annual.Month); Assert.Null(annual.TopReward); Assert.Equal(4000, annual.TotalValue);
            Assert.All(history.Items.Where(row => row.PeriodType == "MONTHLY_TOP"), row => { Assert.Null(row.RankReward); Assert.Equal(500, row.TotalValue); Assert.Equal("MONTHLY_TOP", Assert.Single(row.Grants).PeriodType); });
            var legacy = Assert.Single(history.Items, row => row.PeriodType == "LEGACY_MONTHLY"); Assert.NotNull(legacy.RankReward); Assert.NotNull(legacy.TopReward); Assert.Equal(2500, legacy.TotalValue);
            var rewards = await service.RewardsAsync(data.Owner.Id, null, new(PageSize: 20), default); Assert.Contains(rewards.Items, grant => grant.Type == "ANNUAL_RANK" && grant.PeriodType == "ANNUAL_RANK");
            var day = CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            var finance = await fixture.Reports.ReferralRewardsAsync(fixture.Admin.Id, new(day.AddDays(-365), day, PageSize: 50), default);
            foreach (var kind in new[] { "ANNUAL_RANK", "MONTHLY_TOP", "LEGACY_MONTHLY" }) Assert.Contains(finance.Rows.Items, row => row.Type == "ISSUED" && row.PeriodType == kind);
            Assert.Equal(0, finance.Totals.NetExpense);
        });
    }
}
