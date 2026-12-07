using System.Text.Json;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Repositories;
using Xunit;

namespace BCOBCA.Tests;

public sealed class CatalogRatingsTests
{
    [Fact]
    public async Task PublicCatalogReturnsPublishedRatingAndCountWithoutMixingProducts()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var account = new Account { Email = "catalog-ratings@example.test", Status = 1 };
            var user = new User { AccountId = account.Id, ReferralCode = "CATALOG-RATINGS" };
            var brand = new Brand { OwnerAccountId = account.Id, Name = "Ratings", Slug = "ratings", Status = 1 };
            var shop = new Store { OwnerAccountId = account.Id, StoreType = 1, Status = 1, Name = "Ratings shop", Slug = "ratings-shop" };
            var category = new Category { Name = "Ratings", Slug = "ratings", IsActive = true };
            var rated = new Product { BrandId = brand.Id, StoreId = shop.Id, CategoryId = category.Id, Name = "Rated", Slug = "rated", SKU = "RATED", Status = 1, BasePrice = 100 };
            var unrated = new Product { BrandId = brand.Id, StoreId = shop.Id, CategoryId = category.Id, Name = "Unrated", Slug = "unrated", SKU = "UNRATED", Status = 1, BasePrice = 100 };
            db.AddRange(account, user, brand, shop, category, rated, unrated);
            await db.SaveChangesAsync();
            foreach (var (product, stars, status) in new[] { (rated, 5, 1), (rated, 3, 1), (rated, 1, 0), (unrated, 1, 0) })
            {
                var order = new Order { UserId = user.Id, OrderCode = Guid.NewGuid().ToString("N"), IdempotencyKey = Guid.NewGuid().ToString("N"), Status = "COMPLETED", PaymentStatus = "PAID", Subtotal = 100, TotalAmount = 100 };
                var item = new OrderItem { OrderId = order.Id, ProductId = product.Id, StoreId = shop.Id, BrandId = brand.Id, ProductName = product.Name, SKU = product.SKU, Quantity = 1, UnitPrice = 100, TotalPrice = 100 };
                db.AddRange(order, item, new ProductReview { ProductId = product.Id, StoreId = shop.Id, UserId = user.Id, OrderItemId = item.Id, Rating = (short)stars, Status = (short)status, Content = "Review" });
            }
            await db.SaveChangesAsync();
            var catalog = new CatalogService(new CommerceStore(db));
            var page = await catalog.ProductsAsync(new CatalogQuery(), default);
            Assert.Equal(2, page.Items.Count);
            AssertRating(page.Items.Single(p => p.Id == rated.Id), 4, 2);
            AssertRating(page.Items.Single(p => p.Id == unrated.Id), null, 0);
            AssertRating(await catalog.ProductAsync(rated.Id, default), 4, 2);
            var secondPage = await catalog.ProductsAsync(new CatalogQuery(Page: 2, PageSize: 1, Sort: "name"), default);
            AssertRating(Assert.Single(secondPage.Items), null, 0);
        });
    }

    private static void AssertRating(CatalogItemDto product, double? rating, int count)
    {
        var json = JsonSerializer.SerializeToElement(product, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.True(json.TryGetProperty("rating", out var value), "Catalog must expose rating");
        Assert.Equal(rating, value.ValueKind == JsonValueKind.Null ? (double?)null : value.GetDouble());
        Assert.Equal(count, json.GetProperty("reviewCount").GetInt32());
    }
}
