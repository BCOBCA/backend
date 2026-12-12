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
    public async Task ProductAffiliateMultiShopOrderKeepsBeneficiariesAndOneBestSponsorPerItemAfterExpiry()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 1000000);
            var a = await AddProductAffiliate(db, "MULTI-SHOP-A"); var b = await AddProductAffiliate(db, "MULTI-SHOP-B");
            var first = await db.Products.SingleAsync(); first.AffiliateV2Enabled = true; first.AffiliateShopRate = .1m;
            var secondOwner = new Account { Email = "second-shop@example.test", Status = 1 };
            var secondShop = new Store { OwnerAccountId = secondOwner.Id, Name = "Second shop", Slug = "second-shop", StoreType = 1, Status = 1 };
            var second = new Product { StoreId = secondShop.Id, BrandId = f.Brand.Id, CategoryId = first.CategoryId,
                Name = "Second product", Slug = "second-product", SKU = "SECOND-SHOP", BasePrice = 100000, Status = 1,
                AffiliateV2Enabled = true, AffiliateShopRate = .12m };
            var all = new AffiliateSponsorship { Name = "All products", Status = "ACTIVE", Scope = "ALL", Rate = .05m, Budget = 100000,
                PerOrderCap = 7500, StartsAt = DateTimeOffset.UtcNow.AddDays(-1), EndsAt = DateTimeOffset.UtcNow.AddDays(1) };
            var targeted = new AffiliateSponsorship { Name = "Best product source", Status = "ACTIVE", Scope = "PRODUCT", Rate = .08m, Budget = 100000,
                PerOrderCap = 6000, StartsAt = all.StartsAt, EndsAt = all.EndsAt };
            db.AddRange(secondOwner, secondShop, second, all, targeted, new AffiliateSponsorshipTarget { SponsorshipId = targeted.Id, ProductId = first.Id });
            await db.SaveChangesAsync(); await f.FundSponsorshipsAsync();
            var links = new AffiliateLinkService(f.Repo, ProductProgramConfig());
            var linkA = await links.CreateAsync(a.User.Id, first.Id, default); var linkB = await links.CreateAsync(b.User.Id, second.Id, default);
            var visit = await links.TrackAsync(linkA.Code, null, null, default); visit = await links.TrackAsync(linkB.Code, visit.Token, null, default);
            var data = await f.Add("MULTI-SHOP-SOURCES", 8, earnings: false);
            var order = await db.Orders.SingleAsync(); order.Subtotal = 200000; order.TotalAmount = 200000;
            (await db.Payments.SingleAsync()).Amount = 200000; (await db.Shipments.SingleAsync()).CollectedCodAmount = 200000;
            db.Add(new SellerOrder { OrderId = order.Id, StoreId = secondShop.Id, BrandId = f.Brand.Id, Status = "DELIVERED", Subtotal = 100000, TotalAmount = 100000 });
            db.Add(new OrderItem { OrderId = order.Id, StoreId = secondShop.Id, BrandId = f.Brand.Id, ProductId = second.Id,
                ProductName = second.Name, SKU = second.SKU, Quantity = 1, UnitPrice = 100000, TotalPrice = 100000 });
            await using (var tx = await f.Repo.BeginTransactionAsync(default))
            {
                await db.SaveChangesAsync();
                await AffiliateProductSources.CaptureAsync(f.Repo, order, await db.OrderItems.ToArrayAsync(), visit.Token, default);
                await db.SaveChangesAsync(); await tx.CommitAsync();
            }
            db.ChangeTracker.Clear();
            var lines = await db.OrderItems.ToArrayAsync();
            Assert.Equal(a.Profile.Id, lines.Single(i => i.ProductId == first.Id).AffiliateProfileIdSnapshot);
            Assert.Equal(b.Profile.Id, lines.Single(i => i.ProductId == second.Id).AffiliateProfileIdSnapshot);
            Assert.Equal(targeted.Id, lines.Single(i => i.ProductId == first.Id).AffiliateSponsorshipIdSnapshot);
            Assert.Equal(6000, lines.Single(i => i.ProductId == first.Id).AffiliatePlatformAmountSnapshot);
            Assert.Equal(all.Id, lines.Single(i => i.ProductId == second.Id).AffiliateSponsorshipIdSnapshot);
            foreach (var sponsor in await db.Set<AffiliateSponsorship>().ToArrayAsync()) sponsor.EndsAt = DateTimeOffset.UtcNow.AddSeconds(-1);
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            Assert.True(await f.Ledger.SettleOneAsync(default)); db.ChangeTracker.Clear();
            var settlements = await db.SellerSettlements.ToArrayAsync(); Assert.Equal(2, settlements.Length);
            Assert.Equal(200000, settlements.Sum(s => s.NetAmount + s.FeeAmount + s.ShopAffiliateAmount));
            Assert.Equal(168000, settlements.Sum(s => s.NetAmount));
            var wallets = await db.AffiliateWallets.ToDictionaryAsync(w => w.AffiliateProfileId);
            Assert.Equal(16000, wallets[a.Profile.Id].AvailableBalance); Assert.Equal(17000, wallets[b.Profile.Id].AvailableBalance);
            Assert.Equal(11000, await db.Set<AffiliateSponsorship>().SumAsync(s => s.SettledAmount));
            Assert.Equal(0, await db.Set<AffiliateSponsorship>().SumAsync(s => s.CommittedAmount));
            Assert.False(await f.Ledger.SettleOneAsync(default));
            Assert.Equal(2, await db.Set<AffiliateBudgetEntry>().CountAsync(e => e.Type == "SETTLE"));
        });
    }

    [Fact]
    public async Task SamePersonEarnsReferralVoucherRightsAndProductCommissionWithoutSharingFunding()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 1000000);
            var (referrals, periodId, beneficiary, _) = await ReferralProgram(db, f);
            await referrals.PublishAsync(f.Admin.Id, periodId, default);
            var period = await db.Set<ReferralPeriod>().SingleAsync(); period.PublishedAt = period.StartsAt;
            db.Add(new AffiliateReferral { ReferrerUserId = beneficiary.Id, ReferredUserId = f.Buyer.Id,
                ReferralCode = beneficiary.ReferralCode, Status = "PENDING", CreatedAt = period.StartsAt.AddDays(-1) });
            var product = await db.Products.SingleAsync(); product.AffiliateV2Enabled = true; product.AffiliateShopRate = .1m;
            db.Add(new AffiliateSponsorship { Name = "Independent funding", Status = "ACTIVE", Rate = .05m, Budget = 10000,
                StartsAt = DateTimeOffset.UtcNow.AddDays(-1), EndsAt = DateTimeOffset.UtcNow.AddDays(1) });
            await db.SaveChangesAsync(); await f.FundSponsorshipsAsync(); db.ChangeTracker.Clear();
            await referrals.ParticipateAsync(beneficiary.Id, null, default);
            var links = new AffiliateLinkService(f.Repo, ProductProgramConfig());
            var link = await links.CreateAsync(beneficiary.Id, product.Id, default);
            var visit = await links.TrackAsync(link.Code, null, null, default);
            var data = await f.Add("DUAL-PROGRAM-RIGHTS", 8, earnings: false);
            await using (var tx = await f.Repo.BeginTransactionAsync(default))
            {
                await AffiliateProductSources.CaptureAsync(f.Repo, await db.Orders.SingleAsync(), await db.OrderItems.ToArrayAsync(), visit.Token, default);
                await db.SaveChangesAsync(); await tx.CommitAsync();
            }
            Assert.True(await f.Ledger.SettleOneAsync(default)); db.ChangeTracker.Clear();
            var transactionCount = await db.Set<AffiliateWalletTransaction>().CountAsync();
            Assert.True(await referrals.QualifyOneAsync(default)); db.ChangeTracker.Clear();
            var me = await referrals.MeAsync(beneficiary.Id, null, default);
            Assert.Equal(1, me.SuccessfulReferrals); Assert.Equal(4000, me.TotalRewardValue);
            var commission = await db.AffiliateCommissions.SingleAsync();
            Assert.Equal(10000, commission.ShopCommissionAmount); Assert.Equal(5000, commission.PlatformCommissionAmount);
            Assert.Equal(.1m, (await db.OrderItems.SingleAsync()).AffiliateShopRateSnapshot); Assert.Equal(15000, (await db.AffiliateWallets.SingleAsync()).AvailableBalance);
            Assert.Equal(transactionCount, await db.Set<AffiliateWalletTransaction>().CountAsync());
            Assert.Empty(await db.Set<ReferralRewardGrant>().ToArrayAsync());
            Assert.Equal(5000, (await db.Set<AffiliateSponsorship>().SingleAsync()).SettledAmount);
        });
    }

    [Theory]
    [InlineData("EXPIRED_SESSION")]
    [InlineData("EXPIRED_VISIT")]
    [InlineData("OTHER_BUYER")]
    [InlineData("SELF_PURCHASE")]
    [InlineData("PROFILE_HELD")]
    public async Task ProductAffiliateInvalidTrackingNeverCreatesAttributionOrBudgetCommit(string reason)
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 1000000);
            var affiliate = await AddProductAffiliate(db, "TRACKING-BOUNDARY");
            var product = await db.Products.SingleAsync(); product.AffiliateV2Enabled = true; product.AffiliateShopRate = .1m;
            db.Add(new AffiliateSponsorship { Name = "Tracking budget", Status = "ACTIVE", Rate = .05m, Budget = 10000,
                StartsAt = DateTimeOffset.UtcNow.AddDays(-1), EndsAt = DateTimeOffset.UtcNow.AddDays(1) });
            await db.SaveChangesAsync(); await f.FundSponsorshipsAsync();
            var links = new AffiliateLinkService(f.Repo, ProductProgramConfig());
            var link = await links.CreateAsync(affiliate.User.Id, product.Id, default);
            await Assert.ThrowsAsync<BusinessException>(() => links.TrackAsync(link.Code, null, affiliate.User.Id, default));
            var visit = await links.TrackAsync(link.Code, null, null, default);
            var data = await f.Add("TRACKING-BOUNDARY", 0, earnings: false);
            var session = await db.Set<AffiliateTrackingSession>().SingleAsync();
            if (reason == "EXPIRED_SESSION") session.ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1);
            if (reason == "EXPIRED_VISIT") (await db.AffiliateVisits.SingleAsync()).ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1);
            if (reason == "OTHER_BUYER") session.UserId = affiliate.User.Id;
            if (reason == "PROFILE_HELD") (await db.AffiliateProfiles.SingleAsync()).Status = "SUSPENDED";
            var order = await db.Orders.SingleAsync(o => o.Id == data.Order.Id);
            if (reason == "SELF_PURCHASE") order.UserId = affiliate.User.Id;
            await db.SaveChangesAsync();
            await using (var tx = await f.Repo.BeginTransactionAsync(default))
            {
                var items = await db.OrderItems.Where(i => i.OrderId == order.Id).ToArrayAsync();
                await AffiliateProductSources.CaptureAsync(f.Repo, order, items, visit.Token, default);
                await db.SaveChangesAsync(); await tx.CommitAsync();
            }
            db.ChangeTracker.Clear();
            var item = await db.OrderItems.SingleAsync();
            Assert.Null(item.AffiliateProfileIdSnapshot); Assert.Equal(0, item.AffiliateCommissionAmountSnapshot);
            Assert.Empty(await db.AffiliateAttributions.ToArrayAsync()); Assert.Empty(await db.Set<AffiliateBudgetEntry>().ToArrayAsync());
            Assert.Equal(0, (await db.Set<AffiliateSponsorship>().SingleAsync()).CommittedAmount);
        });
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ProductAffiliateFullRefundRecoversBothSourcesOnceIncludingPaidWithdrawal(bool settled, bool withdrawn)
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db); await f.Initialize(platformCapital: 1000000);
            var affiliate = await AddProductAffiliate(db, "PRODUCT-FULL-RECOVERY");
            var product = await db.Products.SingleAsync();
            product.AffiliateV2Enabled = true; product.AffiliateShopRate = .1m;
            db.Add(new AffiliateSponsorship { Name = "Recovery funding", Status = "ACTIVE", Rate = .05m,
                Budget = 20000, StartsAt = DateTimeOffset.UtcNow.AddDays(-1), EndsAt = DateTimeOffset.UtcNow.AddDays(1) });
            await db.SaveChangesAsync(); await f.FundSponsorshipsAsync();
            var links = new AffiliateLinkService(f.Repo, ProductProgramConfig());
            var link = await links.CreateAsync(affiliate.User.Id, product.Id, default);
            var visit = await links.TrackAsync(link.Code, null, null, default);
            async Task CaptureAndAccrue(Guid orderId)
            {
                await using var tx = await f.Repo.BeginTransactionAsync(default);
                await AffiliateProductSources.CaptureAsync(f.Repo, await db.Orders.SingleAsync(o => o.Id == orderId),
                    await db.OrderItems.Where(i => i.OrderId == orderId).ToArrayAsync(), visit.Token, default);
                await db.SaveChangesAsync(); await f.Finance.AccrueOrderAsync(orderId, default); await tx.CommitAsync();
                db.ChangeTracker.Clear();
            }
            var data = await f.Add("PRODUCT-FULL-RECOVERY", 0, earnings: false, quantity: 2);
            await CaptureAndAccrue(data.Order.Id);
            if (settled)
            {
                await AgeAffiliateDeliveryAsync(db, data.Order.Id);
                Assert.True(await f.Ledger.SettleOneAsync(default)); db.ChangeTracker.Clear();
            }
            if (withdrawn)
            {
                await new WithdrawalConfigurationService(f.Repo).UpdateAsync(f.Admin.Id, new(0m, 1m, 50000000m, WithdrawalConfiguration.InitialRevision), default);
                db.ChangeTracker.Clear();
                await new UserWalletService(f.Repo, f.Config).TransferAffiliateAsync(affiliate.User.Id, "fund-product-payout", new(15000), default);
                var id = await f.Finance.WithdrawAsync(affiliate.User.Id, "product-full-withdraw", new(15000, "Test bank", "123456789", "AFFILIATE TEST"), default);
                db.ChangeTracker.Clear();
                await f.Finance.SetWithdrawalStatusAsync(f.Admin.Id, id, new("APPROVED"), default); db.ChangeTracker.Clear();
                await f.Finance.SaveWithdrawalProofAsync(f.Admin.Id, id, new("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jp1sAAAAASUVORK5CYII=", "image/png"), default); db.ChangeTracker.Clear();
                await f.Finance.SetWithdrawalStatusAsync(f.Admin.Id, id, new("PAID", "PRODUCT-FULL-BANK"), default); db.ChangeTracker.Clear();
            }
            var input = new ReturnCaseInput("Full refund test", "REFUND_ONLY", [new(data.Item.Id, 2)], [f.ReturnProof()]);
            var refund = settled
                ? await f.Cases.ExceptionAsync(f.Admin.Id, data.Order.Id, "product-full-return", input, default)
                : await f.Cases.RequestAsync(f.Buyer.Id, data.Order.Id, "product-full-return", input, default);
            await f.Cases.DecideAsync(f.Owner.Id, f.Shop.Id, refund, new("ACCEPT", "Verified full refund", []), default);
            for (var repeat = 0; repeat < 2; repeat++)
            {
                await f.SetOriginalRefundStatusAsync(f.Admin.Id, refund, new("COMPLETED", "PRODUCT-FULL-REFUND", false, "Isolated test payment evidence"), default);
                db.ChangeTracker.Clear();
            }
            var commission = await db.AffiliateCommissions.SingleAsync();
            Assert.Equal("REVERSED", commission.Status);
            Assert.Equal(10000, commission.ReversedShopAmount); Assert.Equal(5000, commission.ReversedPlatformAmount);
            var wallet = await db.AffiliateWallets.SingleAsync();
            Assert.Equal(0, wallet.PendingBalance); Assert.Equal(0, wallet.AvailableBalance);
            Assert.Equal(withdrawn ? 15000 : 0, wallet.DebtBalance);
            var sponsor = await db.Set<AffiliateSponsorship>().SingleAsync();
            Assert.Equal(0, sponsor.CommittedAmount); Assert.Equal(0, sponsor.SettledAmount); Assert.Equal(5000, sponsor.ReleasedAmount);
            var allocation = Assert.Single(await db.Set<SettlementRefundAllocation>().ToArrayAsync());
            Assert.Equal(10000, allocation.ShopAffiliateAmount);
            Assert.Equal(allocation.GrossAmount, allocation.NetAmount + allocation.FeeAmount + allocation.ShopAffiliateAmount);
            Assert.Single(await db.Set<AffiliateBudgetEntry>().Where(e => e.Type == (settled ? "REVERSAL" : "RELEASE")).ToArrayAsync());
            Assert.False(await f.Finance.ReleaseOneCommissionAsync(default));
            Assert.False(await AffiliateSponsorshipBudget.ReleaseCancelledOneAsync(f.Repo, default));
            if (withdrawn)
            {
                var next = await f.Add("PRODUCT-DEBT-OFFSET", 0, earnings: false);
                await CaptureAndAccrue(next.Order.Id); await AgeAffiliateDeliveryAsync(db, next.Order.Id);
                Assert.True(await f.Ledger.SettleOneAsync(default)); db.ChangeTracker.Clear();
                wallet = await db.AffiliateWallets.SingleAsync();
                Assert.Equal(0, wallet.DebtBalance); Assert.Equal(0, wallet.AvailableBalance);
                Assert.Equal(-15000, Assert.Single(await db.Set<AffiliateWalletTransaction>().Where(t => t.Type == "RECOVERY_DEBIT").ToArrayAsync()).Amount);
                Assert.False(await f.Ledger.SettleOneAsync(default));
            }
        });
    }
}
