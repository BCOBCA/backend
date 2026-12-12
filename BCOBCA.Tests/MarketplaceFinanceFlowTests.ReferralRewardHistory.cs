using BCOBCA.BLL.Common;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task ReferralRewardHistoryReturnsOwnerScopedFrozenResultsAndEachVoucherState()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, periodId, owner, _) = await ReferralProgram(db, f);
            await service.PublishAsync(f.Admin.Id, periodId, default);
            var month = ReferralProgramRules.Month(ReferralProgramRules.Range(ReferralProgramRules.Month(DateTimeOffset.UtcNow)).Start.AddDays(-1));
            var range = ReferralProgramRules.Range(month);
            var period = await db.Set<ReferralPeriod>().SingleAsync(); period.Month = month; period.StartsAt = range.Start; period.EndsAt = range.End; period.PublishedAt = range.Start;
            db.Add(new AffiliateReferral { ReferrerUserId = owner.Id, ReferredUserId = f.Buyer.Id, ReferralCode = owner.ReferralCode, Status = "QUALIFIED", QualifiedAt = range.Start.AddDays(1), QualifiedPeriodId = periodId });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            await service.CloseAsync(f.Admin.Id, periodId, default);
            await ApproveFrozenAwardsForTest(service, f.Admin.Id); Assert.True(await service.IssueOneAsync(default)); await ApproveFrozenAwardsForTest(service, f.Admin.Id); Assert.True(await service.IssueOneAsync(default));
            var initial = await service.RewardHistoryAsync(owner.Id, new(), default);
            var result = Assert.Single(initial.Items); Assert.Equal(month, result.Month); Assert.Equal(2, result.Rank); Assert.Equal(1, result.Position); Assert.Equal(1, result.SuccessfulReferrals); Assert.Equal(2, result.Grants.Count); Assert.Equal(4000, result.TotalValue);
            Assert.All(result.Grants, grant => { Assert.Equal(2, grant.Vouchers!.Count); Assert.All(grant.Vouchers, unit => Assert.Equal("AVAILABLE", unit.Status)); });
            Assert.Empty((await service.RewardHistoryAsync(f.Buyer.Id, new(), default)).Items);
            Assert.Empty((await service.RewardsAsync(f.Buyer.Id, null, new(), default)).Items);
            var order = await f.Add("REF-HISTORY-VOUCHER", days: 10);
            var vouchers = await db.Vouchers.Where(v => v.ReferralRewardGrantId != null).OrderBy(v => v.Code).ToArrayAsync();
            db.Add(new VoucherUsage { VoucherId = vouchers[0].Id, UserId = owner.Id, OrderId = order.Order.Id, Status = "APPLIED", DiscountAmount = 1000, CreatedAt = DateTimeOffset.UtcNow });
            vouchers[1].ExpiresAt = DateTimeOffset.UtcNow.AddDays(-1); vouchers[2].Status = "REFERRAL_HOLD"; vouchers[3].Status = "REVOKED";
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var actual = (await service.RewardHistoryAsync(owner.Id, new(), default)).Items.Single();
            var units = actual.Grants.SelectMany(g => g.Vouchers!).ToDictionary(v => v.Id);
            Assert.Equal("USED", units[vouchers[0].Id].Status); Assert.NotNull(units[vouchers[0].Id].UsedAt);
            Assert.Equal("EXPIRED", units[vouchers[1].Id].Status); Assert.Equal("HELD", units[vouchers[2].Id].Status); Assert.Equal("REVOKED", units[vouchers[3].Id].Status);
            var flatHistory = await service.ReceivedVouchersAsync(owner.Id, new(PageSize: 20), default, "LEGACY_MONTHLY");
            Assert.Equal(4, flatHistory.TotalItems);
            Assert.All(flatHistory.Items, row => Assert.Equal(units[row.Voucher.Id].Status, row.Voucher.Status));
            Assert.All(actual.Grants, grant => { Assert.Equal(2, grant.Rank); Assert.Equal(1, grant.Position); Assert.Equal(1, grant.SuccessfulReferrals); Assert.Null(grant.Error); });
            Assert.Equal(10000, units[vouchers[0].Id].MinOrderAmount); Assert.Equal("FIXED", units[vouchers[0].Id].DiscountType);
            var summary = await service.HistorySummaryAsync(owner.Id, default); Assert.Equal(1, summary.Total); Assert.Equal(1, summary.Qualified); Assert.Equal(0, summary.Pending);
            Assert.Empty((await service.HistoryAsync(f.Buyer.Id, new(), default)).Items);
            Assert.Single((await service.HistoryAsync(owner.Id, new() { Status = "QUALIFIED" }, default)).Items);
            Assert.Empty((await service.HistoryAsync(owner.Id, new() { Status = "PENDING" }, default)).Items);
        });
    }
}
