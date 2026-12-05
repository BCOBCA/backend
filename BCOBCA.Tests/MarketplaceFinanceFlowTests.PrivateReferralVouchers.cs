using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task OwnerBoundAwardsAreNeverCollectableAndOnlyTheirOwnerCanSpendThem()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var other = await AddProductAffiliate(db, "PRIVATE-AWARD-OTHER"); var now = DateTimeOffset.UtcNow;
            var period = new ReferralPeriod { Month = ReferralProgramRules.Month(now), PeriodType = ReferralProgramRules.MonthlyTop, Status = "CLOSED", StartsAt = now.AddDays(-30), EndsAt = now.AddDays(1) };
            var result = new ReferralResult { PeriodId = period.Id, UserId = f.Buyer.Id, Position = 1, SuccessfulReferrals = 1, AchievedAt = now, SnapshotJson = "{}" };
            var inline = new ReferralRewardDto(Guid.Empty, "Owned inline award", 1000, 1, 30, 1, DiscountType: "FIXED", DiscountValue: 1000, IsInline: true, DefinitionId: Guid.NewGuid());
            var grant = new ReferralRewardGrant { PeriodId = period.Id, ResultId = result.Id, UserId = f.Buyer.Id, Type = "MONTHLY_TOP", Status = "ISSUED", IssuedAt = now, ApprovedAt = now, ApprovedByAccountId = f.Admin.Id, RewardJson = System.Text.Json.JsonSerializer.Serialize(new[] { inline }, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)) };
            var award = new Voucher { Code = "PRIVATE-INLINE-AWARD", Description = "Owned award", Status = "ACTIVE", DiscountType = "FIXED", DiscountValue = 1000, MinOrderAmount = 0, MinLevel = 1, RewardOwnerUserId = f.Buyer.Id, StartsAt = now.AddMinutes(-1), ExpiresAt = now.AddDays(30), UsageLimit = 1, PerUserLimit = 1 };
            award.ReferralRewardGrantId = grant.Id; award.RewardUnitIndex = 0;
            var missingOwner = new Voucher { Code = "MISSING-OWNER-AWARD", Description = "Corrupt ownership evidence", Status = "ACTIVE", DiscountType = "FIXED", DiscountValue = 1000, StartsAt = now.AddMinutes(-1), ExpiresAt = now.AddDays(30), ReferralRewardGrantId = grant.Id, RewardUnitIndex = 1, PerUserLimit = 1 };
            var publicOffer = new Voucher { Code = "PUBLIC-OFFER-CONTROL", Status = "ACTIVE", DiscountType = "FIXED", DiscountValue = 100, StartsAt = now.AddMinutes(-1), ExpiresAt = now.AddDays(30), PerUserLimit = 1 };
            db.AddRange(period, result, grant, new Cart { UserId = f.Buyer.Id, CreatedAt = now, UpdatedAt = now }, new Cart { UserId = other.User.Id, CreatedAt = now, UpdatedAt = now },
                award, missingOwner, publicOffer, new UserVoucher { UserId = other.User.Id, VoucherId = missingOwner.Id, Status = "AVAILABLE", ClaimedAt = now },
                new UserVoucher { UserId = f.Buyer.Id, VoucherId = award.Id, Status = "AVAILABLE", ClaimedAt = now },
                new UserVoucher { UserId = other.User.Id, VoucherId = award.Id, Status = "AVAILABLE", ClaimedAt = now });
            await db.SaveChangesAsync();
            var member = new MemberService(f.Repo);
            var waitingResult = new ReferralResult { PeriodId = period.Id, UserId = other.User.Id, Position = 2, SuccessfulReferrals = 1, AchievedAt = now, SnapshotJson = "{}" };
            db.AddRange(waitingResult, new ReferralRewardGrant { PeriodId = period.Id, ResultId = waitingResult.Id, UserId = other.User.Id, Type = "MONTHLY_TOP", Status = "AWAITING_APPROVAL", RewardJson = grant.RewardJson });
            await db.SaveChangesAsync();
            var summary = await new ReferralService(f.Repo, f.Config).ManagementGrantsAsync(f.Admin.Id, new(Month: period.Month), default);
            Assert.Equal(2, summary.Summary.Eligible); Assert.Equal(1, summary.Summary.Pending); Assert.Equal(1, summary.Summary.Issued); Assert.Equal(1000, summary.Summary.TotalValue);
            foreach (var viewer in new Guid?[] { null, f.Buyer.Id, other.User.Id })
            {
                var catalog = await member.VouchersAsync(viewer, new(PageSize: 100), default);
                Assert.DoesNotContain(catalog.Items, v => v.Id == award.Id);
                Assert.DoesNotContain(catalog.Items, v => v.Id == missingOwner.Id);
                Assert.Contains(catalog.Items, v => v.Id == publicOffer.Id);
            }
            Assert.Equal(404, (await Assert.ThrowsAsync<BusinessException>(() => member.ClaimAsync(f.Buyer.Id, award.Id, default))).StatusCode);
            Assert.Equal(404, (await Assert.ThrowsAsync<BusinessException>(() => member.ClaimAsync(other.User.Id, award.Id, default))).StatusCode);
            Assert.Equal(404, (await Assert.ThrowsAsync<BusinessException>(() => member.ClaimAsync(other.User.Id, missingOwner.Id, default))).StatusCode);
            Assert.DoesNotContain((await member.MyVouchersAsync(other.User.Id, new(), default)).Items, v => v.VoucherId == award.Id);
            Assert.DoesNotContain((await member.MyVouchersAsync(other.User.Id, new(), default)).Items, v => v.VoucherId == missingOwner.Id);
            Assert.Equal(award.Id, Assert.Single((await member.MyVouchersAsync(f.Buyer.Id, new(), default)).Items).VoucherId);
            var config = new ConfigurationBuilder().AddConfiguration(f.Config).AddInMemoryCollection(new Dictionary<string, string?> { ["Checkout:ReservationHours"] = "24" }).Build();
            var orders = TestOrders.Create(f.Repo, config, f.Finance);
            await orders.AddAsync(f.Buyer.Id, new(f.Product.Id, f.Variant.Id, 1), default);
            await orders.AddAsync(other.User.Id, new(f.Product.Id, f.Variant.Id, 1), default);
            var ownerPreview = await orders.PreviewAsync(f.Buyer.Id, new(VoucherCodes: [award.Code]), default);
            Assert.Equal(1000, ownerPreview.DiscountAmount);
            await Assert.ThrowsAsync<BusinessException>(() => orders.PreviewAsync(other.User.Id, new(award.Code), default));
            await Assert.ThrowsAsync<BusinessException>(() => orders.PreviewAsync(other.User.Id, new(VoucherCodes: [award.Code]), default));
            await Assert.ThrowsAsync<BusinessException>(() => orders.PreviewAsync(other.User.Id, new(missingOwner.Code), default));
            var otherPreview = await orders.PreviewAsync(other.User.Id, new(VoucherCodes: [], AutoSelectVouchers: true), default);
            Assert.DoesNotContain(otherPreview.Vouchers!, v => v.Id == award.Id);
            var address = await member.SaveAddressAsync(f.Buyer.Id, null, new("Owner", "0901234567", "79", "001", "Owned voucher address", true), default);
            var order = await orders.CheckoutAsync(f.Buyer.Id, "PRIVATE-OWNER-CHECKOUT", new(address.Id, ExpectedTotal: ownerPreview.TotalAmount, ExpectedCartHash: ownerPreview.CartHash, VoucherCodes: [award.Code]), default);
            Assert.Equal(1000, order.DiscountAmount);
            var applied = Assert.Single(await db.VoucherUsages.Where(u => u.VoucherId == award.Id && u.Status == "APPLIED").ToArrayAsync());
            Assert.Equal(f.Buyer.Id, applied.UserId);
            Assert.Equal("USED", (await db.UserVouchers.SingleAsync(v => v.UserId == f.Buyer.Id && v.VoucherId == award.Id)).Status);
        });
    }
}
