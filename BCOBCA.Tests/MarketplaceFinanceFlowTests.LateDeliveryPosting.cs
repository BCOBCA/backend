using System.Net;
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
    [Theory]
    [InlineData("COD", false, "SHIPPING", false)]
    [InlineData("COD", true, "SHIPPING", false)]
    [InlineData("ONLINE", false, "SHIPPING", false)]
    [InlineData("ONLINE", true, "SHIPPING", false)]
    [InlineData("COD", false, "CONFIRMED", false)]
    [InlineData("ONLINE", false, "READY", false)]
    [InlineData("COD", false, "CONFIRMED", true)]
    [InlineData("ONLINE", false, "READY", true)]
    public async Task LateDeliveryPostingPreservesProviderDateAndClosedFinancialHistory(string method, bool polling, string initialStatus, bool callbackNow)
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db); await f.Initialize();
            var data = await f.Add("LATE-DELIVERY-POSTING", 0, method, paid: method != "COD", earnings: false);
            var today = CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            var month = new DateOnly(today.Year, today.Month, 1);
            var closedMonth = month.AddMonths(-1);
            var deliveredAt = CarrierMonthlyRules.Start(month).AddHours(-1);
            var order = await db.Orders.SingleAsync();
            order.Status = initialStatus; order.DeliveredAt = null; order.ProtectionExpiresAt = null; order.CompletedAt = null;
            order.CreatedAt = deliveredAt.AddDays(-2);
            var shipment = await db.Shipments.SingleAsync();
            shipment.Status = "delivering"; shipment.DeliveredAt = null;
            shipment.ShippedAt = initialStatus == "SHIPPING" ? deliveredAt.AddDays(-1) : null;
            var seller = await db.SellerOrders.SingleAsync(); seller.Status = "SHIPPING"; seller.CreatedAt = order.CreatedAt;
            var payment = await db.Payments.SingleAsync(); payment.CreatedAt = order.CreatedAt;
            if (method != "COD") payment.PaidAt = deliveredAt.AddDays(-1);
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            await f.Ledger.ClosePeriodAsync(f.Admin.Id, new(closedMonth, "LATE-DELIVERY-CLOSE", "Close prior month before the first authenticated delivery arrives"), default);
            db.ChangeTracker.Clear();
            var before = await f.Reports.OverviewAsync(f.Admin.Id, new(closedMonth, month.AddDays(-1)), default);
            using var http = new HttpClient(new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { code = 200, data = new
                {
                    order_code = data.Shipment.TrackingCode, shop_id = 123, status = "delivered",
                    cod_amount = method == "COD" ? 100000 : 0, updated_date = deliveredAt
                } }))
            })));
            var service = new GhnFulfillmentService(f.Repo, new GhnQuoteClient(http, f.Config), TestOrders.Create(f.Repo, f.Config, f.Finance), f.Ledger);
            var callbackTime = callbackNow ? DateTimeOffset.UtcNow : deliveredAt;
            if (polling) Assert.True(await service.SyncOneStatusAsync(default));
            else await service.CallbackAsync(new(123, data.Shipment.TrackingCode!, data.Order.OrderCode, "switch_status", "delivered", callbackTime), default);
            db.ChangeTracker.Clear();

            order = await db.Orders.SingleAsync(); shipment = await db.Shipments.SingleAsync();
            Assert.Equal("COMPLETED", order.Status); Assert.Equal("PAID", order.PaymentStatus);
            Assert.Equal(deliveredAt, shipment.DeliveredAt); Assert.Equal(deliveredAt, order.DeliveredAt);
            Assert.Equal(deliveredAt, shipment.ProviderUpdatedAt);
            Assert.Equal(initialStatus == "SHIPPING" ? deliveredAt.AddDays(-1) : deliveredAt, shipment.ShippedAt);
            Assert.Equal(deliveredAt.AddDays(7), order.ProtectionExpiresAt);
            Assert.True(order.DeliveryPostedAt >= CarrierMonthlyRules.Start(month));
            Assert.All(await db.Set<ShipmentEvent>().Where(e => e.ShipmentId == shipment.Id && e.Status == "delivered").ToArrayAsync(),
                e => Assert.True(e.OccurredAt >= CarrierMonthlyRules.Start(month)));
            var settlement = await db.SellerSettlements.SingleAsync();
            Assert.Equal(5000, settlement.FeeAmount); Assert.Equal(95000, settlement.NetAmount);
            Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
            if (method == "COD")
            {
                var collection = await db.Set<CarrierCodCollection>().SingleAsync();
                Assert.Equal(100000, collection.Amount); Assert.True(collection.CollectedAt >= CarrierMonthlyRules.Start(month));
            }
            var after = await f.Reports.OverviewAsync(f.Admin.Id, new(closedMonth, month.AddDays(-1)), default);
            Assert.Equal(before.Period["platformFee"], after.Period["platformFee"]);
            Assert.Equal(before.Period["platformVoucherSubsidy"], after.Period["platformVoucherSubsidy"]);
            Assert.Equal(before.Balances["shopPending"], after.Balances["shopPending"]);
            var current = await f.Reports.OverviewAsync(f.Admin.Id, new(month, today), default);
            Assert.Equal(5000, current.Period["platformFee"]);

            await service.CallbackAsync(new(123, data.Shipment.TrackingCode!, data.Order.OrderCode, "switch_status", "delivered", callbackTime), default);
            db.ChangeTracker.Clear();
            Assert.Single(await db.SellerSettlements.ToArrayAsync());
            if (method == "COD") Assert.Single(await db.Set<CarrierCodCollection>().ToArrayAsync());
            order = await db.Orders.SingleAsync(); order.DeliveredAt = deliveredAt.AddMinutes(1);
            await Assert.ThrowsAsync<BCOBCA.DAL.Repositories.FinancePeriodClosedException>(() => f.Repo.SaveChangesAsync());
            db.ChangeTracker.Clear();
            order = await db.Orders.SingleAsync(); order.DeliveryPostedAt = order.DeliveryPostedAt!.Value.AddMinutes(1);
            await Assert.ThrowsAsync<BCOBCA.DAL.Repositories.FinancePeriodClosedException>(() => f.Repo.SaveChangesAsync());
        });
    }

    [Fact]
    public async Task LateDeliveryPostingDoesNotAuthorizeAnUnverifiedHistoricalDateEdit()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db); await f.Initialize();
            await f.Add("UNVERIFIED-LATE-DELIVERY", 0, paid: false, earnings: false);
            var today = CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            var month = new DateOnly(today.Year, today.Month, 1);
            var order = await db.Orders.SingleAsync(); order.Status = "SHIPPING"; order.DeliveredAt = null;
            var shipment = await db.Shipments.SingleAsync(); shipment.Status = "delivering"; shipment.DeliveredAt = null;
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            await f.Ledger.ClosePeriodAsync(f.Admin.Id, new(month.AddMonths(-1), "UNVERIFIED-LATE-CLOSE", "Keep financial history protected against manually edited delivery dates"), default);
            db.ChangeTracker.Clear();
            order = await db.Orders.SingleAsync();
            order.DeliveredAt = CarrierMonthlyRules.Start(month).AddHours(-1); order.DeliveryPostedAt = DateTimeOffset.UtcNow;
            await Assert.ThrowsAsync<BCOBCA.DAL.Repositories.FinancePeriodClosedException>(() => f.Repo.SaveChangesAsync());
        });
    }

    [Fact]
    public async Task LateDeliveryPostingCannotRewriteAnAlreadyRecordedPickupDate()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db); await f.Initialize();
            await f.Add("LATE-DELIVERY-PICKUP-GUARD", 0, paid: false, earnings: false);
            var today = CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            var month = new DateOnly(today.Year, today.Month, 1);
            var deliveredAt = CarrierMonthlyRules.Start(month).AddHours(-1);
            var order = await db.Orders.SingleAsync(); order.Status = "SHIPPING"; order.DeliveredAt = null;
            var shipment = await db.Shipments.SingleAsync();
            shipment.Status = "delivering"; shipment.DeliveredAt = null; shipment.ShippedAt = deliveredAt.AddDays(-1);
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            await f.Ledger.ClosePeriodAsync(f.Admin.Id, new(month.AddMonths(-1), "LATE-PICKUP-CLOSE", "Keep the existing pickup date immutable when new delivery evidence is posted"), default);
            db.ChangeTracker.Clear();

            // Stage otherwise valid late GHN evidence, with an illicit edit to the
            // already recorded pickup date in the same save.
            shipment = await db.Shipments.SingleAsync();
            shipment.Status = "delivered"; shipment.DeliveredAt = deliveredAt; shipment.ProviderUpdatedAt = deliveredAt;
            shipment.ShippedAt = deliveredAt; shipment.CollectedCodAmount = 100000;
            var postedAt = DateTimeOffset.UtcNow;
            var evidence = new ShipmentEvent { ShipmentId = shipment.Id, Type = "switch_status", Status = "delivered", OccurredAt = postedAt };
            db.Add(evidence);
            db.Add(new AuditLog { EntityType = "ShipmentEvent", EntityId = evidence.Id, Action = "LATE_GHN_EVENT_POSTED", CreatedAt = postedAt });
            db.Add(new CarrierCodCollection { ShipmentId = shipment.Id, Amount = 100000, CollectedAt = postedAt });
            await Assert.ThrowsAsync<BCOBCA.DAL.Repositories.FinancePeriodClosedException>(() => f.Repo.SaveChangesAsync());
        });
    }
}
