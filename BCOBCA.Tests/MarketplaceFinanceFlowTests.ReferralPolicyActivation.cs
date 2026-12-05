using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task PolicyMonthlyPublicationRequiresAnAnnualQualificationPolicy()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var template = new Voucher { Code = "TOP-DEPENDENCY", DiscountType = "FIXED", DiscountValue = 123000, Status = "ACTIVE", StartsAt = DateTimeOffset.UtcNow.AddDays(-1), ExpiresAt = DateTimeOffset.UtcNow.AddYears(1) };
            db.Add(template); await db.SaveChangesAsync();
            var service = new ReferralService(f.Repo, ProductProgramConfig());
            var start = ReferralProgramRules.Range(ReferralProgramRules.Month(DateTimeOffset.UtcNow), ReferralProgramRules.MonthlyTop).Start;
            var draft = await service.SavePolicyAsync(f.Admin.Id, null, new(ReferralProgramRules.MonthlyTop, "Top month", start, ReferralRewardDefaults.Monthly(_ => template.Id), "Changed rewards"), default);
            var failure = await Assert.ThrowsAsync<BusinessException>(() => service.ChangePolicyStatusAsync(f.Admin.Id, draft.Id, draft.Revision, true, default));
            Assert.Contains("năm", failure.Message);
            db.ChangeTracker.Clear();
            Assert.Equal("DRAFT", (await db.Set<ReferralPolicy>().SingleAsync()).Status);
        });
    }

    [Theory]
    [InlineData("SCHEDULED")]
    [InlineData("ACTIVE")]
    public async Task PolicyMonthlyDoesNotAnnounceActivationUntilItsRewardPeriodExists(string status)
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var now = DateTimeOffset.UtcNow;
            var month = ReferralProgramRules.Month(now); var year = ReferralProgramRules.Year(now);
            var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            var monthly = new ReferralPolicy { Name = "Monthly without annual", PeriodType = ReferralProgramRules.MonthlyTop, Version = 1, Status = status,
                EffectiveFrom = ReferralProgramRules.Range(month, ReferralProgramRules.MonthlyTop).Start, PublishedAt = now,
                ActivatedAt = status == "ACTIVE" ? now : null, ConfigurationJson = JsonSerializer.Serialize(ReferralRewardDefaults.Monthly() with { MinOrderAmount = 123456 }, json) };
            db.Add(monthly); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var service = new ReferralService(f.Repo, ProductProgramConfig());
            for (var i = 0; i < 20 && await service.EnsurePolicyRuntimeAsync(default); i++) db.ChangeTracker.Clear();
            Assert.Empty(await db.Set<Notification>().Where(n => n.TargetId == monthly.Id && n.Type == "REFERRAL_POLICY_ACTIVE").ToArrayAsync());
            Assert.Equal(status, (await db.Set<ReferralPolicy>().AsNoTracking().SingleAsync(p => p.Id == monthly.Id)).Status);
            Assert.Equal("UNPUBLISHED", (await service.ProgramAsync(month, default, ReferralProgramRules.MonthlyTop)).Status);

            db.Add(new ReferralPolicy { Name = "Annual qualification", PeriodType = ReferralProgramRules.AnnualRank, Version = 1, Status = "SCHEDULED", EffectiveFrom = ReferralProgramRules.Range(year, ReferralProgramRules.AnnualRank).Start, PublishedAt = now, ConfigurationJson = JsonSerializer.Serialize(ReferralRewardDefaults.Annual(), json) });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            for (var i = 0; i < 30 && await service.EnsurePolicyRuntimeAsync(default); i++) db.ChangeTracker.Clear();
            var program = await service.ProgramAsync(month, default, ReferralProgramRules.MonthlyTop);
            Assert.NotNull(program.Id); Assert.Equal("PUBLISHED", program.Status); Assert.Equal(123456, program.MinOrderAmount);
            Assert.NotEmpty(await db.Set<Notification>().Where(n => n.TargetId == monthly.Id && n.Type == "REFERRAL_POLICY_ACTIVE").ToArrayAsync());
        });
    }
}
