using System.Text.Json.Nodes;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    private sealed class VoucherVndShipping : IShippingQuoteService
    {
        public Task<ShippingQuoteResult> QuoteAsync(UserAddress? address, IReadOnlyList<OrderItem> lines, CancellationToken ct)
            => Task.FromResult(new ShippingQuoteResult(lines.Select(line => line.StoreId!.Value).Distinct()
                .ToDictionary(shop => shop, _ => new ShippingRate(20000, Draft: new(123, "{}"))), "Local test address"));
    }

    [Theory]
    [InlineData("COD", false)]
    [InlineData("PAYOS", false)]
    [InlineData("WALLET", false)]
    [InlineData("COD", true)]
    [InlineData("PAYOS", true)]
    [InlineData("WALLET", true)]
    public async Task VoucherVndPreviewAndCheckoutPersistIdenticalWholeDongAmounts(string method, bool multipleShops)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 1000000);
            var variant = await db.ProductVariants.SingleAsync(); variant.Price = 100001;
            var cart = new Cart { UserId = f.Buyer.Id };
            var address = new UserAddress { UserId = f.Buyer.Id, RecipientName = "Buyer", Phone = "0901234567", ProvinceCode = "79", WardCode = "001", AddressLine = "Local test" };
            var voucher = new Voucher { Code = "VND-PERCENT", DiscountType = "PERCENT", DiscountValue = 10, Status = "ACTIVE",
                StartsAt = DateTimeOffset.UtcNow.AddDays(-1), ExpiresAt = DateTimeOffset.UtcNow.AddDays(1), PerUserLimit = 1 };
            db.AddRange(cart, address, voucher, new UserVoucher { UserId = f.Buyer.Id, VoucherId = voucher.Id, Status = "AVAILABLE" },
                new UserWallet { UserId = f.Buyer.Id, AvailableBalance = 1000000 },
                new CartItem { CartId = cart.Id, ProductId = f.Product.Id, VariantId = f.Variant.Id, Quantity = 1, IsSelected = true });
            if (multipleShops)
            {
                var shop = new Store { OwnerAccountId = f.Owner.Id, StoreType = 1, Status = 1, Name = "VND second shop", Slug = "vnd-second-shop" };
                var product = new Product { StoreId = shop.Id, BrandId = f.Brand.Id, CategoryId = f.Product.CategoryId, Name = "VND second product", Slug = "vnd-second-product", SKU = "VND-SECOND", BasePrice = 110003, Status = 1 };
                var second = new ProductVariant { ProductId = product.Id, SKU = "VND-SECOND-V", Price = 110003, StockQuantity = 5, IsActive = true };
                db.AddRange(shop, product, second, new CartItem { CartId = cart.Id, ProductId = product.Id, VariantId = second.Id, Quantity = 1, IsSelected = true });
            }
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var config = new ConfigurationBuilder().AddConfiguration(f.Config).AddConfiguration(PayOsClientTests.Config())
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Checkout:ReservationHours"] = "24" }).Build();
            var orders = new OrderService(f.Repo, config, new FinanceService(f.Repo, config), new VoucherVndShipping());
            var preview = await orders.PreviewAsync(f.Buyer.Id, new(AutoSelectVouchers: true, AddressId: address.Id), default);
            Assert.Equal(multipleShops ? 229004m : 110001m, preview.TotalAmount);
            var request = new CheckoutRequest(address.Id, method, ExpectedTotal: preview.TotalAmount, ExpectedCartHash: preview.CartHash, VoucherCodes: preview.AppliedVoucherCodes);
            var order = await orders.CheckoutAsync(f.Buyer.Id, "voucher-vnd", request, default); db.ChangeTracker.Clear();
            Assert.Equal(preview.TotalAmount, await db.Payments.SumAsync(payment => payment.Amount));
            Assert.Equal(preview.DiscountAmount, await db.OrderVoucherApplications.SumAsync(application => application.DiscountAmount));
            Assert.All(await db.Payments.ToArrayAsync(), payment => Assert.Equal(decimal.Truncate(payment.Amount), payment.Amount));
            Assert.All(await db.OrderItems.ToArrayAsync(), item => Assert.Equal(decimal.Truncate(item.TotalPrice), item.TotalPrice));
            foreach (var shipment in await db.Shipments.ToArrayAsync())
            {
                var payment = await db.Payments.SingleAsync(payment => payment.OrderId == shipment.OrderId);
                var requestJson = Assert.IsType<string>(shipment.RequestJson);
                Assert.Equal(method == "COD" ? payment.Amount : 0, JsonNode.Parse(requestJson)!["cod_amount"]!.GetValue<decimal>());
            }
            voucher = await db.Vouchers.SingleAsync(saved => saved.Id == voucher.Id); voucher.DiscountValue = 20; await db.SaveChangesAsync();
            Assert.Equal(order.TotalAmount, (await orders.OrderAsync(f.Buyer.Id, order.Id, default)).TotalAmount);
            Assert.Equal(method == "WALLET" ? 1000000 - preview.TotalAmount : 1000000, (await db.Set<UserWallet>().SingleAsync(wallet => wallet.UserId == f.Buyer.Id)).AvailableBalance);
        });
    }
}
