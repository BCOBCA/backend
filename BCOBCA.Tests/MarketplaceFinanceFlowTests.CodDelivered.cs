using System.Net;
using System.Text;
using System.Text.Json;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Theory]
    [InlineData("COD", 100000)]
    [InlineData("COD", 0)]
    [InlineData("MOMO", 100000)]
    public async Task DeliveredWithoutCollectionFlagRecordsOnlyCodAndNeverInventsBankCash(string method, int amount)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var data = await f.Add("DELIVERED-NO-COD-FLAG", 0, method, paid: method != "COD", earnings: false);
            var order = await db.Orders.SingleAsync(); order.Status = "SHIPPING"; order.DeliveredAt = null; order.ProtectionExpiresAt = null;
            var shipment = await db.Shipments.SingleAsync(); shipment.Status = "delivering"; shipment.DeliveredAt = null;
            if (amount == 0)
            {
                order.Subtotal = 0; order.TotalAmount = 0; (await db.Payments.SingleAsync()).Amount = 0;
                var seller = await db.Set<SellerOrder>().SingleAsync(); seller.Subtotal = 0; seller.TotalAmount = 0;
                var item = await db.Set<OrderItem>().SingleAsync(); item.UnitPrice = 0; item.TotalPrice = 0;
            }
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var at = DateTimeOffset.UtcNow.AddHours(-1); at = at.AddTicks(-(at.Ticks % 10));
            // Authenticated GHN delivery detail has no separate is_cod_collected property.
            using var http = new HttpClient(new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                Content = new StringContent(JsonSerializer.Serialize(new { code = 200, data = new {
                    order_code = data.Shipment.TrackingCode, shop_id = 123, status = "delivered", cod_amount = amount, updated_date = at
                }}), Encoding.UTF8, "application/json")
            })));
            var service = new GhnFulfillmentService(f.Repo, new GhnQuoteClient(http, f.Config), TestOrders.Create(f.Repo, f.Config, f.Finance), f.Ledger);
            var input = new GhnCallback(123, data.Shipment.TrackingCode, data.Order.OrderCode, "switch_status", "delivered", at);
            await service.CallbackAsync(input, default); db.ChangeTracker.Clear();
            await service.CallbackAsync(input, default); db.ChangeTracker.Clear();
            order = await db.Orders.SingleAsync();
            Assert.Equal("COMPLETED", order.Status); Assert.Equal("PAID", order.PaymentStatus);
            Assert.Equal(at.AddHours(168), order.ProtectionExpiresAt);
            Assert.Equal(method == "COD" ? amount : 0, (await db.Shipments.SingleAsync()).CollectedCodAmount);
            Assert.Equal(method == "COD" && amount > 0 ? 1 : 0, await db.Set<CarrierCodCollection>().CountAsync());
            Assert.Equal(method == "COD" && amount > 0 ? 1 : 0, await db.PaymentTransactions.CountAsync(t => t.Provider == "COD"));
            Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync()); Assert.Empty(await db.Set<ShopLedgerEntry>().ToArrayAsync());
            if (method == "COD" && amount > 0)
                Assert.Equal(at, (await db.Set<CarrierCodCollection>().SingleAsync()).CollectedAt);
        });
    }
}
