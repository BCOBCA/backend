using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace BCOBCA.Tests;

public sealed class UserWalletCheckoutTests
{
    [Theory]
    [InlineData(true, 10000)]
    [InlineData(true, 0)]
    [InlineData(false, 10000)]
    public async Task WalletCheckoutUsesFullBalanceAndRefundsCancelledChildrenExactlyOnce(bool enough, decimal price)
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var account = new Account { Email = "wallet-buyer@example.test", Status = 1 };
            var seller = new Account { Email = "wallet-seller@example.test", Status = 1 };
            var user = new User { AccountId = account.Id, ReferralCode = "WALLET-CHECKOUT", DateOfBirth = new(2000, 1, 1) };
            var cart = new Cart { UserId = user.Id, CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow };
            var address = new UserAddress { UserId = user.Id, RecipientName = "Buyer", Phone = "0901234567", ProvinceCode = "79", WardCode = "001", AddressLine = "Test address" };
            var brand = new Brand { OwnerAccountId = seller.Id, Name = "Wallet brand", Slug = "wallet-brand", Status = 1 };
            var category = new Category { Name = "Wallet category", Slug = "wallet-category", IsActive = true };
            var wallet = new UserWallet { UserId = user.Id, AvailableBalance = enough ? 100000 : 1 };
            db.AddRange(account, seller, user, cart, address, brand, category, wallet);
            var tier = await db.Set<MembershipTier>().OrderBy(t => t.SortOrder).FirstAsync();
            db.Add(new UserMembership { UserId = user.Id, TierId = tier.Id, MemberCode = "WALLET-CHECKOUT", JoinedAt = DateTimeOffset.UtcNow });
            for (var i = 1; i <= 2; i++)
            {
                var shop = new Store { OwnerAccountId = seller.Id, StoreType = 1, Status = 1, Name = "Wallet shop " + i, Slug = "wallet-shop-" + i };
                var product = new Product { StoreId = shop.Id, BrandId = brand.Id, CategoryId = category.Id, Name = "Wallet product " + i, Slug = "wallet-product-" + i, SKU = "WALLET-" + i, BasePrice = price, Status = 1 };
                var variant = new ProductVariant { ProductId = product.Id, SKU = product.SKU, Price = price, StockQuantity = 10, IsActive = true };
                db.AddRange(shop, product, variant, new CartItem { CartId = cart.Id, ProductId = product.Id, VariantId = variant.Id, Quantity = 1, IsSelected = true, CreatedAt = DateTimeOffset.UtcNow });
            }
            var settings = await db.Set<MarketplaceFinanceConfiguration>().SingleAsync(); settings.SponsorStandardShipping = false;
            await db.SaveChangesAsync();
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Checkout:ShippingFee"] = price == 0 ? "0" : "1000", ["Checkout:ReservationHours"] = "24" }).Build();
            var repo = new CommerceStore(db); var orders = TestOrders.Create(repo, config, new FinanceService(repo, config));
            var preview = await orders.PreviewAsync(user.Id, new(AddressId: address.Id), default);
            var request = new CheckoutRequest(address.Id, "WALLET", ExpectedTotal: preview.TotalAmount, ExpectedCartHash: preview.CartHash);
            if (!enough)
            {
                var failure = await Assert.ThrowsAsync<BusinessException>(() => orders.CheckoutAsync(user.Id, "wallet-low", request, default));
                Assert.Contains("ví", failure.Message);
                db.ChangeTracker.Clear();
                Assert.Empty(await db.Orders.ToArrayAsync()); Assert.Empty(await db.Set<UserWalletTransaction>().ToArrayAsync());
                Assert.Equal(1, (await db.Set<UserWallet>().SingleAsync()).AvailableBalance);
                Assert.Equal(0, await db.ProductVariants.SumAsync(v => v.ReservedQuantity));
                return;
            }
            var result = await orders.CheckoutAsync(user.Id, "wallet-checkout", request, default);
            Assert.Equal(result.Id, (await orders.CheckoutAsync(user.Id, "wallet-checkout", request, default)).Id);
            Assert.Equal(2, await db.Orders.CountAsync());
            Assert.All(await db.Payments.ToArrayAsync(), p => { Assert.Equal("WALLET", p.PaymentMethod); Assert.Equal("PAID", p.Status); });
            Assert.Equal(100000 - preview.TotalAmount, (await db.Set<UserWallet>().SingleAsync()).AvailableBalance);
            Assert.Equal(price == 0 ? 0 : 2, await db.Set<UserWalletTransaction>().CountAsync(t => t.Type == "ORDER_DEBIT"));
            Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
            Assert.Equal(2, await MarketplaceLedger.ReceivedOrderIds(repo).CountAsync());
            foreach (var child in await db.Orders.OrderBy(o => o.Id).ToArrayAsync())
            {
                await orders.CancelAsync(user.Id, child.Id, new(OrderCancellationReasons.BuyerChoices[0]), default);
                await orders.CancelAsync(user.Id, child.Id, new(OrderCancellationReasons.BuyerChoices[0]), default);
            }
            Assert.Equal(100000, (await db.Set<UserWallet>().SingleAsync()).AvailableBalance);
            Assert.Equal(price == 0 ? 0 : 2, await db.Set<UserWalletTransaction>().CountAsync(t => t.Type == "REFUND_CREDIT"));
            Assert.All(await db.Refunds.ToArrayAsync(), r => Assert.Equal("COMPLETED", r.Status));
            Assert.Equal(0, await db.ProductVariants.SumAsync(v => v.ReservedQuantity));
            var history = await new UserWalletService(repo, config).HistoryAsync(user.Id, new(), default);
            Assert.Equal(price == 0 ? 0 : 4, history.TotalItems);
            var orderCodes = await db.Orders.Select(o => o.OrderCode).ToArrayAsync();
            Assert.All(history.Items, item => Assert.Contains(item.ReferenceCode, orderCodes));
            Assert.All(history.Items.Where(x => x.Type == "ORDER_DEBIT"), item => { Assert.Equal("OUT", item.Direction); Assert.True(item.Amount < 0); });
            Assert.All(history.Items.Where(x => x.Type == "REFUND_CREDIT"), item => { Assert.Equal("IN", item.Direction); Assert.True(item.Amount > 0); });
        });
    }
}
