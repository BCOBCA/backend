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
    public async Task AnnualReferralBundleHistoryShowsEachTemplateUnitAndAuthoritativeHundredThousandTotal()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var fixture = new Fixture(db); await fixture.Initialize();
            var owner = (await AddProductAffiliate(db, "BUNDLE-HISTORY-OWNER")).User;
            var year = CommerceRules.VietnamDate(DateTimeOffset.UtcNow).Year - 1;
            var start = new DateTimeOffset(year, 1, 1, 0, 0, 0, TimeSpan.FromHours(7)).ToUniversalTime();
            var period = new ReferralPeriod { Month = year.ToString(), PeriodType = "ANNUAL_RANK", StartsAt = start, EndsAt = start.AddYears(1), Status = "CLOSED", ClosedAt = start.AddYears(1) };
            var issuedAt = period.EndsAt.AddMinutes(1); var expiry = DateTimeOffset.UtcNow.AddDays(30);
            var template20 = new Voucher { Code = "BUNDLE-TEMPLATE-20", DiscountType = "FIXED", DiscountValue = 20000, Status = "ACTIVE", StartsAt = start, ExpiresAt = expiry, PerUserLimit = 1 };
            var template30 = new Voucher { Code = "BUNDLE-TEMPLATE-30", DiscountType = "FIXED", DiscountValue = 30000, Status = "ACTIVE", StartsAt = start, ExpiresAt = expiry, PerUserLimit = 1 };
            ReferralRewardDto[] rewards = [new(template20.Id, "Voucher 20k", 20000, 2, 30, 1), new(template30.Id, "Voucher 30k", 30000, 2, 30, 1)];
            var entry = new ReferralEntryDto(owner.Id, "Bundle owner snapshot", "", 1, 30, 3, "Vàng", "medal", "#D4A52B", null, null, RankRewards: rewards);
            var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            var result = new ReferralResult { PeriodId = period.Id, UserId = owner.Id, Position = 1, SuccessfulReferrals = 30, AchievedAt = period.EndsAt.AddDays(-1), SnapshotJson = JsonSerializer.Serialize(entry, json), CreatedAt = period.EndsAt };
            var snapshots = new Dictionary<Guid, object> {
                [template20.Id] = new { Description = "Voucher 20k", DiscountType = "FIXED", DiscountValue = 20000m, MaxDiscount = (decimal?)null, MinOrderAmount = 0m, MinLevel = 1, Targets = Array.Empty<VoucherTarget>() },
                [template30.Id] = new { Description = "Voucher 30k", DiscountType = "FIXED", DiscountValue = 30000m, MaxDiscount = (decimal?)null, MinOrderAmount = 0m, MinLevel = 1, Targets = Array.Empty<VoucherTarget>() }
            };
            var grant = new ReferralRewardGrant { PeriodId = period.Id, UserId = owner.Id, ResultId = result.Id, VoucherTemplateId = template20.Id, Type = "ANNUAL_RANK", Status = "ISSUED", Attempts = 1,
                CreatedAt = period.EndsAt, IssuedAt = issuedAt, ExpiresAt = expiry, RewardJson = JsonSerializer.Serialize(rewards, json), VoucherSnapshotJson = JsonSerializer.Serialize(snapshots, json) };
            db.AddRange(period, result, template20, template30, grant);
            for (var index = 0; index < 4; index++)
            {
                var template = index < 2 ? template20 : template30;
                var voucher = new Voucher { Code = "BUNDLE-UNIT-" + index, ReferralRewardGrantId = grant.Id, RewardOwnerUserId = owner.Id, RewardTemplateId = template.Id,
                    RewardUnitIndex = index, DiscountType = template.DiscountType, DiscountValue = template.DiscountValue, Status = "ACTIVE", StartsAt = issuedAt, CreatedAt = issuedAt,
                    ExpiresAt = expiry, PerUserLimit = 1, UsageLimit = 1 };
                db.AddRange(voucher, new UserVoucher { UserId = owner.Id, VoucherId = voucher.Id, Status = "AVAILABLE", ClaimedAt = issuedAt });
            }
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var service = new ReferralService(fixture.Repo, fixture.Config);
            var history = Assert.Single((await service.RewardHistoryAsync(owner.Id, new(), default)).Items);
            Assert.Null(history.RankReward); Assert.Equal("ANNUAL_RANK", history.PeriodType); Assert.Equal(100000, history.TotalValue);
            var rankRewards = history.RankRewards!;
            Assert.Equal(2, rankRewards.Count); Assert.Equal(100000, rankRewards.Sum(r => r.Value * r.Quantity));
            var awarded = Assert.Single(history.Grants); Assert.Equal("Bộ voucher thưởng hạng", awarded.Name); Assert.Equal(0, awarded.Value); Assert.Equal(4, awarded.Quantity);
            Assert.Equal(100000m, awarded.TotalValue); Assert.Equal(issuedAt, awarded.IssuedAt); Assert.Equal(2, awarded.Rewards!.Count);
            var units = awarded.Vouchers!;
            Assert.Equal(new decimal[] { 20000, 20000, 30000, 30000 }, units.Select(v => v.Value).OrderBy(v => v).ToArray());
            Assert.All(units, voucher => Assert.Equal("AVAILABLE", voucher.Status));
            var list = Assert.Single((await service.RewardsAsync(owner.Id, null, new(), default)).Items); Assert.Equal(100000m, list.TotalValue); Assert.Equal(issuedAt, list.IssuedAt);
            var day = CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            var finance = await fixture.Reports.ReferralRewardsAsync(fixture.Admin.Id, new(day.AddDays(-365), day, PageSize: 50), default);
            Assert.Equal(4, finance.Totals.IssuedCount); Assert.Equal(100000, finance.Totals.IssuedFaceValue); Assert.Equal(0, finance.Totals.NetExpense);
            Assert.Equal(new decimal[] { 20000, 20000, 30000, 30000 }, finance.Rows.Items.Where(r => r.Type == "ISSUED").Select(r => r.FaceValue).OrderBy(v => v).ToArray());
        });
    }
}
