using BCOBCA.BLL.Common;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task AnnualCompetitionAssignsFiveUniqueWinnersAndLivePreviewMatchesClosedVoucherGrants()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, yearId, _) = await NewReferralYearAsync(db, f);
            var yearKey = (int.Parse(ReferralProgramRules.Year(DateTimeOffset.UtcNow)) - 1).ToString();
            var range = ReferralProgramRules.Range(yearKey, "ANNUAL_RANK");
            var period = await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == yearId);
            period.Month = yearKey; period.StartsAt = range.Start; period.EndsAt = range.End; period.PublishedAt = range.Start;
            var owners = new List<Guid>(); int[] counts = [7, 7, 6, 5, 4, 3];
            for (var index = 0; index < counts.Length; index++)
            {
                var owner = await AddProductAffiliate(db, "SINGLE-RANK-" + index); owners.Add(owner.User.Id);
                for (var unit = 0; unit < counts[index]; unit++)
                {
                    var account = new Account { Email = $"single-rank-{index}-{unit}@example.test", Status = 1 };
                    var buyer = new User { AccountId = account.Id, ReferralCode = $"SINGLE-BUYER-{index}-{unit}" };
                    db.AddRange(account, buyer, new AffiliateReferral { ReferrerUserId = owner.User.Id, ReferredUserId = buyer.Id,
                        Status = "QUALIFIED", QualifiedPeriodId = yearId, QualifiedAt = range.Start.AddDays(20 + index), CreatedAt = range.Start });
                }
            }
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            for (var index = 0; index < owners.Count; index++)
            {
                var me = await service.MeAsync(owners[index], yearKey, default, "ANNUAL_RANK");
                Assert.Equal(index < 5 ? 5 - index : 0, me.Rank); Assert.Equal(counts[index], me.SuccessfulReferrals);
                Assert.Equal(index < 5 ? 2000 : 0, me.TotalRewardValue);
            }
            var preview = await service.ResultsAsync(f.Admin.Id, yearId, new(PageSize: 20), default);
            Assert.Equal(new[] { 5, 4, 3, 2, 1, 0 }, preview.Items.Select(e => e.Rank));
            var publicPreview = await service.LeaderboardAsync(null, yearKey, new(PageSize: 20), default, "ANNUAL_RANK");
            Assert.Equal(preview.Items.Select(e => (e.UserId, e.Position, e.Rank, e.SuccessfulReferrals)), publicPreview.Items.Select(e => (e.UserId, e.Position, e.Rank, e.SuccessfulReferrals)));
            Assert.Equal(6, publicPreview.TotalItems); Assert.Null(publicPreview.MyEntry); Assert.Null(publicPreview.LeaderboardLimit);
            var secondPage = await service.LeaderboardAsync(owners[0], yearKey, new(Page: 2, PageSize: 2), default, "ANNUAL_RANK");
            Assert.Equal(new[] { 3, 4 }, secondPage.Items.Select(e => e.Position));
            Assert.Equal(new[] { 3, 2 }, secondPage.Items.Select(e => e.Rank));
            Assert.Equal(owners[0], secondPage.MyEntry!.UserId); Assert.Equal(3, secondPage.TotalPages);
            await service.CloseAsync(f.Admin.Id, yearId, default); await service.CloseAsync(f.Admin.Id, yearId, default);
            Assert.Equal(5, await db.Set<ReferralRewardGrant>().CountAsync());
            await ApproveFrozenAwardsForTest(service, f.Admin.Id);
            while (await service.IssueOneAsync(default)) { db.ChangeTracker.Clear(); }
            Assert.Equal(10, await db.UserVouchers.CountAsync());
            Assert.False(await db.Set<ReferralRewardGrant>().AnyAsync(g => g.UserId == owners[5]));
            var closed = await service.ResultsAsync(f.Admin.Id, yearId, new(PageSize: 20), default);
            Assert.Equal(preview.Items.Select(e => e.Rank), closed.Items.Select(e => e.Rank));
            var publicClosed = await service.LeaderboardAsync(owners[5], yearKey, new(PageSize: 20), default, "ANNUAL_RANK");
            Assert.Equal(closed.Items.Select(e => (e.UserId, e.Position, e.Rank, e.SuccessfulReferrals)), publicClosed.Items.Select(e => (e.UserId, e.Position, e.Rank, e.SuccessfulReferrals)));
            Assert.Equal(0, publicClosed.MyEntry!.Rank); Assert.Equal(6, publicClosed.MyEntry.Position);
            Assert.Equal(0, (await service.MeAsync(owners[5], yearKey, default, "ANNUAL_RANK")).TotalRewardValue);
        });
    }
}
