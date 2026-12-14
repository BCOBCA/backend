using System.Text.Json;
using System.Text.Json.Nodes;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    private sealed record RewardDeliveryCampaign(Guid AnnualId, Guid? MonthlyId, Guid OwnerId, Guid OwnerAccountId, Guid OtherUserId, Guid[] TemplateIds);
    private static ReferralService RewardDeliveryService(ApplicationDbContext db) => new(new CommerceStore(db), new ConfigurationBuilder().Build());

    private static async Task<RewardDeliveryCampaign> RewardDeliverySetup(ApplicationDbContext db, Fixture fixture, int successful, bool monthly)
    {
        var service = RewardDeliveryService(db); var today = CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
        var annualId = await service.CreatePeriodAsync(fixture.Admin.Id, today.Year.ToString(), default, "ANNUAL_RANK");
        await service.PublishAsync(fixture.Admin.Id, annualId, default); db.ChangeTracker.Clear();
        Guid? monthlyId = null;
        if (monthly)
        {
            monthlyId = await service.CreatePeriodAsync(fixture.Admin.Id, today.ToString("yyyy-MM"), default, "MONTHLY_TOP");
            await service.PublishAsync(fixture.Admin.Id, monthlyId.Value, default); db.ChangeTracker.Clear();
        }
        var annual = await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == annualId);
        var priorYear = today.Year - 1; var yearStart = new DateTimeOffset(priorYear, 1, 1, 0, 0, 0, TimeSpan.FromHours(7)).ToUniversalTime();
        annual.Month = priorYear.ToString(); annual.StartsAt = yearStart; annual.EndsAt = yearStart.AddYears(1); annual.PublishedAt = annual.StartsAt;
        var decemberStart = new DateTimeOffset(priorYear, 12, 1, 0, 0, 0, TimeSpan.FromHours(7)).ToUniversalTime();
        if (monthlyId is { } monthId)
        {
            var month = await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == monthId);
            Assert.Equal(annualId, month.ParentAnnualId);
            month.Month = $"{priorYear}-12"; month.StartsAt = decemberStart; month.EndsAt = decemberStart.AddMonths(1); month.PublishedAt = month.StartsAt;
        }
        var accounts = new List<Account>(); var users = new List<User>(); var referrals = new List<AffiliateReferral>();
        for (var index = 0; index < successful; index++)
        {
            var account = new Account { Email = $"reward-delivery-{index}@example.test", Status = 1 };
            var user = new User { AccountId = account.Id, ReferralCode = $"REWARDDELIVERY{index:D4}", FullName = "Delivery friend " + index, ReferredByUserId = fixture.Buyer.Id };
            var qualifiedAt = decemberStart.AddDays(1).AddSeconds(index);
            accounts.Add(account); users.Add(user); referrals.Add(new AffiliateReferral { ReferrerUserId = fixture.Buyer.Id, ReferredUserId = user.Id,
                ReferralCode = fixture.Buyer.ReferralCode, Status = "QUALIFIED", CreatedAt = qualifiedAt.AddDays(-10), QualifiedAt = qualifiedAt, QualifiedPeriodId = annualId });
        }
        db.AddRange(accounts); db.AddRange(users); db.AddRange(referrals); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var templateIds = await db.Vouchers.Where(v => v.Status == ReferralRewardDefaults.TemplateStatus).Select(v => v.Id).ToArrayAsync();
        Assert.Equal(monthly ? 16 : 9, templateIds.Length);
        Assert.True((await service.MeAsync(fixture.Buyer.Id, priorYear.ToString(), default, "ANNUAL_RANK")).IsParticipating);
        return new(annualId, monthlyId, fixture.Buyer.Id, fixture.BuyerAccount.Id, users[0].Id, templateIds);
    }

    [Fact]
    public void ReferralDefaultBundlesAndMonthlyPrizesHaveExactPublishedQuantitiesAndValues()
    {
        var annual = ReferralRewardDefaults.Annual();
        Assert.Equal(new[] { 10, 50, 150, 300, 600 }, annual.Ranks.Select(r => r.MinSuccessfulReferrals).ToArray());
        Assert.Equal(new[] { 4, 4, 6, 9, 14 }, annual.Ranks.Select(r => r.Rewards!.Sum(v => v.Quantity)).ToArray());
        Assert.Equal(new decimal[] { 100000, 300000, 1000000, 3000000, 7000000 }, annual.Ranks.Select(r => r.Rewards!.Sum(v => v.Value * v.Quantity)).ToArray());
        Assert.All(annual.Ranks.SelectMany(r => r.Rewards!), reward => Assert.Equal(180, reward.ValidDays));
        Assert.All(annual.Ranks.SelectMany(r => r.Rewards!), reward => Assert.Equal(reward.Value * 2, reward.MinOrderAmount));
        Assert.Empty(annual.TopRewards); Assert.Equal(0, annual.MaximumParticipants); Assert.Equal(0, annual.Budget);
        var monthly = ReferralRewardDefaults.Monthly(); Assert.Equal(7, monthly.TopRewards.Count);
        Assert.Equal(new decimal[] { 500000,400000,300000,200000,150000,100000,50000 }, monthly.TopRewards.Select(t => t.Reward.Value));
        Assert.Equal(6100000, monthly.TopRewards.Sum(t => (t.ToPosition - t.FromPosition + 1) * t.Reward.Value * t.Reward.Quantity));
        Assert.All(monthly.TopRewards, top => { Assert.Equal(1, top.MinSuccessfulReferrals); Assert.Equal(0, top.Reward.MinOrderAmount); Assert.Equal(1, top.Reward.Quantity); Assert.Equal(30, top.Reward.ValidDays); });
    }

    [Fact]
    public async Task MonthlyTopWithOneValidReferralIssuesFiveHundredThousandVoucherWithZeroMinimumSpend()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var campaign = await RewardDeliverySetup(db, f, 1, true); var service = RewardDeliveryService(db);
            await service.CloseAsync(f.Admin.Id, campaign.MonthlyId!.Value, default);
            await ApproveFrozenAwardsForTest(service, f.Admin.Id);
            Assert.True(await service.IssueOneAsync(default)); Assert.False(await service.IssueOneAsync(default));
            var grant = await db.Set<ReferralRewardGrant>().SingleAsync(); Assert.Equal("MONTHLY_TOP", grant.Type);
            var voucher = await db.Vouchers.SingleAsync(v => v.ReferralRewardGrantId == grant.Id);
            Assert.Equal(500000, voucher.DiscountValue); Assert.Equal(0, voucher.MinOrderAmount);
            Assert.Equal(campaign.OwnerId, voucher.RewardOwnerUserId); Assert.Equal(1, await db.UserVouchers.CountAsync());
            var rewardedPeriod = await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == campaign.MonthlyId);
            var notification = await db.Notifications.SingleAsync(n => n.Type == "REFERRAL_REWARD" && n.TargetId == grant.Id);
            Assert.Equal($"Bạn đã nhận voucher thưởng Top tháng 12/{rewardedPeriod.Month[..4]}", notification.Title);
            await service.CloseAsync(f.Admin.Id, campaign.AnnualId, default);
            Assert.Single(await db.Set<ReferralRewardGrant>().ToArrayAsync());
        });
    }

    [Fact]
    public async Task ReferralDefaultDiamondAndMonthlyTopDeliverFifteenPrivateWarehouseVouchersAndFourInboxMessagesOnce()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var fixture = new Fixture(db); await fixture.Initialize(platformCapital: 10000000);
            var campaign = await RewardDeliverySetup(db, fixture, 600, true); var service = RewardDeliveryService(db); var monthId = campaign.MonthlyId!.Value;
            var monthReferrals = await service.AdminReferralsAsync(fixture.Admin.Id, monthId, new(PageSize: 20), default);
            Assert.Equal(600, monthReferrals.TotalItems);
            Assert.Equal(600, (await service.AdminReferralsAsync(fixture.Admin.Id, campaign.AnnualId, new(PageSize: 20), default)).TotalItems);
            await service.CloseAsync(fixture.Admin.Id, monthId, default); db.ChangeTracker.Clear();
            await service.CloseAsync(fixture.Admin.Id, campaign.AnnualId, default); db.ChangeTracker.Clear();
            await service.CloseAsync(fixture.Admin.Id, monthId, default); await service.CloseAsync(fixture.Admin.Id, campaign.AnnualId, default); db.ChangeTracker.Clear();
            Assert.Equal(2, await db.Set<ReferralResult>().CountAsync()); Assert.Equal(2, await db.Set<ReferralRewardGrant>().CountAsync());
            await ApproveFrozenAwardsForTest(service, fixture.Admin.Id);
            Assert.True(await service.IssueOneAsync(default)); db.ChangeTracker.Clear(); Assert.True(await service.IssueOneAsync(default)); db.ChangeTracker.Clear(); Assert.False(await service.IssueOneAsync(default));
            var grants = await db.Set<ReferralRewardGrant>().AsNoTracking().ToArrayAsync(); Assert.All(grants, grant => Assert.Equal("ISSUED", grant.Status));
            var rank = Assert.Single(grants, g => g.Type == "ANNUAL_RANK"); var top = Assert.Single(grants, g => g.Type == "MONTHLY_TOP");
            var units = await db.Vouchers.AsNoTracking().Where(v => v.ReferralRewardGrantId != null).OrderBy(v => v.RewardUnitIndex).ToArrayAsync();
            Assert.Equal(15, units.Length); Assert.All(units, unit => Assert.Equal(campaign.OwnerId, unit.RewardOwnerUserId));
            var annualUnits = units.Where(v => v.ReferralRewardGrantId == rank.Id).ToArray(); Assert.Equal(14, annualUnits.Length); Assert.Equal(7000000, annualUnits.Sum(v => v.DiscountValue));
            Assert.Equal(Enumerable.Range(0, 14).ToArray(), annualUnits.Select(v => v.RewardUnitIndex!.Value).OrderBy(i => i).ToArray());
            Assert.All(annualUnits, unit => Assert.Equal(180, (unit.ExpiresAt - unit.StartsAt).TotalDays));
            var monthlyUnit = Assert.Single(units, v => v.ReferralRewardGrantId == top.Id); Assert.Equal(500000, monthlyUnit.DiscountValue); Assert.Equal(0, monthlyUnit.MinOrderAmount); Assert.Equal(30, (monthlyUnit.ExpiresAt - monthlyUnit.StartsAt).TotalDays);
            Assert.Equal(15, await db.UserVouchers.CountAsync(v => v.UserId == campaign.OwnerId));
            var member = new MemberService(new CommerceStore(db));
            var warehouse = await member.MyVouchersAsync(campaign.OwnerId, new(PageSize: 100), default); Assert.Equal(15, warehouse.TotalItems); Assert.Equal(7500000, warehouse.Items.Sum(v => v.DiscountValue));
            var publicCatalog = await member.VouchersAsync(null, new(PageSize: 100), default); Assert.DoesNotContain(publicCatalog.Items, v => campaign.TemplateIds.Contains(v.Id));
            var otherCatalog = await member.VouchersAsync(campaign.OtherUserId, new(PageSize: 100), default); Assert.DoesNotContain(otherCatalog.Items, v => units.Select(u => u.Id).Contains(v.Id) || campaign.TemplateIds.Contains(v.Id));
            Assert.Equal(404, (await Assert.ThrowsAsync<BusinessException>(() => member.ClaimAsync(campaign.OtherUserId, annualUnits[0].Id, default))).StatusCode);
            Assert.Equal(404, (await Assert.ThrowsAsync<BusinessException>(() => member.ClaimAsync(campaign.OwnerId, campaign.TemplateIds[0], default))).StatusCode);
            Assert.Equal(2, await db.Notifications.CountAsync(n => n.RecipientAccountId == campaign.OwnerAccountId && n.Type == "REFERRAL_RESULT"));
            Assert.Equal(2, await db.Notifications.CountAsync(n => n.RecipientAccountId == campaign.OwnerAccountId && n.Type == "REFERRAL_REWARD"));
            var inbox = await member.NotificationsAsync(campaign.OwnerAccountId, new(PageSize: 100), default); Assert.Equal(4, inbox.TotalItems);
            Assert.Equal(2, inbox.Items.Count(n => n.Type == "REFERRAL_RESULT")); Assert.Equal(2, inbox.Items.Count(n => n.Type == "REFERRAL_REWARD"));
            Assert.Equal(2, inbox.Items.Count(n => n.TargetType == "ReferralPeriod")); Assert.Equal(2, inbox.Items.Count(n => n.TargetType == "ReferralRewardGrant"));
            var monthlyHistory = await service.ReceivedVouchersAsync(campaign.OwnerId, new(PageSize: 20), default, "MONTHLY_TOP");
            var annualHistory = await service.ReceivedVouchersAsync(campaign.OwnerId, new(PageSize: 20), default, "ANNUAL_RANK");
            Assert.Single(monthlyHistory.Items); Assert.Equal(14, annualHistory.TotalItems);
            Assert.All(monthlyHistory.Items, row => { Assert.Equal("MONTHLY_TOP", row.PeriodType); Assert.EndsWith("-12", row.Month); });
            Assert.All(annualHistory.Items, row => { Assert.Equal("ANNUAL_RANK", row.PeriodType); Assert.Equal(4, row.Month.Length); });
            Assert.Empty(monthlyHistory.Items.Select(row => row.Voucher.Id).Intersect(annualHistory.Items.Select(row => row.Voucher.Id)));
            var history = await service.RewardHistoryAsync(campaign.OwnerId, new(PageSize: 20), default);
            Assert.Equal(7500000, history.Items.Sum(r => r.TotalValue)); Assert.Equal(15, history.Items.SelectMany(r => r.Grants).Sum(g => g.Vouchers!.Count));
            Assert.Equal(0, await db.Set<AffiliateWalletTransaction>().CountAsync());
        });
    }

    [Fact]
    public async Task ReceivedReferralVouchersPaginateTwentyIndividualUnitsWithoutLeakingOtherOwners()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var fixture = new Fixture(db); await fixture.Initialize(platformCapital: 11000000);
            var campaign = await RewardDeliverySetup(db, fixture, 1, true); var service = RewardDeliveryService(db);
            var period = await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == campaign.MonthlyId);
            var config = JsonNode.Parse(period.ConfigurationJson)!.AsObject();
            var top = config["topRewards"]!.AsArray()[0]!;
            top["reward"]!["quantity"] = 21;
            top["rewards"] = new JsonArray(top["reward"]!.DeepClone());
            config["budget"] = 11000000;
            period.ConfigurationJson = config.ToJsonString();
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            await service.CloseAsync(fixture.Admin.Id, campaign.MonthlyId!.Value, default);
            await ApproveFrozenAwardsForTest(service, fixture.Admin.Id);
            Assert.True(await service.IssueOneAsync(default));
            var first = await service.ReceivedVouchersAsync(campaign.OwnerId, new(Page: 1, PageSize: 20), default);
            var second = await service.ReceivedVouchersAsync(campaign.OwnerId, new(Page: 2, PageSize: 20), default);
            Assert.Equal(21, first.TotalItems); Assert.Equal(20, first.Items.Count); Assert.Single(second.Items);
            Assert.Equal(21, first.Items.Concat(second.Items).Select(row => row.Voucher.Id).Distinct().Count());
            Assert.All(first.Items, row => { Assert.Equal(period.Month, row.Month); Assert.Equal("AVAILABLE", row.Voucher.Status); Assert.Equal(1, row.Position); });
            Assert.Empty((await service.ReceivedVouchersAsync(campaign.OtherUserId, new(PageSize: 20), default)).Items);
            Assert.Empty((await service.ReceivedVouchersAsync(campaign.OwnerId, new(PageSize: 20), default, "ANNUAL_RANK")).Items);
        });
    }

    [Fact]
    public async Task ReferralBundleMidTemplateFailureRollsBackWarehouseAndNotificationThenFreshScopeRetryIssuesExactlyFour()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            Guid grantId; Guid ownerId; Guid accountId; string originalSnapshots;
            await using (var setup = new ApplicationDbContext(options))
            {
                var fixture = new Fixture(setup); await fixture.Initialize(platformCapital: 1000000); var campaign = await RewardDeliverySetup(setup, fixture, 10, false);
                var service = RewardDeliveryService(setup); await service.CloseAsync(fixture.Admin.Id, campaign.AnnualId, default); setup.ChangeTracker.Clear();
                await ApproveFrozenAwardsForTest(service, fixture.Admin.Id); setup.ChangeTracker.Clear();
                var grant = await setup.Set<ReferralRewardGrant>().SingleAsync(); grantId = grant.Id; ownerId = campaign.OwnerId; accountId = campaign.OwnerAccountId; originalSnapshots = grant.VoucherSnapshotJson;
                var rewards = JsonSerializer.Deserialize<ReferralRewardDto[]>(grant.RewardJson, new JsonSerializerOptions(JsonSerializerDefaults.Web))!; Assert.Equal(2, rewards.Length);
                var snapshots = JsonNode.Parse(grant.VoucherSnapshotJson)!.AsObject(); Assert.True(snapshots.Remove(rewards[1].VoucherId.ToString())); grant.VoucherSnapshotJson = snapshots.ToJsonString(); await setup.SaveChangesAsync();
            }
            // The failed issuer's tracker is discarded: it contains the first template's uncommitted units.
            await using (var failed = new ApplicationDbContext(options))
            {
                var error = await Assert.ThrowsAsync<ReferralIssuanceException>(() => RewardDeliveryService(failed).IssueOneAsync(default)); Assert.Equal(grantId, error.GrantId);
            }
            await using (var inspect = new ApplicationDbContext(options))
            {
                Assert.False(await inspect.Vouchers.AnyAsync(v => v.ReferralRewardGrantId == grantId)); Assert.False(await inspect.UserVouchers.AnyAsync(v => v.UserId == ownerId));
                Assert.False(await inspect.Notifications.AnyAsync(n => n.RecipientAccountId == accountId && n.Type == "REFERRAL_REWARD"));
                var pending = await inspect.Set<ReferralRewardGrant>().SingleAsync(g => g.Id == grantId); Assert.Equal("PENDING", pending.Status); Assert.Equal(0, pending.Attempts);
            }
            await using (var retry = new ApplicationDbContext(options))
            {
                var grant = await retry.Set<ReferralRewardGrant>().SingleAsync(g => g.Id == grantId); grant.VoucherSnapshotJson = originalSnapshots; await retry.SaveChangesAsync(); retry.ChangeTracker.Clear();
                var service = RewardDeliveryService(retry); await service.MarkGrantFailedAsync(grantId, default); retry.ChangeTracker.Clear();
                Assert.True(await service.IssueOneAsync(default)); retry.ChangeTracker.Clear(); Assert.False(await service.IssueOneAsync(default));
                var units = await retry.Vouchers.AsNoTracking().Where(v => v.ReferralRewardGrantId == grantId).ToArrayAsync(); Assert.Equal(4, units.Length); Assert.Equal(100000, units.Sum(v => v.DiscountValue));
                Assert.Equal(new[] { 0, 1, 2, 3 }, units.Select(v => v.RewardUnitIndex!.Value).OrderBy(i => i).ToArray()); Assert.All(units, unit => Assert.Equal(ownerId, unit.RewardOwnerUserId));
                Assert.Equal(4, await retry.UserVouchers.CountAsync(v => v.UserId == ownerId)); Assert.Equal(1, await retry.Notifications.CountAsync(n => n.RecipientAccountId == accountId && n.Type == "REFERRAL_REWARD"));
                grant = await retry.Set<ReferralRewardGrant>().SingleAsync(g => g.Id == grantId); Assert.Equal("ISSUED", grant.Status); Assert.Equal(2, grant.Attempts); Assert.NotNull(grant.IssuedAt);
                var warehouse = await new MemberService(new CommerceStore(retry)).MyVouchersAsync(ownerId, new(), default); Assert.Equal(4, warehouse.TotalItems);
                var inbox = await new MemberService(new CommerceStore(retry)).NotificationsAsync(accountId, new(), default); Assert.Equal(2, inbox.TotalItems);
            }
        });
    }
}
