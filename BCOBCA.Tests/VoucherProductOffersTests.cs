using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed class VoucherProductOffersTests
{
    [Fact]
    public async Task FiltersAndPagesVouchersAndTheirExplicitSellableProductsInDatabase()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);
            await db.Set<Voucher>().ExecuteUpdateAsync(s => s.SetProperty(v => v.Status, "INACTIVE"));
            var account = new Account { Email = "product-offers@example.test", Role = "User", Status = 1 };
            var shop = new Store { OwnerAccountId = account.Id, Name = "Offers", Slug = "offers", StoreType = 1, Status = 1 };
            var otherShop = new Store { OwnerAccountId = account.Id, Name = "Other", Slug = "other", StoreType = 1, Status = 1 };
            var user = new User { AccountId = account.Id, ReferralCode = "PRODUCT-OFFERS", DateOfBirth = new(2000, 1, 1) };
            var brand = new Brand { OwnerAccountId = account.Id, Name = "Offers", Slug = "offers", Status = 1 };
            var category = new Category { Name = "Offers", Slug = "offers", IsActive = true };
            db.AddRange(account, user, shop, otherShop, brand, category);
            var products = Enumerable.Range(0, 6).Select(i => new Product { StoreId = shop.Id, BrandId = brand.Id, CategoryId = category.Id,
                Name = "Product " + i, Slug = "offer-" + i, SKU = "offer-" + i, Status = 1 }).ToArray();
            db.AddRange(products);
            foreach (var p in products) db.Add(new ProductVariant { ProductId = p.Id, SKU = p.SKU, IsActive = true, StockQuantity = 10, Price = 300000, SalePrice = 250000 });
            products[4].Status = 0; products[5].IsDeleted = true;
            Voucher Make(string code, int days = 1) => new() { StoreId = shop.Id, Code = code, Status = "ACTIVE", DiscountType = "PERCENT", DiscountValue = 15,
                MaxDiscount = 30000, MinOrderAmount = 200000, StartsAt = DateTimeOffset.UtcNow.AddDays(-1), ExpiresAt = DateTimeOffset.UtcNow.AddDays(days), PerUserLimit = 1 };
            var first = Make("FIRST"); var second = Make("SECOND", 2); second.MinOrderAmount = 400000;
            var general = Make("GENERAL"); var platform = Make("PLATFORM"); platform.StoreId = null;
            var categoryOnly = Make("CATEGORY"); var expired = Make("EXPIRED", -1); var shipping = Make("SHIPPING"); shipping.DiscountType = "SHIPPING";
            var privateVoucher = Make("PRIVATE"); privateVoucher.RewardOwnerUserId = user.Id;
            var wrongShop = Make("WRONGSHOP"); wrongShop.StoreId = otherShop.Id;
            var exhausted = Make("EXHAUSTED"); exhausted.UsageLimit = 0;
            var upcoming = Make("UPCOMING"); upcoming.StartsAt = DateTimeOffset.UtcNow.AddHours(1);
            db.AddRange(first, second, general, platform, categoryOnly, expired, shipping, privateVoucher, wrongShop, exhausted, upcoming);
            foreach (var voucher in new[] { first, second, platform, expired, shipping, privateVoucher, wrongShop, exhausted, upcoming })
                foreach (var p in products) db.Add(new VoucherTarget { VoucherId = voucher.Id, ProductId = p.Id });
            db.Add(new VoucherTarget { VoucherId = categoryOnly.Id, CategoryId = category.Id });
            await db.SaveChangesAsync();
            var service = new MemberService(new CommerceStore(db));
            var page = await service.ProductOffersAsync(null, new(PageSize: 1), default);
            Assert.Equal(2, page.TotalItems); Assert.Equal(2, page.TotalPages);
            var offer = Assert.Single(page.Items); Assert.Equal(first.Id, offer.Voucher.Id);
            Assert.Equal(4, offer.ProductCount); Assert.Equal(3, offer.Products.Count);
            Assert.All(offer.Products, p => { Assert.Equal(250000m, p.Price); Assert.Equal(300000m, p.OriginalPrice); Assert.Equal(220000m, p.PriceAfterVoucher); Assert.Equal(0m, p.MissingAmount); });
            var next = await service.ProductOffersAsync(null, new(Page: 2, PageSize: 1), default);
            Assert.Equal(second.Id, Assert.Single(next.Items).Voucher.Id);
            Assert.All(next.Items[0].Products, p => { Assert.Null(p.PriceAfterVoucher); Assert.Equal(150000m, p.MissingAmount); });
            var allIds = new List<Guid>();
            for (var number = 1; number <= 2; number++) {
                var detail = await service.VoucherProductsAsync(null, first.Id, new(Page: number, PageSize: 2), default);
                Assert.Equal(4, detail.Products.TotalItems); allIds.AddRange(detail.Products.Items.Select(p => p.Id));
            }
            Assert.Equal(products.Take(4).Select(p => p.Id), allIds);
            Assert.Equal(404, (await Assert.ThrowsAsync<BusinessException>(() => service.VoucherProductsAsync(null, general.Id, new(), default))).StatusCode);
            Assert.Equal(404, (await Assert.ThrowsAsync<BusinessException>(() => service.VoucherProductsAsync(null, privateVoucher.Id, new(), default))).StatusCode);
            await db.Set<ProductVariant>().ExecuteUpdateAsync(s => s.SetProperty(v => v.ReservedQuantity, v => v.StockQuantity));
            Assert.Empty((await service.ProductOffersAsync(null, new(), default)).Items);
        });
    }
}
