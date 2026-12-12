using System.Net;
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
    [Theory]
    [InlineData("paid")]
    [InlineData("changed-cart")]
    [InlineData("abandoned")]
    [InlineData("expired")]
    public async Task PayOsDraftPlacesOnlyAfterVerifiedPaymentAndPreservesRetryCart(string scenario)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db); await f.Initialize();
            var pair = await f.Add("QR-DRAFT", 0, "PAYOS", paid: false, earnings: false);
            var created = DateTimeOffset.UtcNow.AddMinutes(scenario == "expired" ? -16 : -1);
            var order = await db.Orders.SingleAsync();
            order.Status = "AWAITING_PAYMENT"; order.CreatedAt = created; order.DeliveredAt = null; order.ProtectionExpiresAt = null;
            var payment = await db.Payments.SingleAsync(); payment.ProviderReference = "123";
            var shipment = await db.Shipments.SingleAsync(); shipment.Status = "PENDING"; shipment.TrackingCode = ""; shipment.DeliveredAt = null;
            (await db.Set<SellerOrder>().SingleAsync()).Status = "AWAITING_PAYMENT";
            var cart = new Cart { UserId = f.Buyer.Id, CreatedAt = created.AddMinutes(-1), UpdatedAt = created };
            var quantity = scenario == "changed-cart" ? 2 : 1;
            db.AddRange(cart, new CartItem { CartId = cart.Id, ProductId = f.Product.Id, VariantId = f.Variant.Id, Quantity = quantity, IsSelected = true, CreatedAt = created.AddMinutes(-1) },
                new InventoryReservation { OrderId = order.Id, VariantId = f.Variant.Id, Quantity = 1, Status = "HELD", ExpiresAt = created.AddMinutes(15), CreatedAt = created });
            (await db.Set<ProductVariant>().SingleAsync()).ReservedQuantity = 1;
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var orders = TestOrders.Create(f.Repo, f.Config, f.Finance);
            Assert.Empty((await orders.OrdersAsync(f.Buyer.Id, new(), default)).Items);
            Assert.Empty((await new SellerService(f.Repo).OrdersAsync(f.Owner.Id, f.Shop.Id, new(), default)).Items);
            var received = 30000;
            var at = DateTimeOffset.UtcNow.AddSeconds(-1);
            using var http = new HttpClient(new PayOsClientTests.Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                Content = new StringContent(JsonSerializer.Serialize(new { code = "00", data = new {
                    id = "draft-link", orderCode = 123, amount = 100000, amountPaid = received, amountRemaining = 100000 - received,
                    status = received == 100000 ? "PAID" : "PENDING", transactions = received == 30000 ? new[] { new { reference = "draft-partial", amount = 30000, transactionDateTime = at.AddSeconds(-1).ToString("O") } } : scenario is "expired" or "abandoned" ? new[] { new { reference = "draft-bank", amount = 100000, transactionDateTime = at.ToString("O") } } : new[] { new { reference = "draft-partial", amount = 30000, transactionDateTime = at.AddSeconds(-1).ToString("O") }, new { reference = "draft-bank", amount = 70000, transactionDateTime = at.ToString("O") } }
                } }))
            })));
            var payos = new PayOsCheckoutService(f.Repo, new PayOsClient(http, PayOsClientTests.Config()), new OnlinePaymentService(f.Repo, f.Finance, [], f.Refunds), orders);
            await Assert.ThrowsAsync<BusinessException>(() => orders.AbandonPayOsCheckoutAsync(Guid.NewGuid(), pair.Order.Id, default));
            db.ChangeTracker.Clear();
            if (scenario == "abandoned") {
                await orders.AbandonPayOsCheckoutAsync(f.Buyer.Id, pair.Order.Id, default); db.ChangeTracker.Clear();
                await orders.AbandonPayOsCheckoutAsync(f.Buyer.Id, pair.Order.Id, default); db.ChangeTracker.Clear();
                Assert.Equal("CANCELLED", (await db.Orders.SingleAsync()).Status);
                Assert.Equal("RELEASED", (await db.Set<InventoryReservation>().SingleAsync()).Status);
                Assert.Empty((await orders.OrdersAsync(f.Buyer.Id, new(), default)).Items);
            } else if (scenario != "expired") {
                await payos.RefreshAsync(f.Buyer.Id, pair.Order.Id, default); db.ChangeTracker.Clear();
                Assert.Equal("AWAITING_PAYMENT", (await db.Orders.SingleAsync()).Status);
                Assert.Equal(quantity, (await db.Set<CartItem>().SingleAsync()).Quantity);
                Assert.Empty(await db.PaymentTransactions.ToArrayAsync());
            }
            received = 100000;
            var data = JsonSerializer.SerializeToElement(new { orderCode = 123, amount = scenario is "expired" or "abandoned" ? 100000 : 70000, currency = "VND", code = "00", paymentLinkId = "draft-link", reference = "draft-bank", transactionDateTime = at.ToString("O") });
            var body = JsonSerializer.Serialize(new { code = "00", data, signature = PayOsClientTests.Signature(data) });
            await payos.NotifyAsync(body, default); db.ChangeTracker.Clear();
            await payos.NotifyAsync(body, default); db.ChangeTracker.Clear();
            if (scenario is "expired" or "abandoned") {
                Assert.Equal("CANCELLED", (await db.Orders.SingleAsync()).Status);
                Assert.Equal("REFUNDED", (await db.Payments.SingleAsync()).Status);
                Assert.Equal("REFUNDED", (await payos.ReadAsync(f.Buyer.Id, pair.Order.Id, default)).Status);
                Assert.Equal(quantity, (await db.Set<CartItem>().SingleAsync()).Quantity);
                Assert.Equal(0, (await db.Set<ProductVariant>().SingleAsync()).ReservedQuantity);
            } else {
                Assert.Equal("PENDING", (await db.Orders.SingleAsync()).Status);
                Assert.Equal("PAID", (await db.Payments.SingleAsync()).Status);
                Assert.Single((await orders.OrdersAsync(f.Buyer.Id, new(), default)).Items);
                if (scenario == "paid") Assert.Empty(await db.Set<CartItem>().ToArrayAsync());
                else Assert.Equal(quantity, (await db.Set<CartItem>().SingleAsync()).Quantity);
                Assert.Single(await db.Set<OrderStatusHistory>().Where(h => h.OldStatus == "AWAITING_PAYMENT" && h.NewStatus == "PENDING").ToArrayAsync());
                await orders.AbandonPayOsCheckoutAsync(f.Buyer.Id, pair.Order.Id, default); db.ChangeTracker.Clear();
                Assert.Equal("PENDING", (await db.Orders.SingleAsync()).Status);
            }
            Assert.Single(await db.PaymentTransactions.Where(t => t.Provider == "PAYOS" && t.Status == "SUCCESS").ToArrayAsync());
        });
    }
}
