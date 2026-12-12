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
    public async Task GuestsBrowseOnlyEligibleAffiliateProductsWithoutPersonalSelectionsOrWrites()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var original = await db.Products.SingleAsync(); original.Name = "Alpha";
            var other = new Product { Name = "Zulu", Slug = "guest-affiliate-zulu", SKU = "GUEST-ZULU", StoreId = f.Shop.Id, BrandId = f.Brand.Id, CategoryId = original.CategoryId, BasePrice = 200000, Status = 1 };
            var disabled = new Product { Name = "Disabled", Slug = "guest-affiliate-disabled", SKU = "GUEST-DISABLED", StoreId = f.Shop.Id, BrandId = f.Brand.Id, CategoryId = original.CategoryId, BasePrice = 1000, Status = 1 };
            db.AddRange(other, disabled, new ProductVariant { ProductId = other.Id, SKU = "GUEST-ZULU-V", VariantName = "Default", Price = 200000, StockQuantity = 5, IsActive = true });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var management = new AffiliateManagementService(f.Repo);
            await management.EnrollAsync(f.Owner.Id, f.Product.Id, new(true, .1m, 0), default);
            await management.EnrollAsync(f.Owner.Id, other.Id, new(true, .05m, 0), default);
            var affiliate = await AddProductAffiliate(db, "GUEST-CATALOG-OWNER");
            await new AffiliateSelectionService(f.Repo).SetAsync(affiliate.User.Id, f.Product.Id, true, default);
            var service = new AffiliateCatalogService(f.Repo, new ConfigurationBuilder().Build());
            var first = await service.ProductsAsync(null, new(Program: "v2", Sort: "price-asc", PageSize: 1), default);
            var second = await service.ProductsAsync(null, new(Program: "v2", Sort: "price-asc", Page: 2, PageSize: 1), default);
            Assert.Equal(2, first.TotalItems); Assert.Equal(f.Product.Id, Assert.Single(first.Items).Id);
            Assert.False(first.Items[0].IsAdded); Assert.Equal(.1m, first.Items[0].CommissionRate); Assert.Equal(10000m, first.Items[0].EstimatedCommission);
            Assert.Equal(other.Id, Assert.Single(second.Items).Id); Assert.False(second.Items[0].IsAdded);
            var filtered = await service.ProductsAsync(null, new(Program: "v2", Search: "Zulu", CategoryId: original.CategoryId), default);
            Assert.Equal(other.Id, Assert.Single(filtered.Items).Id);
            Assert.Empty((await service.ProductsAsync(null, new(Program: "v2", Search: "Disabled"), default)).Items);
            var member = await service.ProductsAsync(affiliate.User.Id, new(Program: "v2"), default);
            Assert.True(member.Items.Single(product => product.Id == f.Product.Id).IsAdded);
            Assert.Equal(1, await db.Set<AffiliateSelection>().CountAsync()); Assert.Empty(await db.Set<AffiliateCommission>().ToArrayAsync());
            var held = await db.Products.SingleAsync(p => p.Id == f.Product.Id); held.AffiliateSuspended = true;
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            Assert.Empty((await service.ProductsAsync(null, new(Program: "v2", Search: "Alpha"), default)).Items);
        });
    }

    [Fact]
    public async Task SellerAffiliateProductSortingRunsBeforePaginationAndRetainsStoreOwnership()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var original = await db.Products.SingleAsync(); original.Name = "Bravo";
            db.AddRange(new Product { Name = "Alpha", Slug = "affiliate-alpha", SKU = "AFF-ALPHA", StoreId = f.Shop.Id, BrandId = f.Brand.Id, CategoryId = original.CategoryId, BasePrice = 10000, Status = 1 },
                new Product { Name = "Zulu", Slug = "affiliate-zulu", SKU = "AFF-ZULU", StoreId = f.Shop.Id, BrandId = f.Brand.Id, CategoryId = original.CategoryId, BasePrice = 20000, Status = 1 });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var service = new AffiliateManagementService(f.Repo);
            var first = await service.ProductsAsync(f.Owner.Id, new(StoreId: f.Shop.Id, Sort: "name", PageSize: 1), false, default);
            var second = await service.ProductsAsync(f.Owner.Id, new(StoreId: f.Shop.Id, Sort: "name", Page: 2, PageSize: 1), false, default);
            var cheapest = await service.ProductsAsync(f.Owner.Id, new(StoreId: f.Shop.Id, Sort: "price-asc", PageSize: 1), false, default);
            var expensive = await service.ProductsAsync(f.Owner.Id, new(StoreId: f.Shop.Id, Sort: "price-desc", PageSize: 1), false, default);
            Assert.Equal(3, first.TotalItems); Assert.Equal("Alpha", Assert.Single(first.Items).Name);
            Assert.Equal("Bravo", Assert.Single(second.Items).Name); Assert.Equal("Alpha", Assert.Single(cheapest.Items).Name); Assert.Equal("Bravo", Assert.Single(expensive.Items).Name);
            Assert.Equal(404, (await Assert.ThrowsAsync<BusinessException>(() => service.ProductsAsync(f.BuyerAccount.Id, new(StoreId: f.Shop.Id, Sort: "name"), false, default))).StatusCode);
        });
    }

    [Fact]
    public async Task AffiliateManagementTargetPickersTranslateAllScopesSearchAndPaginationInPostgres()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var product = await db.Products.SingleAsync(); product.AffiliateSuspended = true; product.AffiliateSuspensionReason = "Product review"; product.AffiliateRevision = 3;
            var shop = await db.Set<Store>().SingleAsync(); shop.AffiliateSuspended = true; shop.AffiliateSuspensionReason = "Shop review"; shop.AffiliateRevision = 7;
            var category = await db.Categories.SingleAsync(c => c.Id == product.CategoryId); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var service = new AffiliateManagementService(f.Repo);
            foreach (var target in new[] { (Scope: "PRODUCT", Id: product.Id, Name: product.Name, Revision: 3), (Scope: "STORE", Id: shop.Id, Name: shop.Name, Revision: 7), (Scope: "CATEGORY", Id: category.Id, Name: category.Name, Revision: 0) })
            {
                var result = await service.TargetsAsync(f.Admin.Id, target.Scope, new(PageSize: 1, Search: target.Name.ToUpperInvariant()), default);
                var item = Assert.Single(result.Items); Assert.Equal(target.Id, item.Id); Assert.Equal(target.Revision, item.Revision);
                Assert.Equal(target.Scope != "CATEGORY", item.Suspended); Assert.Equal(1, result.TotalItems);
                var empty = await service.TargetsAsync(f.Admin.Id, target.Scope, new(Search: "does-not-match-any-target"), default);
                Assert.Empty(empty.Items); Assert.Equal(0, empty.TotalItems);
                var next = await service.TargetsAsync(f.Admin.Id, target.Scope, new(Page: 2, PageSize: 1, Search: target.Name), default);
                Assert.Empty(next.Items); Assert.Equal(1, next.TotalItems);
            }
            Assert.Equal(403, (await Assert.ThrowsAsync<BusinessException>(() => service.TargetsAsync(f.Owner.Id, "STORE", new(), default))).StatusCode);
        });
    }
    [Theory]
    [InlineData("PROFILE")]
    [InlineData("ACCOUNT")]
    public async Task ProductAffiliateReviewHoldBlocksBothWalletsAndOptOutDoesNotEraseAccruedRights(string hold)
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var affiliate = await AddProductAffiliate(db, "PRODUCT-HOLD");
            var product = await db.Products.SingleAsync(); product.AffiliateV2Enabled = true; product.AffiliateShopRate = .1m; await db.SaveChangesAsync();
            var links = new AffiliateLinkService(f.Repo, ProductProgramConfig()); var link = await links.CreateAsync(affiliate.User.Id, product.Id, default); var visit = await links.TrackAsync(link.Code, null, null, default);
            var data = await f.Add("PRODUCT-HOLD", 8, earnings: false);
            await using (var tx = await f.Repo.BeginTransactionAsync(default))
            {
                await AffiliateProductSources.CaptureAsync(f.Repo, await db.Orders.SingleAsync(), await db.OrderItems.ToArrayAsync(), visit.Token, default);
                await db.SaveChangesAsync(); await f.Finance.AccrueOrderAsync(data.Order.Id, default); await tx.CommitAsync();
            }
            if (hold == "PROFILE") (await db.Set<AffiliateProfile>().SingleAsync()).Status = "REVIEW";
            else (await db.Accounts.SingleAsync(a => a.Id == affiliate.User.AccountId)).Status = 0;
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            Assert.False(await f.Ledger.SettleOneAsync(default)); Assert.Empty(await db.Set<ShopLedgerEntry>().Where(e => e.Type == "SETTLEMENT_CREDIT").ToArrayAsync());
            Assert.Equal(0, (await db.Set<AffiliateWallet>().SingleAsync()).AvailableBalance);
            Assert.Equal(10000, (await db.Set<AffiliateWallet>().SingleAsync()).PendingBalance);
            (await db.Set<AffiliateProfile>().SingleAsync()).Status = "ACTIVE";
            (await db.Accounts.SingleAsync(a => a.Id == affiliate.User.AccountId)).Status = 1;
            (await db.Products.SingleAsync()).AffiliateV2Enabled = false;
            (await db.Set<Store>().SingleAsync()).AffiliateSuspended = true;
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            Assert.True(await f.Ledger.SettleOneAsync(default));
            Assert.Equal(10000, (await db.Set<AffiliateWallet>().SingleAsync()).AvailableBalance);
            Assert.Equal(85000, (await f.Wallet.WalletAsync(f.Owner.Id, f.Shop.Id, new(), default)).Summary.AvailableBalance);
        });
    }

    [Fact]
    public async Task ProductProgramCatalogAndSelectionsWorkWithoutActivationConfiguration()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var affiliate = await AddProductAffiliate(db, "PRODUCT-OFF"); var off = new ConfigurationBuilder().Build();
            var management = new AffiliateManagementService(f.Repo);
            await management.EnrollAsync(f.Owner.Id, f.Product.Id, new(true, .1m, 0), default);
            var catalog = new AffiliateCatalogService(f.Repo, off);
            Assert.Equal(f.Product.Id, Assert.Single((await catalog.ProductsAsync(affiliate.User.Id, new(Program: "v2"), default)).Items).Id);
            var selections = new AffiliateSelectionService(f.Repo, off);
            Assert.Empty((await selections.ListAsync(affiliate.User.Id, new(), default)).Items);
            await selections.SetAsync(affiliate.User.Id, f.Product.Id, true, default);
            Assert.Equal(f.Product.Id, Assert.Single((await selections.ListAsync(affiliate.User.Id, new(), default)).Items).Id);
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { ["App:PublicUrl"] = "https://example.test" }).Build();
            var links = new AffiliateLinkService(f.Repo, config);
            var link = await links.CreateAsync(affiliate.User.Id, f.Product.Id, default);
            Assert.DoesNotContain("&ref=", link.Url);
            Assert.False(string.IsNullOrWhiteSpace((await links.TrackAsync(link.Code, null, null, default)).Token));
        });
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProductAffiliatePartialRefundReversesEachFundingSourceBeforeOrAfterSettlement(bool beforeSettlement)
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 1000000);
            var affiliate = await AddProductAffiliate(db, "PRODUCT-PARTIAL");
            var product = await db.Products.SingleAsync(); product.AffiliateV2Enabled = true; product.AffiliateShopRate = .1m;
            db.Add(new AffiliateSponsorship { Name = "Partial funding", Status = "ACTIVE", Rate = .05m, Budget = 10000, StartsAt = DateTimeOffset.UtcNow.AddDays(-1), EndsAt = DateTimeOffset.UtcNow.AddDays(1) }); await db.SaveChangesAsync(); await f.FundSponsorshipsAsync();
            var links = new AffiliateLinkService(f.Repo, ProductProgramConfig()); var link = await links.CreateAsync(affiliate.User.Id, product.Id, default); var visit = await links.TrackAsync(link.Code, null, null, default);
            var data = await f.Add("PRODUCT-PARTIAL", 0, earnings: false, quantity: 2);
            await using (var tx = await f.Repo.BeginTransactionAsync(default))
            {
                await AffiliateProductSources.CaptureAsync(f.Repo, await db.Orders.SingleAsync(), await db.OrderItems.ToArrayAsync(), visit.Token, default);
                await db.SaveChangesAsync(); await f.Finance.AccrueOrderAsync(data.Order.Id, default); await tx.CommitAsync();
            }
            db.ChangeTracker.Clear();
            if (!beforeSettlement) { await AgeAffiliateDeliveryAsync(db, data.Order.Id); Assert.True(await f.Ledger.SettleOneAsync(default)); db.ChangeTracker.Clear(); }
            var request = new ReturnCaseInput("Hoàn một phần hàng lỗi", "REFUND_ONLY", [new(data.Item.Id, 1)], [f.ReturnProof()]);
            var refundId = beforeSettlement ? await f.Cases.RequestAsync(f.Buyer.Id, data.Order.Id, "product-half", request, default)
                : await f.Cases.ExceptionAsync(f.Admin.Id, data.Order.Id, "product-half", request, default);
            await f.Cases.DecideAsync(f.Owner.Id, f.Shop.Id, refundId, new("ACCEPT", "Đồng ý hoàn phần hàng lỗi", []), default);
            await f.SetOriginalRefundStatusAsync(f.Admin.Id, refundId, new("COMPLETED", "PRODUCT-PARTIAL-BANK", false, "Đã đối chiếu khoản hoàn trong kiểm thử"), default); db.ChangeTracker.Clear();
            if (beforeSettlement) { await AgeAffiliateDeliveryAsync(db, data.Order.Id); Assert.True(await f.Ledger.SettleOneAsync(default)); db.ChangeTracker.Clear(); }
            var commission = await db.Set<AffiliateCommission>().SingleAsync(); Assert.Equal(5000, commission.ReversedShopAmount); Assert.Equal(2500, commission.ReversedPlatformAmount);
            var allocation = await db.Set<SettlementRefundAllocation>().SingleAsync();
            Assert.Equal(5000, allocation.ShopAffiliateAmount);
            Assert.Equal(allocation.GrossAmount, allocation.FeeAmount + allocation.NetAmount + allocation.ShopAffiliateAmount);
            Assert.Equal(7500, (await db.Set<AffiliateWallet>().SingleAsync()).AvailableBalance);
            Assert.Equal(42500, (await f.Wallet.WalletAsync(f.Owner.Id, f.Shop.Id, new(), default)).Summary.AvailableBalance);
            var sponsor = await db.Set<AffiliateSponsorship>().SingleAsync(); Assert.Equal(0, sponsor.CommittedAmount); Assert.Equal(2500, sponsor.SettledAmount); Assert.Equal(2500, sponsor.ReleasedAmount);
            var today = CommerceRules.VietnamDate(DateTimeOffset.UtcNow); Assert.Equal(2500, (await f.Reports.InsightsAsync(f.Admin.Id, new(today, today), default)).Performance.AffiliateCost);
            await f.SetOriginalRefundStatusAsync(f.Admin.Id, refundId, new("COMPLETED", "PRODUCT-PARTIAL-BANK", false, "Đã đối chiếu khoản hoàn trong kiểm thử"), default);
            Assert.Equal(1, await db.Set<AffiliateBudgetEntry>().CountAsync(e => e.Type == (beforeSettlement ? "RELEASE" : "REVERSAL")));
        });
    }
    [Fact]
    public async Task ConcurrentProductFundingNeverOvercommitsAndCancellationReleasesOnce()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 1000000);
            var affiliate = await AddProductAffiliate(db, "PRODUCT-BUDGET");
            var product = await db.Products.SingleAsync(); product.AffiliateV2Enabled = true; product.AffiliateShopRate = .1m;
            var sponsor = new AffiliateSponsorship { Name = "Limited budget", Status = "ACTIVE", Rate = .05m, Budget = 5000, StartsAt = DateTimeOffset.UtcNow.AddDays(-1), EndsAt = DateTimeOffset.UtcNow.AddDays(1) };
            db.Add(sponsor); await db.SaveChangesAsync(); await f.FundSponsorshipsAsync();
            var links = new AffiliateLinkService(f.Repo, ProductProgramConfig()); var link = await links.CreateAsync(affiliate.User.Id, product.Id, default); var visit = await links.TrackAsync(link.Code, null, null, default);
            var ids = new List<Guid>();
            for (var n = 0; n < 2; n++)
            {
                var order = new Order { UserId = f.Buyer.Id, OrderCode = "BUDGET-" + n, IdempotencyKey = "BUDGET-" + n, Status = "PENDING", PaymentStatus = "UNPAID" };
                db.AddRange(order, new OrderItem { OrderId = order.Id, ProductId = product.Id, StoreId = f.Shop.Id, BrandId = f.Brand.Id, Quantity = 1, UnitPrice = 100000, TotalPrice = 100000 }); ids.Add(order.Id);
            }
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            async Task Capture(Guid id)
            {
                await using var other = new ApplicationDbContext(options); var separate = new BCOBCA.DAL.Repositories.CommerceStore(other);
                try
                {
                    await using var tx = await separate.BeginTransactionAsync(default);
                    await AffiliateProductSources.CaptureAsync(separate, await other.Orders.SingleAsync(o => o.Id == id), await other.OrderItems.Where(i => i.OrderId == id).ToArrayAsync(), visit.Token, default);
                    await separate.SaveChangesAsync(); await tx.CommitAsync();
                }
                catch (Exception error) when (DatabaseConflicts.IsConcurrency(error)) { }
            }
            await Task.WhenAll(ids.Select(Capture)); db.ChangeTracker.Clear();
            sponsor = await db.Set<AffiliateSponsorship>().SingleAsync(); Assert.Equal(5000, sponsor.CommittedAmount);
            Assert.Single(await db.OrderItems.Where(i => i.AffiliatePlatformAmountSnapshot > 0).ToArrayAsync());
            var fundedId = await db.OrderItems.Where(i => i.AffiliatePlatformAmountSnapshot > 0).Select(i => i.OrderId).SingleAsync();
            (await db.Orders.SingleAsync(o => o.Id == fundedId)).Status = "CANCELLED"; await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            Assert.True(await AffiliateSponsorshipBudget.ReleaseCancelledOneAsync(f.Repo, default)); db.ChangeTracker.Clear();
            Assert.False(await AffiliateSponsorshipBudget.ReleaseCancelledOneAsync(f.Repo, default));
            sponsor = await db.Set<AffiliateSponsorship>().SingleAsync(); Assert.Equal(0, sponsor.CommittedAmount); Assert.Equal(5000, sponsor.ReleasedAmount);
        });
    }
    private static IConfiguration ProductProgramConfig() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Affiliate:V2:EffectiveAt"] = "2026-01-01T00:00:00Z", ["App:PublicUrl"] = "https://bca.example.test", ["Membership:SpendPerPoint"] = "10000"
    }).Build();

    private static async Task<(User User, AffiliateProfile Profile, AffiliateWallet Wallet)> AddProductAffiliate(ApplicationDbContext db, string code)
    {
        var account = new Account { Email = code + "@example.test", Status = 1 };
        var user = new User { AccountId = account.Id, ReferralCode = code, FullName = "Cộng tác " + code };
        var profile = new AffiliateProfile { UserId = user.Id, AffiliateCode = code, Status = "ACTIVE", JoinedAt = DateTimeOffset.UtcNow };
        var wallet = new AffiliateWallet { AffiliateProfileId = profile.Id, Currency = "VND", UpdatedAt = DateTimeOffset.UtcNow };
        db.AddRange(account, user, profile, wallet); await db.SaveChangesAsync(); return (user, profile, wallet);
    }

    [Fact]
    public async Task ProductProgramSelectionsAreIdempotentAndRatesNeverUseReferralRank()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var affiliate = await AddProductAffiliate(db, "PRODUCT-V2-A");
            var management = new AffiliateManagementService(f.Repo);
            await Assert.ThrowsAsync<BusinessException>(() => management.EnrollAsync(affiliate.User.AccountId, f.Product.Id, new(true, .1m, 0), default));
            await Assert.ThrowsAsync<BusinessException>(() => management.EnrollAsync(f.Owner.Id, f.Product.Id, new(true, .1501m, 0), default));
            await management.EnrollAsync(f.Owner.Id, f.Product.Id, new(true, .1m, 0), default);
            var selections = new AffiliateSelectionService(f.Repo);
            await selections.SetAsync(affiliate.User.Id, f.Product.Id, true, default);
            await selections.SetAsync(affiliate.User.Id, f.Product.Id, true, default);
            Assert.Single(await db.Set<AffiliateSelection>().ToArrayAsync());
            var catalog = new AffiliateCatalogService(f.Repo, ProductProgramConfig());
            var product = Assert.Single((await catalog.ProductsAsync(affiliate.User.Id, new(), default)).Items);
            Assert.Equal(.1m, product.CommissionRate); Assert.Equal(10000m, product.EstimatedCommission); Assert.True(product.IsAdded);
            await management.EnrollAsync(f.Owner.Id, f.Product.Id, new(false, .1m, 1), default);
            Assert.Empty((await catalog.ProductsAsync(affiliate.User.Id, new(), default)).Items);
            Assert.Equal("STOPPED", Assert.Single((await selections.ListAsync(affiliate.User.Id, new(), default)).Items).AffiliateStatus);
            await selections.SetAsync(affiliate.User.Id, f.Product.Id, false, default);
            Assert.Empty((await selections.ListAsync(affiliate.User.Id, new(), default)).Items);
            db.RemoveRange(await db.Set<AffiliateRank>().ToArrayAsync()); await db.SaveChangesAsync();
            var wallet = await new MemberService(f.Repo, ProductProgramConfig()).AffiliateAsync(affiliate.User.Id, default);
            Assert.Null(wallet.RankInfo); Assert.Equal(0, wallet.AvailableBalance);
        });
    }

    [Fact]
    public async Task ProductLastClickKeepsDifferentProductsAndReferrerIsNotAFallback()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var a = await AddProductAffiliate(db, "PRODUCT-V2-A"); var b = await AddProductAffiliate(db, "PRODUCT-V2-B");
            var product = await db.Products.SingleAsync(); product.AffiliateV2Enabled = true; product.AffiliateShopRate = .1m;
            var second = new Product { StoreId = f.Shop.Id, BrandId = f.Brand.Id, CategoryId = product.CategoryId, Name = "Second", SKU = "SECOND", Slug = "second", Status = 1, BasePrice = 100000, AffiliateV2Enabled = true, AffiliateShopRate = .12m };
            db.Add(second); (await db.Users.SingleAsync(u => u.Id == f.Buyer.Id)).ReferredByUserId = a.User.Id; await db.SaveChangesAsync();
            var links = new AffiliateLinkService(f.Repo, ProductProgramConfig());
            var linkA = await links.CreateAsync(a.User.Id, product.Id, default); var linkB = await links.CreateAsync(b.User.Id, second.Id, default);
            Assert.DoesNotContain("ref=", linkA.Url);
            var sessionA = await links.TrackAsync(linkA.Code, null, null, default);
            var sessionB = await links.TrackAsync(linkB.Code, sessionA.Token, null, default);
            Assert.Equal(sessionA.Token, sessionB.Token);
            Assert.Equal(2, await db.Set<AffiliateVisit>().CountAsync(v => v.ExpiresAt > DateTimeOffset.UtcNow));
            var order = new Order { UserId = f.Buyer.Id, OrderCode = "PRODUCT-SOURCES", IdempotencyKey = "PRODUCT-SOURCES", Status = "PENDING", PaymentStatus = "UNPAID" };
            var lineA = new OrderItem { OrderId = order.Id, ProductId = product.Id, StoreId = f.Shop.Id, BrandId = f.Brand.Id, Quantity = 1, TotalPrice = 100000 };
            var lineB = new OrderItem { OrderId = order.Id, ProductId = second.Id, StoreId = f.Shop.Id, BrandId = f.Brand.Id, Quantity = 1, TotalPrice = 100000 };
            await using (var tx = await f.Repo.BeginTransactionAsync(default))
            {
                db.AddRange(order, lineA, lineB); await AffiliateProductSources.CaptureAsync(f.Repo, order, [lineA, lineB], sessionB.Token, default);
                await db.SaveChangesAsync(); await tx.CommitAsync();
            }
            Assert.Equal(a.Profile.Id, lineA.AffiliateProfileIdSnapshot); Assert.Equal(b.Profile.Id, lineB.AffiliateProfileIdSnapshot);
            Assert.Equal(2, await db.Set<AffiliateAttribution>().CountAsync(x => x.OrderId == order.Id));
            var management = new AffiliateManagementService(f.Repo);
            var ownerOrders = await management.UserOrdersAsync(a.User.Id, new(Search: "product-sources", Status: "AWAITING_PAYMENT"), default);
            Assert.Equal(product.Id, Assert.Single(ownerOrders.Items).ProductId);
            var sellerOrders = await management.OrdersAsync(f.Owner.Id, new(StoreId: f.Shop.Id, PageSize: 1, Status: "AWAITING_PAYMENT"), false, default);
            Assert.Single(sellerOrders.Items); Assert.Equal(2, sellerOrders.TotalItems);
            var adminOrders = await management.OrdersAsync(f.Admin.Id, new(Search: "product-sources"), true, default);
            Assert.Equal(2, adminOrders.TotalItems);
            var noSource = new Order { UserId = f.Buyer.Id, OrderCode = "NO-SOURCE", IdempotencyKey = "NO-SOURCE", Status = "PENDING", PaymentStatus = "UNPAID" };
            var noSourceLine = new OrderItem { OrderId = noSource.Id, ProductId = product.Id, StoreId = f.Shop.Id, BrandId = f.Brand.Id, Quantity = 1, TotalPrice = 100000 };
            await using (var tx = await f.Repo.BeginTransactionAsync(default))
            {
                db.AddRange(noSource, noSourceLine); await AffiliateProductSources.CaptureAsync(f.Repo, noSource, [noSourceLine], null, default);
                await db.SaveChangesAsync(); await tx.CommitAsync();
            }
            Assert.Null(noSourceLine.AffiliateProfileIdSnapshot); Assert.Equal(0, noSourceLine.AffiliateCommissionAmountSnapshot);
        });
    }

    [Theory]
    [InlineData("COD")]
    [InlineData("ONLINE")]
    public async Task ProductProgramFreezesFundingAndSettlesShopAndAffiliateAtomically(string paymentMethod)
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 1000000);
            var affiliate = await AddProductAffiliate(db, "PRODUCT-SETTLEMENT");
            var product = await db.Products.SingleAsync(); product.AffiliateV2Enabled = true; product.AffiliateShopRate = .1m;
            var sponsor = new AffiliateSponsorship { Name = "Funding", Rate = .05m, Budget = 100000, StartsAt = DateTimeOffset.UtcNow.AddDays(-1), EndsAt = DateTimeOffset.UtcNow.AddDays(1), Status = "ACTIVE" };
            db.Add(sponsor); await db.SaveChangesAsync(); await f.FundSponsorshipsAsync();
            var links = new AffiliateLinkService(f.Repo, ProductProgramConfig()); var link = await links.CreateAsync(affiliate.User.Id, product.Id, default);
            var visit = await links.TrackAsync(link.Code, null, null, default);
            var data = await f.Add("PRODUCT-BALANCED", 8, paymentMethod, earnings: false);
            var order = await db.Orders.SingleAsync(); order.Subtotal = 1000000; order.DiscountAmount = 150000; order.TotalAmount = 850000;
            var payment = await db.Payments.SingleAsync(); payment.Amount = 850000;
            var shipment = await db.Shipments.SingleAsync(); shipment.CollectedCodAmount = paymentMethod == "COD" ? 850000 : 0;
            var seller = await db.SellerOrders.SingleAsync(); seller.Subtotal = 1000000; seller.DiscountAmount = 150000; seller.TotalAmount = 850000; seller.PlatformVoucherSubsidy = 50000;
            var item = await db.OrderItems.SingleAsync(); item.UnitPrice = 1000000; item.DiscountAmount = 150000; item.TotalPrice = 850000; item.PlatformVoucherSubsidy = 50000;
            await using (var tx = await f.Repo.BeginTransactionAsync(default))
            {
                await AffiliateProductSources.CaptureAsync(f.Repo, order, [item], visit.Token, default); await db.SaveChangesAsync(); await tx.CommitAsync();
            }
            Assert.Equal(45000, (await db.Set<AffiliateSponsorship>().SingleAsync()).CommittedAmount);
            product = await db.Products.SingleAsync(); product.AffiliateShopRate = .15m; product.AffiliateV2Enabled = false;
            sponsor = await db.Set<AffiliateSponsorship>().SingleAsync(); sponsor.Status = "PAUSED"; await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
            Assert.True(await f.Ledger.SettleOneAsync(default)); db.ChangeTracker.Clear();
            var settlement = await db.SellerSettlements.SingleAsync(); Assert.Equal(765000, settlement.NetAmount); Assert.Equal(90000, settlement.ShopAffiliateAmount);
            var commission = await db.Set<AffiliateCommission>().SingleAsync(); Assert.Equal(135000, commission.CommissionAmount); Assert.Equal("APPROVED", commission.Status);
            Assert.Equal(135000, (await db.Set<AffiliateWallet>().SingleAsync()).AvailableBalance);
            sponsor = await db.Set<AffiliateSponsorship>().SingleAsync(); Assert.Equal(0, sponsor.CommittedAmount); Assert.Equal(45000, sponsor.SettledAmount);
            Assert.False(await f.Ledger.SettleOneAsync(default)); Assert.False(await f.Finance.ReleaseOneCommissionAsync(default));
            Assert.Single(await db.Set<AffiliateBudgetEntry>().Where(e => e.Type == "SETTLE").ToArrayAsync());
        });
    }
}
