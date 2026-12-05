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
    [Fact]
    public async Task ManagementMonthlyQueriesRetainFrozenLegacyAllocationsAndBothGrantTypes()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var service = new ReferralService(f.Repo, f.Config); var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            var year = (int.Parse(ReferralProgramRules.Year(DateTimeOffset.UtcNow)) - 1).ToString();
            var month = year + "-02"; var range = ReferralProgramRules.Range(month);
            var voucher = new Voucher { Code = "LEGACY-MANAGEMENT-VOUCHER", DiscountType = "FIXED", DiscountValue = 1000, Status = "ACTIVE", StartsAt = range.Start, ExpiresAt = range.End };
            var rank = new ReferralRewardDto(voucher.Id, "Legacy rank", 1000, 2, 30, 1);
            var top = rank with { Name = "Legacy top", Quantity = 3 };
            var period = new ReferralPeriod { PeriodType = ReferralProgramRules.LegacyMonthly, Month = month, Status = "CLOSED", StartsAt = range.Start, EndsAt = range.End, ConfigurationJson = JsonSerializer.Serialize(new ReferralConfigurationDto(0, 10000, 100, [], []), json) };
            var entry = new ReferralEntryDto(f.Buyer.Id, "Frozen legacy winner", "", 3, 8, 2, "Frozen legacy rank", "medal", "#D32630", top, rank);
            var result = new ReferralResult { PeriodId = period.Id, UserId = f.Buyer.Id, Position = 3, SuccessfulReferrals = 8, AchievedAt = range.Start.AddDays(4), SnapshotJson = JsonSerializer.Serialize(entry, json) };
            db.AddRange(voucher, period, result,
                new ReferralRewardGrant { PeriodId = period.Id, UserId = f.Buyer.Id, ResultId = result.Id, VoucherTemplateId = voucher.Id, Type = "RANK", Status = "ISSUED", RewardJson = JsonSerializer.Serialize(rank, json) },
                new ReferralRewardGrant { PeriodId = period.Id, UserId = f.Buyer.Id, ResultId = result.Id, VoucherTemplateId = voucher.Id, Type = "TOP", Status = "ISSUED", RewardJson = JsonSerializer.Serialize(top, json) });
            await db.SaveChangesAsync();
            var monthly = await service.ManagementLeaderboardAsync(f.Admin.Id, new(Month: month), default);
            var winner = Assert.Single(monthly.Items); Assert.Equal(3, winner.Position); Assert.Equal(8, winner.SuccessfulReferrals); Assert.Equal(ReferralProgramRules.LegacyMonthly, winner.PeriodType);
            Assert.Equal(2, winner.Rewards.Count); Assert.Equal(5000, winner.TotalRewardValue); Assert.Equal("Frozen legacy rank", winner.RankName);
            var grants = await service.ManagementGrantsAsync(f.Admin.Id, new(Month: month), default);
            Assert.Equal(2, grants.TotalItems); Assert.All(grants.Items, g => Assert.Equal(ReferralProgramRules.LegacyMonthly, g.PeriodType)); Assert.Equal(5000, grants.Summary.TotalValue);
            Assert.Empty((await service.ManagementLeaderboardAsync(f.Admin.Id, new(PeriodType: ReferralProgramRules.AnnualRank, Month: year), default)).Items);
            Assert.Empty((await service.ManagementGrantsAsync(f.Admin.Id, new(PeriodType: ReferralProgramRules.AnnualRank, Month: year), default)).Items);
            var modern = new ReferralPeriod { PeriodType = ReferralProgramRules.MonthlyTop, Month = month, Status = "CLOSED", StartsAt = range.Start, EndsAt = range.End, ConfigurationJson = JsonSerializer.Serialize(new ReferralConfigurationDto(0, 0, 0, [], []), json) };
            db.Add(modern); await db.SaveChangesAsync();
            Assert.Empty((await service.ManagementLeaderboardAsync(f.Admin.Id, new(Month: month), default)).Items);
        });
    }
}
