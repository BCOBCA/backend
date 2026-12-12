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
    private static async Task<(ReferralService Service, Guid YearId, Voucher Template)> NewReferralYearAsync(ApplicationDbContext db, Fixture f, decimal minOrderAmount = 1, bool verifyBuyer = true)
    {
        var template = new Voucher { Code = "ANNUAL-REFERRAL-TEMPLATE", Description = "Year and Top voucher", DiscountType = "FIXED", DiscountValue = 1000,
            PerUserLimit = 1, MinOrderAmount = 10000, Status = "ACTIVE", StartsAt = DateTimeOffset.UtcNow.AddDays(-1), ExpiresAt = DateTimeOffset.UtcNow.AddYears(1) };
        db.Add(template); await db.SaveChangesAsync();
        var service = new ReferralService(f.Repo, ProductProgramConfig());
        var yearId = await service.CreatePeriodAsync(f.Admin.Id, ReferralProgramRules.Year(DateTimeOffset.UtcNow), default, "ANNUAL_RANK");
        var ranks = Enumerable.Range(1, 5).Select(i => new ReferralRankDto(i, "Annual rank " + i, i, "medal", "#D32630", null,
            [new(template.Id, null, 0, 2, 180, i)])).ToArray();
        await service.ConfigureAsync(f.Admin.Id, yearId, new(1, minOrderAmount, 0, 0, ranks, []), default);
        await service.PublishAsync(f.Admin.Id, yearId, default);
        (await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == yearId)).PublishedAt = ReferralProgramRules.Range(ReferralProgramRules.Year(DateTimeOffset.UtcNow), "ANNUAL_RANK").Start;
        if (verifyBuyer)
        {
            (await db.Accounts.SingleAsync(a => a.Id == f.BuyerAccount.Id)).EmailVerified = true;
            db.Add(new AccountActionToken { AccountId = f.BuyerAccount.Id, Action = "VERIFY_EMAIL", TokenHash = Guid.NewGuid().ToString("N"), CreatedAt = DateTimeOffset.UtcNow.AddYears(-2), ExpiresAt = DateTimeOffset.UtcNow.AddYears(-2).AddHours(1), UsedAt = DateTimeOffset.UtcNow.AddYears(-2) });
        }
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        return (service, yearId, template);
    }

    private static async Task<Guid> NewReferralTopMonthAsync(ReferralService service, Fixture f, Voucher template)
    {
        var id = await service.CreatePeriodAsync(f.Admin.Id, ReferralProgramRules.Month(DateTimeOffset.UtcNow), default, "MONTHLY_TOP");
        var top = new ReferralTopRewardDto(Guid.NewGuid(), "Top1–50", 1, 50, 1, new(template.Id, null, 0, 1, 30, 1));
        await service.ConfigureAsync(f.Admin.Id, id, new(1, 999, 50000, 0, [], [top]), default);
        await service.PublishAsync(f.Admin.Id, id, default); return id;
    }

    [Fact]
    public async Task MonthlyTopAndAnnualRanksAreUnlimitedAndLegacyIsNotImported()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, yearId, template) = await NewReferralYearAsync(db, f, 100000);
            var enrolled = await AddProductAffiliate(db, "ANNUAL-LAST-SLOT"); var owner = await AddProductAffiliate(db, "UNLIMITED-MONTHLY");
            await service.ParticipateAsync(enrolled.User.Id, null, default, "ANNUAL_RANK");
            await service.ParticipateAsync(owner.User.Id, null, default, "ANNUAL_RANK");
            Assert.True((await service.MeAsync(owner.User.Id, null, default, "ANNUAL_RANK")).IsParticipating);
            await NewReferralTopMonthAsync(service, f, template);
            await service.ParticipateAsync(owner.User.Id, null, default, "MONTHLY_TOP");
            var buyerAccount = new Account { Email = "valid-annual-buyer@example.test", Status = 1 }; var buyer = new User { AccountId = buyerAccount.Id, ReferralCode = "VALID-ANNUAL-BUYER" };
            db.AddRange(buyerAccount, buyer, new AffiliateReferral { ReferrerUserId = owner.User.Id, ReferredUserId = buyer.Id, ReferralCode = owner.User.ReferralCode, Status = "QUALIFIED", QualifiedPeriodId = yearId, QualifiedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var legacyId = await service.CreatePeriodAsync(f.Admin.Id, ReferralProgramRules.Month(DateTimeOffset.UtcNow), default);
            var ranks = Enumerable.Range(1,5).Select(i => new ReferralRankDto(i,"Legacy"+i,i-1,"medal","#D32630",i == 2 ? new(template.Id,null,0,1,30,1) : null)).ToArray();
            await service.ConfigureAsync(f.Admin.Id, legacyId, new(1,0,1000000,100,ranks,[]), default); await service.PublishAsync(f.Admin.Id, legacyId, default);
            (await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == legacyId)).PublishedAt = ReferralProgramRules.Range(ReferralProgramRules.Month(DateTimeOffset.UtcNow)).Start;
            db.Add(new AffiliateReferral { ReferrerUserId = owner.User.Id, ReferredUserId = f.Buyer.Id, ReferralCode = owner.User.ReferralCode, Status = "PENDING" });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var data = await f.Add("LEGACY-BELOW-ANNUAL-MINIMUM", 7, earnings: false);
            (await db.OrderItems.SingleAsync()).TotalPrice = 50000; (await db.Orders.SingleAsync()).TotalAmount = 50000;
            (await db.Payments.SingleAsync()).Amount = 50000; (await db.Shipments.SingleAsync()).CollectedCodAmount = 50000;
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            // Historical qualification lineage is not reinterpreted as a modern entitlement.
            var legacyReferral = await db.AffiliateReferrals.SingleAsync(r => r.ReferredUserId == f.Buyer.Id);
            legacyReferral.Status = "QUALIFIED"; legacyReferral.QualifiedPeriodId = legacyId; legacyReferral.QualifiedAt = DateTimeOffset.UtcNow; legacyReferral.QualifiedOrderId = data.Order.Id;
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            Assert.False(await service.QualifyOneAsync(default));
            var annual = await service.MeAsync(owner.User.Id, null, default, "ANNUAL_RANK");
            Assert.Equal(1, annual.SuccessfulReferrals); Assert.True(annual.IsParticipating); Assert.Single(annual.RankRewards!);
            var monthly = await service.MeAsync(owner.User.Id, null, default, "MONTHLY_TOP");
            Assert.Equal(1, monthly.SuccessfulReferrals); Assert.NotNull(monthly.TopReward);
            Assert.Single((await service.LeaderboardAsync(owner.User.Id, null, new(), default, "MONTHLY_TOP")).Items);
            Assert.Contains("UNLIMITED-MONTHLY", (await service.InvitationAsync(owner.User.Id, default)).Url);
        });
    }

    [Fact]
    public async Task MonthlyClosureDoesNotDrainOrWaitForLaterAnnualQualificationBacklog()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, yearId, template) = await NewReferralYearAsync(db, f); var owner = await AddProductAffiliate(db, "MONTH-CUTOFF");
            await service.ParticipateAsync(owner.User.Id, null, default, "ANNUAL_RANK");
            var monthId = await NewReferralTopMonthAsync(service, f, template);
            var previousYear = (int.Parse(ReferralProgramRules.Year(DateTimeOffset.UtcNow)) - 1).ToString();
            var range = ReferralProgramRules.Range(previousYear, "ANNUAL_RANK"); var monthRange = ReferralProgramRules.Range(previousYear + "-03", "MONTHLY_TOP");
            var year = await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == yearId); year.Month = previousYear; year.StartsAt = range.Start; year.EndsAt = range.End; year.PublishedAt = range.Start;
            var month = await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == monthId); month.Month = previousYear + "-03"; month.StartsAt = monthRange.Start; month.EndsAt = monthRange.End; month.PublishedAt = monthRange.Start;
            db.Add(new AffiliateReferral { ReferrerUserId = owner.User.Id, ReferredUserId = f.Buyer.Id, ReferralCode = owner.User.ReferralCode, Status = "PENDING", CreatedAt = range.Start });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var data = await f.Add("LATER-ANNUAL-BACKLOG", 7, earnings: false); var delivered = range.Start.AddMonths(6);
            var order = await db.Orders.SingleAsync(); order.CreatedAt = delivered.AddDays(-1); order.DeliveredAt = delivered; order.ProtectionExpiresAt = delivered.AddDays(7);
            var payment = await db.Payments.SingleAsync(); payment.CreatedAt = order.CreatedAt; payment.PaidAt = delivered;
            (await db.Shipments.SingleAsync()).DeliveredAt = delivered; (await db.Set<ShipmentEvent>().SingleAsync()).OccurredAt = delivered;
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            await service.CloseAsync(f.Admin.Id, monthId, default); db.ChangeTracker.Clear();
            Assert.Equal("PENDING", (await db.AffiliateReferrals.SingleAsync()).Status);
            Assert.Empty(await db.Set<ReferralRewardGrant>().ToArrayAsync());
            Assert.True(await service.QualifyOneAsync(default)); db.ChangeTracker.Clear();
            Assert.Equal(yearId, (await db.AffiliateReferrals.SingleAsync()).QualifiedPeriodId);
            Assert.Equal(1, (await service.MeAsync(owner.User.Id, previousYear, default, "ANNUAL_RANK")).SuccessfulReferrals);
            Assert.Equal(0, (await service.MeAsync(owner.User.Id, previousYear + "-03", default, "MONTHLY_TOP")).SuccessfulReferrals);
        });
    }

    [Fact]
    public async Task AnnualReferralQualifiesAndSharesWithoutAnyMonthlyTopCampaign()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, yearId, _) = await NewReferralYearAsync(db, f);
            var owner = await AddProductAffiliate(db, "ANNUAL-ONLY");
            await service.ParticipateAsync(owner.User.Id, null, default, "ANNUAL_RANK");
            db.Add(new AffiliateReferral { ReferrerUserId = owner.User.Id, ReferredUserId = f.Buyer.Id, ReferralCode = owner.User.ReferralCode, Status = "PENDING" });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var order = await f.Add("ANNUAL-ONLY-QUALIFICATION", 7, earnings: false);
            Assert.True(await service.QualifyOneAsync(default)); db.ChangeTracker.Clear();
            Assert.False(await service.QualifyOneAsync(default));
            var relation = await db.AffiliateReferrals.SingleAsync(); Assert.Equal(yearId, relation.QualifiedPeriodId); Assert.Equal(order.Order.Id, relation.QualifiedOrderId);
            var annual = await service.MeAsync(owner.User.Id, null, default, "ANNUAL_RANK");
            Assert.Equal(1, annual.SuccessfulReferrals); Assert.True(annual.IsParticipating); Assert.Single(annual.RankRewards!); Assert.Null(annual.TopReward);
            Assert.Equal("UNPUBLISHED", (await service.ProgramAsync(null, default, "MONTHLY_TOP")).Status);
            Assert.Contains("/register?ref=ANNUAL-ONLY", (await service.InvitationAsync(owner.User.Id, default)).Url);
            Assert.Equal(ReferralProgramRules.Month(relation.QualifiedAt!.Value), Assert.Single((await service.HistoryAsync(owner.User.Id, new(), default)).Items).Month);
        });
    }

    [Fact]
    public async Task MonthlyReferralLeaderboardCapsFiftyButRetainsPersonalPositionAndAnnualCount()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, yearId, template) = await NewReferralYearAsync(db, f);
            var monthlyId = await NewReferralTopMonthAsync(service, f, template);
            var monthly = await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == monthlyId);
            Guid last = Guid.Empty;
            for (var i = 1; i <= 51; i++)
            {
                var account = new Account { Email = "top-owner-" + i + "@example.test", Status = 1 };
                var owner = new User { Id = Guid.Parse("10000000-0000-0000-0000-" + i.ToString("D12")), AccountId = account.Id, ReferralCode = "TOP-OWNER-" + i };
                var buyerAccount = new Account { Email = "top-buyer-" + i + "@example.test", Status = 1 };
                var buyer = new User { AccountId = buyerAccount.Id, ReferralCode = "TOP-BUYER-" + i };
                db.AddRange(account, owner, buyerAccount, buyer,
                    new AffiliateReferral { ReferrerUserId = owner.Id, ReferredUserId = buyer.Id, ReferralCode = owner.ReferralCode, Status = "QUALIFIED", QualifiedPeriodId = yearId, QualifiedAt = monthly.StartsAt });
                last = owner.Id;
            }
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var first = await service.LeaderboardAsync(last, null, new(PageSize: 20), default, "MONTHLY_TOP");
            Assert.Equal(50, first.TotalItems); Assert.Equal(3, first.TotalPages); Assert.Equal(51, first.MyEntry!.Position); Assert.Null(first.MyEntry.TopReward);
            Assert.Equal(20, first.Items.Count); Assert.All(first.Items, row => { Assert.Null(row.RankReward); Assert.Equal(0, row.Rank); });
            var third = await service.LeaderboardAsync(last, null, new(Page: 3, PageSize: 20), default, "MONTHLY_TOP");
            Assert.Equal(10, third.Items.Count); Assert.Equal(41, third.Items[0].Position); Assert.Equal(50, third.Items[^1].Position);
            Assert.Empty((await service.LeaderboardAsync(last, null, new(Page: 4, PageSize: 20), default, "MONTHLY_TOP")).Items);
            var annual = await service.MeAsync(last, null, default, "ANNUAL_RANK"); Assert.Equal(1, annual.SuccessfulReferrals); Assert.Empty(annual.RankRewards!); Assert.Equal(0, annual.Rank); Assert.Null(annual.TopReward);
            Assert.Equal(0, (await service.ProgramAsync(null, default, "MONTHLY_TOP")).MinOrderAmount);
        });
    }

    [Fact]
    public async Task MonthlyAndAnnualClosuresIssueIndependentVouchersAndNewYearStartsAtZero()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, yearId, template) = await NewReferralYearAsync(db, f);
            var owner = await AddProductAffiliate(db, "YEAR-AND-MONTH");
            await service.ParticipateAsync(owner.User.Id, null, default, "ANNUAL_RANK");
            var monthId = await NewReferralTopMonthAsync(service, f, template);
            var previousYear = (int.Parse(ReferralProgramRules.Year(DateTimeOffset.UtcNow)) - 1).ToString();
            var yearRange = ReferralProgramRules.Range(previousYear, "ANNUAL_RANK");
            var monthKey = previousYear + "-12"; var monthRange = ReferralProgramRules.Range(monthKey, "MONTHLY_TOP");
            var year = await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == yearId); year.Month = previousYear; year.StartsAt = yearRange.Start; year.EndsAt = yearRange.End; year.PublishedAt = yearRange.Start;
            var month = await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == monthId); month.Month = monthKey; month.StartsAt = monthRange.Start; month.EndsAt = monthRange.End; month.PublishedAt = monthRange.Start;
            var otherAccount = new Account { Email = "annual-second-buyer@example.test", Status = 1 }; var other = new User { AccountId = otherAccount.Id, ReferralCode = "ANNUAL-SECOND-BUYER" };
            db.AddRange(otherAccount, other, new AffiliateReferral { ReferrerUserId = owner.User.Id, ReferredUserId = f.Buyer.Id, ReferralCode = owner.User.ReferralCode, Status = "QUALIFIED", QualifiedPeriodId = yearId, QualifiedAt = yearRange.Start.AddDays(35) },
                new AffiliateReferral { ReferrerUserId = owner.User.Id, ReferredUserId = other.Id, ReferralCode = owner.User.ReferralCode, Status = "QUALIFIED", QualifiedPeriodId = yearId, QualifiedAt = monthRange.Start.AddDays(2) });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            Assert.Equal(2, (await service.MeAsync(owner.User.Id, previousYear, default, "ANNUAL_RANK")).SuccessfulReferrals);
            Assert.Equal(1, (await service.MeAsync(owner.User.Id, monthKey, default, "MONTHLY_TOP")).SuccessfulReferrals);
            await service.CloseAsync(f.Admin.Id, monthId, default); await service.CloseAsync(f.Admin.Id, monthId, default);
            Assert.Equal("MONTHLY_TOP", Assert.Single(await db.Set<ReferralRewardGrant>().ToArrayAsync()).Type);
            await ApproveFrozenAwardsForTest(service, f.Admin.Id); Assert.True(await service.IssueOneAsync(default)); Assert.False(await service.IssueOneAsync(default));
            await service.CloseAsync(f.Admin.Id, yearId, default); await service.CloseAsync(f.Admin.Id, yearId, default);
            Assert.Equal(2, await db.Set<ReferralRewardGrant>().CountAsync()); await ApproveFrozenAwardsForTest(service, f.Admin.Id); Assert.True(await service.IssueOneAsync(default)); Assert.False(await service.IssueOneAsync(default));
            var vouchers = await db.Vouchers.Where(v => v.ReferralRewardGrantId != null).ToArrayAsync(); Assert.Equal(3, vouchers.Length);
            Assert.All(vouchers, voucher => { Assert.Equal(owner.User.Id, voucher.RewardOwnerUserId); Assert.Equal(1000, voucher.DiscountValue); });
            Assert.All(vouchers.Where(v => v.ExpiresAt - v.StartsAt == TimeSpan.FromDays(30)), voucher => Assert.Equal(0, voucher.MinOrderAmount));
            Assert.All(vouchers.Where(v => v.ExpiresAt - v.StartsAt == TimeSpan.FromDays(180)), voucher => Assert.Equal(2000, voucher.MinOrderAmount));
            var annualResult = await service.MeAsync(owner.User.Id, previousYear, default, "ANNUAL_RANK"); Assert.Equal(2, annualResult.SuccessfulReferrals); Assert.Equal(2000, annualResult.TotalRewardValue);
            var monthResult = await service.MeAsync(owner.User.Id, monthKey, default, "MONTHLY_TOP"); Assert.Equal(1, monthResult.SuccessfulReferrals); Assert.Equal(1000, monthResult.TotalRewardValue); Assert.Null(monthResult.RankReward);
            Assert.Equal(0, (await service.MeAsync(owner.User.Id, null, default, "ANNUAL_RANK")).SuccessfulReferrals);
            var history = await service.RewardHistoryAsync(owner.User.Id, new(), default);
            Assert.Equal(2, history.TotalItems); Assert.Contains(history.Items, r => r.PeriodType == "ANNUAL_RANK" && r.SuccessfulReferrals == 2 && r.TopReward == null);
            Assert.Contains(history.Items, r => r.PeriodType == "MONTHLY_TOP" && r.SuccessfulReferrals == 1 && r.RankReward == null);
            Assert.Equal(0, await db.AffiliateWalletTransactions.CountAsync());
        });
    }
}
