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
    [Fact]
    public async Task ReturnShipmentOutboxReversesFrozenAddressesAndNeverCollectsCod()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db);
            await f.Initialize();
            var data = await ReturnShipmentV2CaseAsync(db, f, "RETURN-OUTBOX-V2");

            var id = await f.Cases.CreateReturnShipmentAsync(f.Owner.Id, f.Shop.Id, data.RefundId, default);
            Assert.Equal(id, await f.Cases.CreateReturnShipmentAsync(f.Owner.Id, f.Shop.Id, data.RefundId, default));
            db.ChangeTracker.Clear();
            var shipment = Assert.Single(await db.Set<ReturnShipment>().AsNoTracking().ToArrayAsync());
            using var payload = JsonDocument.Parse(shipment.RequestJson);
            var body = payload.RootElement;
            Assert.Equal(0, body.GetProperty("cod_amount").GetInt32());
            Assert.Equal("Khách mua hàng", body.GetProperty("from_name").GetString());
            Assert.Equal("Địa chỉ khách lúc đặt hàng", body.GetProperty("from_address").GetString());
            Assert.Equal("Kho nhận hàng hoàn", body.GetProperty("to_name").GetString());
            Assert.Equal("Địa chỉ kho hoàn đã chốt", body.GetProperty("to_address").GetString());
            Assert.Equal(shipment.ClientReference, body.GetProperty("client_order_code").GetString());
            Assert.Equal(1, body.GetProperty("items")[0].GetProperty("quantity").GetInt32());
            Assert.Equal(f.Shop.Id, shipment.StoreId);
            Assert.Equal(f.Owner.Id, shipment.RequestedByAccountId);
            Assert.Equal("PENDING", shipment.Status);
            Assert.Equal("", shipment.TrackingCode);
            Assert.Equal("RETURN_CREATING", (await db.Refunds.AsNoTracking().SingleAsync(r => r.Id == data.RefundId)).ReturnStage);
        });
    }

    [Fact]
    public async Task ReturnShipmentCreateTimeoutRecoversByClientReferenceWithoutCreatingAnotherWaybill()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db);
            await f.Initialize();
            var data = await ReturnShipmentV2CaseAsync(db, f, "RETURN-RECOVER-V2");
            var id = await f.Cases.CreateReturnShipmentAsync(f.Owner.Id, f.Shop.Id, data.RefundId, default);
            var shipment = await db.Set<ReturnShipment>().AsNoTracking().SingleAsync(s => s.Id == id);
            var creates = 0;
            var lookups = 0;
            using var http = new HttpClient(new ReturnShipmentV2Handler(request =>
            {
                Assert.Equal("123", request.Headers.GetValues("ShopId").Single());
                if (request.RequestUri!.AbsolutePath.EndsWith("/create", StringComparison.Ordinal))
                {
                    creates++;
                    throw new TaskCanceledException("Provider accepted the shipment but its response timed out.");
                }
                Assert.Contains("detail-by-client-code", request.RequestUri.AbsoluteUri);
                Assert.Contains(shipment.ClientReference, request.RequestUri.Query);
                lookups++;
                return ReturnShipmentV2Response(new
                {
                    order_code = "RET-RECOVERED", shop_id = 123, client_order_code = shipment.ClientReference,
                    status = "ready_to_pick", cod_amount = 0, updated_date = DateTimeOffset.UtcNow
                });
            }));
            var service = new ReturnShipmentService(f.Repo, new GhnQuoteClient(http, f.Config), f.Ledger);

            Assert.True(await service.ProcessOneAsync(default));
            db.ChangeTracker.Clear();
            var uncertain = await db.Set<ReturnShipment>().AsNoTracking().SingleAsync(s => s.Id == id);
            Assert.Equal("", uncertain.TrackingCode);
            Assert.Equal(1, uncertain.CreationAttempts);
            Assert.NotNull(uncertain.NextAttemptAt);
            await db.Set<ReturnShipment>().Where(s => s.Id == id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.NextAttemptAt, DateTimeOffset.UtcNow.AddSeconds(-1)));
            db.ChangeTracker.Clear();
            Assert.True(await service.ProcessOneAsync(default));
            db.ChangeTracker.Clear();

            var recovered = await db.Set<ReturnShipment>().AsNoTracking().SingleAsync(s => s.Id == id);
            Assert.Equal("RET-RECOVERED", recovered.TrackingCode);
            Assert.Equal(1, creates);
            Assert.Equal(1, lookups);
            Assert.False(await service.ProcessOneAsync(default));
            Assert.Single(await db.Set<ReturnShipment>().AsNoTracking().ToArrayAsync());
        });
    }

    [Fact]
    public async Task ReturnShipmentDeliveryPreservesOriginalDeliveryAndRecordsUnassignedReturnFeeOnlyOnce()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db);
            await f.Initialize();
            var data = await ReturnShipmentV2CaseAsync(db, f, "RETURN-DELIVERY-V2");
            var id = await f.Cases.CreateReturnShipmentAsync(f.Owner.Id, f.Shop.Id, data.RefundId, default);
            var shipment = await db.Set<ReturnShipment>().SingleAsync(s => s.Id == id);
            shipment.TrackingCode = "RET-DELIVERED";
            shipment.Status = "IN_TRANSIT";
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            var deliveredAt = DateTimeOffset.UtcNow.AddMinutes(-1);
            using var http = new HttpClient(new ReturnShipmentV2Handler(request =>
            {
                Assert.Equal("123", request.Headers.GetValues("ShopId").Single());
                if (request.RequestUri!.AbsolutePath.EndsWith("/soc", StringComparison.Ordinal))
                    return ReturnShipmentV2Response(new { order_code = "RET-DELIVERED", detail = new { main_service = 15000, total = 15000 } });
                Assert.Contains("detail?order_code=RET-DELIVERED", request.RequestUri.AbsoluteUri);
                return ReturnShipmentV2Response(new
                {
                    order_code = "RET-DELIVERED", shop_id = 123, status = "delivered",
                    cod_amount = 0, updated_date = deliveredAt
                });
            }));
            var service = new ReturnShipmentService(f.Repo, new GhnQuoteClient(http, f.Config), f.Ledger);

            Assert.True(await service.ProcessOneAsync(default));
            db.ChangeTracker.Clear();
            var returned = await db.Set<ReturnShipment>().AsNoTracking().SingleAsync(s => s.Id == id);
            Assert.Equal("DELIVERED", returned.Status);
            Assert.NotNull(returned.DeliveredAt);
            Assert.Equal(data.OriginalDeliveredAt, (await db.Orders.AsNoTracking().SingleAsync(o => o.Id == data.OrderId)).DeliveredAt);
            Assert.Equal(data.OriginalDeliveredAt, (await db.Shipments.AsNoTracking().SingleAsync(s => s.Id == data.OriginalShipmentId)).DeliveredAt);
            Assert.Equal("RECEIVED", (await db.Refunds.AsNoTracking().SingleAsync(r => r.Id == data.RefundId)).ReturnStage);
            Assert.True(await service.SyncOneFeeAsync(default));
            db.ChangeTracker.Clear();
            Assert.False(await service.SyncOneFeeAsync(default));

            var charge = Assert.Single(await db.Set<ShippingCharge>().AsNoTracking()
                .Where(c => c.Reference == "return-waybill:" + id).ToArrayAsync());
            Assert.Equal("CUSTOMER_RETURN", charge.Kind);
            Assert.Equal("UNASSIGNED", charge.Payer);
            Assert.Equal(15000m, charge.ActualAmount);
            var movement = Assert.Single(await db.Set<ShippingChargeEvent>().AsNoTracking()
                .Where(e => e.ShippingChargeId == charge.Id).ToArrayAsync());
            Assert.Equal(15000m, movement.UnassignedLiability);
            Assert.Equal(0m, movement.ShopLiability);
            Assert.Equal(0m, movement.CustomerLiability);
            Assert.Equal(0m, await MarketplaceLedger.NetAsync(f.Repo, f.Shop.Id, default));
        });
    }

    private static async Task<(Guid RefundId, Guid OrderId, Guid OriginalShipmentId, DateTimeOffset OriginalDeliveredAt)>
        ReturnShipmentV2CaseAsync(ApplicationDbContext db, Fixture f, string code)
    {
        var data = await f.Add(code, 1, "ONLINE");
        var refund = ReturnV2EscalatedRefund(data.Payment.Id);
        refund.ReturnStage = "WAITING_RETURN";
        db.Add(refund);
        db.Add(new RefundLine { RefundId = refund.Id, OrderItemId = data.Item.Id, Quantity = 1, Amount = 100000 });
        var outbound = await db.Shipments.SingleAsync(s => s.Id == data.Shipment.Id);
        outbound.RequestJson = JsonSerializer.Serialize(new
        {
            from_name = "Shop gửi hàng", from_phone = "0901234567", from_address = "Địa chỉ gửi hàng gốc",
            from_province_name = "Hồ Chí Minh", from_ward_name = "Phường Sài Gòn",
            to_name = "Khách mua hàng", to_phone = "0907654321", to_address = "Địa chỉ khách lúc đặt hàng",
            to_province_name = "Hà Nội", to_ward_name = "Phường Hoàn Kiếm",
            return_name = "Kho nhận hàng hoàn", return_phone = "0901234567", return_address = "Địa chỉ kho hoàn đã chốt",
            return_province_name = "Hồ Chí Minh", return_ward_name = "Phường Sài Gòn",
            weight = 500, length = 20, width = 15, height = 10, service_type_id = 2, cod_amount = 100000
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var originalDeliveredAt = await db.Orders.AsNoTracking().Where(o => o.Id == data.Order.Id)
            .Select(o => o.DeliveredAt).SingleAsync();
        return (refund.Id, data.Order.Id, data.Shipment.Id, originalDeliveredAt!.Value);
    }

    private static HttpResponseMessage ReturnShipmentV2Response(object data) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(new { code = 200, data }), System.Text.Encoding.UTF8, "application/json")
    };

    private sealed class ReturnShipmentV2Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(respond(request));
    }
}
