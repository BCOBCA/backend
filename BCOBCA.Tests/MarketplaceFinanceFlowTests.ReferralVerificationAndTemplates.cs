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
    public async Task AnnualReferralWaitsForActualEmailVerificationAndUsesThatLastEligibilityTime()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var (service, _, _) = await NewReferralYearAsync(db, f, verifyBuyer: false);
            var owner = await AddProductAffiliate(db, "VERIFICATION-REQUIRED");
            db.Add(new AffiliateReferral { ReferrerUserId = owner.User.Id, ReferredUserId = f.Buyer.Id, ReferralCode = owner.User.ReferralCode, Status = "PENDING" });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            await f.Add("EMAIL-VERIFICATION-LAST-CONDITION", 7, earnings: false);
            Assert.False(await service.QualifyOneAsync(default));
            (await db.Accounts.SingleAsync(a => a.Id == f.BuyerAccount.Id)).EmailVerified = true;
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            Assert.False(await service.QualifyOneAsync(default));
            var verifiedAt = DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            db.Add(new AccountActionToken { AccountId = f.BuyerAccount.Id, Action = "VERIFY_EMAIL", TokenHash = Guid.NewGuid().ToString("N"), CreatedAt = verifiedAt.AddMinutes(-1), ExpiresAt = verifiedAt.AddMinutes(30), UsedAt = verifiedAt });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            Assert.True(await service.QualifyOneAsync(default)); db.ChangeTracker.Clear();
            Assert.Equal(verifiedAt, (await db.AffiliateReferrals.SingleAsync()).QualifiedAt);
            Assert.False(await service.QualifyOneAsync(default));
        });
    }

    [Fact]
    public async Task PrivateReferralTemplateCrudIsAdminScopedAndPublishedBundlePreservesAmountsAndTargets()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 100000000);
            var service = new ReferralService(f.Repo, ProductProgramConfig());
            var input = new ReferralRewardTemplateRequest("PRIVATE-CUSTOM-20", "Voucher riêng", "FIXED", 20000, 100000, [new(ProductId: f.Product.Id)], MinLevel: 2);
            await Assert.ThrowsAsync<BusinessException>(() => service.SaveRewardTemplateAsync(f.Owner.Id, null, input, default));
            var template = await service.SaveRewardTemplateAsync(f.Admin.Id, null, input, default);
            Assert.True(template.IsPrivate); Assert.Single(template.Targets!);
            await Assert.ThrowsAsync<BusinessException>(() => service.RewardTemplatesAsync(f.Owner.Id, default));
            var yearId = await service.CreatePeriodAsync(f.Admin.Id, ReferralProgramRules.Year(DateTimeOffset.UtcNow), default, "ANNUAL_RANK");
            db.ChangeTracker.Clear(); var year = await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == yearId);
            var config = JsonSerializer.Deserialize<ReferralConfigurationDto>(year.ConfigurationJson, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            var first = config.Ranks[0]; var bundle = first.Rewards!.Select((r,index) => index == 0 ? r with { VoucherId = template.Id } : r).ToArray();
            var ranks = config.Ranks.Select(r => r.Rank == first.Rank ? r with { Rewards = bundle } : r).ToArray();
            await service.ConfigureAsync(f.Admin.Id, yearId, new(year.Revision,0,0,0,ranks,[]), default); await service.PublishAsync(f.Admin.Id, yearId, default);
            var changed = await service.SaveRewardTemplateAsync(f.Admin.Id, template.Id, input with { DiscountValue = 25000, MinOrderAmount = 150000, Targets = [new(CategoryId: f.Product.CategoryId)], ExpectedUpdatedAt = template.UpdatedAt }, default);
            Assert.Equal(25000, changed.Value);
            await Assert.ThrowsAsync<BusinessException>(() => service.SaveRewardTemplateAsync(f.Admin.Id, template.Id, input with { ExpectedUpdatedAt = template.UpdatedAt }, default));
            var owner = await AddProductAffiliate(db, "PRIVATE-BUNDLE-OWNER");
            var previousYear = (int.Parse(ReferralProgramRules.Year(DateTimeOffset.UtcNow)) - 1).ToString(); var range = ReferralProgramRules.Range(previousYear, "ANNUAL_RANK");
            year = await db.Set<ReferralPeriod>().SingleAsync(p => p.Id == yearId); year.Month = previousYear; year.StartsAt = range.Start; year.EndsAt = range.End; year.PublishedAt = range.Start;
            for (var i = 0; i < 10; i++)
            {
                var account = new Account { Email = "private-bundle-buyer-"+i+"@example.test", Status = 1 }; var user = new User { AccountId = account.Id, ReferralCode = "PRIVATE-BUYER-"+i };
                db.AddRange(account,user,new AffiliateReferral { ReferrerUserId = owner.User.Id, ReferredUserId = user.Id, ReferralCode = owner.User.ReferralCode, Status = "QUALIFIED", QualifiedPeriodId = yearId, QualifiedAt = range.Start.AddDays(20) });
            }
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            await service.CloseAsync(f.Admin.Id, yearId, default); await ApproveFrozenAwardsForTest(service, f.Admin.Id); Assert.True(await service.IssueOneAsync(default)); db.ChangeTracker.Clear();
            var units = await db.Vouchers.Where(v => v.ReferralRewardGrantId != null && v.RewardTemplateId == template.Id).ToArrayAsync();
            Assert.Equal(2, units.Length); Assert.All(units, unit => { Assert.Equal(20000, unit.DiscountValue); Assert.Equal(40000, unit.MinOrderAmount); Assert.Equal(2, unit.MinLevel); Assert.Equal(owner.User.Id, unit.RewardOwnerUserId); });
            var ids = units.Select(v => v.Id).ToArray(); var targets = await db.Set<VoucherTarget>().Where(t => ids.Contains(t.VoucherId)).ToArrayAsync();
            Assert.Equal(2, targets.Length); Assert.All(targets, target => { Assert.Equal(f.Product.Id, target.ProductId); Assert.Null(target.CategoryId); });
            Assert.DoesNotContain((await new MemberService(f.Repo).VouchersAsync(f.Buyer.Id,new(),default)).Items, voucher => voucher.Id == template.Id);
            await Assert.ThrowsAsync<BusinessException>(() => new MemberService(f.Repo).ClaimAsync(f.Buyer.Id, template.Id, default));
        });
    }
}
