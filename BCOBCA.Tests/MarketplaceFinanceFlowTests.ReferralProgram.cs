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
    private static async Task<(ReferralService Service, Guid PeriodId, User Owner, Voucher Template)> ReferralProgram(ApplicationDbContext db, Fixture f, bool rewards = true)
    {
        var owner = await AddProductAffiliate(db, "REFERRAL-OWNER");
        var template = new Voucher { Code = "REFERRAL-TEMPLATE", Description = "Quà giới thiệu", DiscountType = "FIXED", DiscountValue = 1000, PerUserLimit = 1, MinOrderAmount = 10000, Status = "ACTIVE", StartsAt = DateTimeOffset.UtcNow.AddDays(-1), ExpiresAt = DateTimeOffset.UtcNow.AddYears(1) };
        db.Add(template); await db.SaveChangesAsync();
        var service = new ReferralService(f.Repo, f.Config);
        var id = await service.CreatePeriodAsync(f.Admin.Id, ReferralProgramRules.Month(DateTimeOffset.UtcNow), default);
        var reward = rewards ? new ReferralRewardDto(template.Id, null, 0, 2, 30, 1) : null;
        var ranks = Enumerable.Range(1, 5).Select((rank, i) => new ReferralRankDto(rank, new[] { "Đồng", "Bạc", "Vàng", "Bạch kim", "Kim cương" }[i], i, "medal", "#D32630", rank == 2 ? reward : null)).ToArray();
        await service.ConfigureAsync(f.Admin.Id, id, new(1, 1, 1000000, 100, ranks, rewards ? [new(Guid.NewGuid(), "Top 1", 1, 1, 1, reward!)] : []), default);
        return (service, id, owner.User, template);
    }

    [Fact]
    public async Task ReferralQualificationWaitsForProtectionAndKeepsPendingAfterCancelledFirstOrder()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, periodId, owner, _) = await ReferralProgram(db, f);
            await service.PublishAsync(f.Admin.Id, periodId, default);
            var p = await db.Set<ReferralPeriod>().SingleAsync(); p.PublishedAt = p.StartsAt;
            db.Add(new AffiliateReferral { ReferrerUserId = owner.Id, ReferredUserId = f.Buyer.Id, ReferralCode = owner.ReferralCode, Status = "PENDING", CreatedAt = p.StartsAt.AddDays(-1) });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            await service.ParticipateAsync(owner.Id, null, default);
            var cancelled = await f.Add("REF-CANCELLED", days: 10);
            var cancelledOrder = await db.Orders.SingleAsync(o => o.Id == cancelled.Order.Id); cancelledOrder.Status = "CANCELLED"; await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var waiting = await f.Add("REF-WAITING", days: 6);
            Assert.False(await service.QualifyOneAsync(default));
            var good = await f.Add("REF-GOOD", days: 8);
            Assert.True(await service.QualifyOneAsync(default));
            Assert.False(await service.QualifyOneAsync(default));
            var relation = await db.AffiliateReferrals.SingleAsync(); Assert.Equal(good.Order.Id, relation.QualifiedOrderId); Assert.Equal(periodId, relation.QualifiedPeriodId);
            Assert.Equal(ReferralProgramRules.Month(relation.QualifiedAt!.Value), (await db.Set<ReferralPeriod>().SingleAsync()).Month);
            var me = await service.MeAsync(owner.Id, null, default); Assert.Equal(1, me.SuccessfulReferrals); Assert.Equal(1, me.Position); Assert.Equal(2, me.Rank); Assert.Equal(4000, me.TotalRewardValue);
            var zero = await service.MeAsync(f.Buyer.Id, null, default); Assert.Null(zero.Position);
            Assert.Single((await service.LeaderboardAsync(owner.Id, null, new(), default)).Items);
            await Assert.ThrowsAsync<BusinessException>(() => service.ConfigureAsync(f.Admin.Id, periodId, new(3, 0, 0, 1, [], []), default));
        });
    }

    [Fact]
    public async Task MonthCloseSnapshotsBothRewardsAndIssuanceIsPrivateAndIdempotent()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, periodId, owner, template) = await ReferralProgram(db, f);
            await service.PublishAsync(f.Admin.Id, periodId, default);
            var current = ReferralProgramRules.Range(ReferralProgramRules.Month(DateTimeOffset.UtcNow));
            var previousMonth = ReferralProgramRules.Month(current.Start.AddDays(-1)); var range = ReferralProgramRules.Range(previousMonth);
            var p = await db.Set<ReferralPeriod>().SingleAsync(); p.Month = previousMonth; p.StartsAt = range.Start; p.EndsAt = range.End; p.PublishedAt = range.Start;
            db.Add(new AffiliateReferral { ReferrerUserId = owner.Id, ReferredUserId = f.Buyer.Id, ReferralCode = owner.ReferralCode, Status = "QUALIFIED", CreatedAt = range.Start.AddDays(-3), QualifiedAt = range.Start.AddDays(1), QualifiedPeriodId = periodId });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            // Mutating a template after publication must not mutate promised voucher terms.
            (await db.Vouchers.SingleAsync(v => v.Id == template.Id)).DiscountValue = 9999; await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            await service.CloseAsync(f.Admin.Id, periodId, default); await service.CloseAsync(f.Admin.Id, periodId, default);
            Assert.Equal(2, await db.Set<ReferralRewardGrant>().CountAsync()); Assert.Single(await db.Set<ReferralResult>().ToArrayAsync());
            await ApproveFrozenAwardsForTest(service, f.Admin.Id); Assert.True(await service.IssueOneAsync(default)); await ApproveFrozenAwardsForTest(service, f.Admin.Id); Assert.True(await service.IssueOneAsync(default)); Assert.False(await service.IssueOneAsync(default));
            var vouchers = await db.Vouchers.Where(v => v.ReferralRewardGrantId != null).ToArrayAsync(); Assert.Equal(4, vouchers.Length); Assert.All(vouchers, v => { Assert.Equal(1000, v.DiscountValue); Assert.Equal(owner.Id, v.RewardOwnerUserId); });
            Assert.Equal(4, await db.UserVouchers.CountAsync());
            var members = new MemberService(f.Repo);
            await Assert.ThrowsAsync<BusinessException>(() => members.ClaimAsync(f.Buyer.Id, vouchers[0].Id, default));
            Assert.DoesNotContain((await members.VouchersAsync(f.Buyer.Id, new(), default)).Items, v => vouchers.Select(x => x.Id).Contains(v.Id));
            Assert.Equal(4, (await members.MyVouchersAsync(owner.Id, new(), default)).Items.Count);
            var historical = await service.MeAsync(owner.Id, previousMonth, default); Assert.Null(historical.NextRank); Assert.Equal(4000, historical.TotalRewardValue);
            var relation = await db.AffiliateReferrals.SingleAsync();
            await service.ReviewAsync(f.Admin.Id, relation.Id, new("INVALID", "Bằng chứng tài khoản không hợp lệ"), default);
            Assert.All(await db.Set<ReferralRewardGrant>().ToArrayAsync(), g => Assert.Equal("REVIEW_REQUIRED", g.Status));
            Assert.All(await db.Vouchers.Where(v => v.ReferralRewardGrantId != null).ToArrayAsync(), v => Assert.Equal("REFERRAL_HOLD", v.Status));
            Assert.Single((await service.LeaderboardAsync(owner.Id, previousMonth, new(), default)).Items);
            Assert.Equal(0, await db.AffiliateWalletTransactions.CountAsync());
            await service.ReviewAsync(f.Admin.Id, relation.Id, new("QUALIFIED", "Kết quả xác minh bổ sung: tài khoản hợp lệ"), default);
            Assert.All(await db.Set<ReferralRewardGrant>().ToArrayAsync(), g => Assert.Equal("ISSUED", g.Status));
            Assert.All(await db.Vouchers.Where(v => v.ReferralRewardGrantId != null).ToArrayAsync(), v => Assert.Equal("ACTIVE", v.Status));
            Assert.False(await service.QualifyOneAsync(default)); Assert.False(await service.IssueOneAsync(default));
        });
    }

    [Fact]
    public async Task ClearingAFraudHoldUsesTheMonthAllEligibilityConditionsActuallyBecomeSatisfied()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, id, owner, _) = await ReferralProgram(db, f);
            await service.PublishAsync(f.Admin.Id, id, default);
            var relation = new AffiliateReferral { ReferrerUserId = owner.Id, ReferredUserId = f.Buyer.Id, ReferralCode = owner.ReferralCode, Status = "HELD", CreatedAt = DateTimeOffset.UtcNow.AddMonths(-2) };
            db.Add(relation); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            await service.ParticipateAsync(owner.Id, null, default);
            await f.Add("REF-HOLD-CLEARED", days: 40);
            Assert.False(await service.QualifyOneAsync(default));
            await service.ReviewAsync(f.Admin.Id, relation.Id, new("PENDING", "Đã xác minh bằng chứng hợp lệ"), default);
            Assert.True(await service.QualifyOneAsync(default));
            db.ChangeTracker.Clear();
            var qualified = await db.AffiliateReferrals.SingleAsync(); Assert.Equal(id, qualified.QualifiedPeriodId); Assert.Equal(qualified.ReviewedAt, qualified.QualifiedAt);
        });
    }

    [Fact]
    public async Task MonthlyRankingUsesAchievementTimeThenStableIdentityAndKeepsMyPositionAcrossPages()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, periodId, owner, _) = await ReferralProgram(db, f); await service.PublishAsync(f.Admin.Id, periodId, default);
            var second = (await AddProductAffiliate(db, "REFERRAL-SECOND")).User;
            var third = (await AddProductAffiliate(db, "REFERRAL-THIRD")).User;
            var children = new[] { (await AddProductAffiliate(db, "REFERRAL-CHILD-A")).User, (await AddProductAffiliate(db, "REFERRAL-CHILD-B")).User, (await AddProductAffiliate(db, "REFERRAL-CHILD-C")).User };
            var owners = new[] { owner, second, third }; var achieved = DateTimeOffset.UtcNow.AddMinutes(-10);
            for (var i = 0; i < owners.Length; i++) db.Add(new AffiliateReferral { ReferrerUserId = owners[i].Id, ReferredUserId = children[i].Id, ReferralCode = owners[i].ReferralCode, Status = "QUALIFIED", CreatedAt = achieved.AddDays(-1), QualifiedAt = i == 0 ? achieved.AddMinutes(-1) : achieved, QualifiedPeriodId = periodId });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var expected = new[] { owner.Id }.Concat(new[] { second.Id, third.Id }.OrderBy(id => id)).ToArray();
            var all = await service.LeaderboardAsync(third.Id, null, new(), default);
            Assert.Equal(expected, all.Items.Select(e => e.UserId));
            var page = await service.LeaderboardAsync(third.Id, null, new(Page: 2, PageSize: 1), default);
            Assert.Equal(expected[1], Assert.Single(page.Items).UserId); Assert.Equal(2, page.Items[0].Position);
            Assert.Equal(Array.IndexOf(expected, third.Id) + 1, page.MyEntry!.Position);
            Assert.Equal(page.MyEntry.Position, (await service.MeAsync(third.Id, null, default)).Position);
        });
    }

    [Fact]
    public async Task PublishedBudgetIsValidatedAndParticipationRequiresNoEnrollment()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, id, owner, template) = await ReferralProgram(db, f);
            var reward = new ReferralRewardDto(template.Id, null, 0, 1, 30, 1);
            var ranks = Enumerable.Range(1, 5).Select((rank, i) => new ReferralRankDto(rank, "Hạng " + rank, i, "medal", "red", rank == 2 ? reward : null)).ToArray();
            await service.ConfigureAsync(f.Admin.Id, id, new(2, 0, 1, 1, ranks, []), default);
            await Assert.ThrowsAsync<BusinessException>(() => service.PublishAsync(f.Admin.Id, id, default));
            await service.ConfigureAsync(f.Admin.Id, id, new(3, 0, 1000, 1, ranks, []), default);
            await service.PublishAsync(f.Admin.Id, id, default);
            await service.ParticipateAsync(owner.Id, null, default); await service.ParticipateAsync(owner.Id, null, default);
            await service.ParticipateAsync(f.Buyer.Id, null, default);
            Assert.True((await service.MeAsync(owner.Id, null, default)).IsParticipating);
            Assert.True((await service.MeAsync(f.Buyer.Id, null, default)).IsParticipating);
            await Assert.ThrowsAsync<BusinessException>(() => service.CloseAsync(f.Admin.Id, id, default));
            Assert.Equal(0, (await service.ProgramAsync(null, default)).ParticipantCount);
        });
    }
}
