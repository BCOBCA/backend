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
    [Fact]
    public async Task OrderFlowExceptionCreatesReviewAndStillAcceptsNewerVerifiedDelivery()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db);await f.Initialize();
            var data = await f.Add("ORDERFLOW-EXCEPTION",0,"COD",paid:false,earnings:false);
            await OrderFlowPrepareInTransitAsync(db,data.Order.Id,data.Shipment.Id);
            var actual = "exception";var at = DateTimeOffset.UtcNow.AddMinutes(-2);
            using var http = new HttpClient(new OrderFlowCarrierHandler(_ => OrderFlowCarrierResponse(new
            {
                order_code = data.Shipment.TrackingCode,shop_id = 123,status = actual,
                cod_amount = actual == "delivered" ? 100000 : 0,updated_date = at
            })));
            var service = new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),
                TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);

            await service.CallbackAsync(new(123,data.Shipment.TrackingCode,data.Order.OrderCode,
                "switch_status","exception",at),default);db.ChangeTracker.Clear();
            var incident = Assert.Single(await db.Set<OrderComplaint>().AsNoTracking().ToArrayAsync());
            Assert.Equal("OPEN",incident.Status);
            Assert.Equal("SHIPPING",await db.Orders.Where(o => o.Id == data.Order.Id).Select(o => o.Status).SingleAsync());
            Assert.Equal("PENDING",await db.Payments.Where(p => p.Id == data.Payment.Id).Select(p => p.Status).SingleAsync());

            actual = "delivered";at = at.AddMinutes(1);
            await service.CallbackAsync(new(123,data.Shipment.TrackingCode,data.Order.OrderCode,
                "switch_status","delivered",at),default);db.ChangeTracker.Clear();
            await service.CallbackAsync(new(123,data.Shipment.TrackingCode,data.Order.OrderCode,
                "switch_status","delivered",at),default);db.ChangeTracker.Clear();

            Assert.Equal("delivered",await db.Shipments.Where(s => s.Id == data.Shipment.Id).Select(s => s.Status).SingleAsync());
            Assert.Equal("COMPLETED",await db.Orders.Where(o => o.Id == data.Order.Id).Select(o => o.Status).SingleAsync());
            Assert.Equal("PAID",await db.Payments.Where(p => p.Id == data.Payment.Id).Select(p => p.Status).SingleAsync());
            Assert.Equal("OPEN",await db.Set<OrderComplaint>().Where(c => c.Id == incident.Id).Select(c => c.Status).SingleAsync());
            Assert.Equal(1,await db.Set<OrderComplaint>().CountAsync(c => c.OrderId == data.Order.Id));
            Assert.Equal(1,await db.PaymentTransactions.CountAsync(t => t.PaymentId == data.Payment.Id && t.Provider == "COD" && t.Status == "SUCCESS"));
            Assert.Equal(19,await db.ProductVariants.Select(v => v.StockQuantity).SingleAsync());
            Assert.Equal(0,await db.ProductVariants.Select(v => v.ReservedQuantity).SingleAsync());
            Assert.False(await db.Set<ShopLedgerEntry>().AnyAsync(e => e.OrderId == data.Order.Id && e.Type == "SETTLEMENT_CREDIT"));
        });
    }

    [Fact]
    public async Task OrderFlowPaidLostBeforeDeliveryCanBeResolvedAndRefundedWithoutRestockingLostGoods()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db);await f.Initialize();
            var data = await f.Add("ORDERFLOW-PAID-LOST",0,"PAYOS",paid:true,earnings:false);
            await OrderFlowPrepareInTransitAsync(db,data.Order.Id,data.Shipment.Id);
            var at = DateTimeOffset.UtcNow.AddMinutes(-1);
            using var http = new HttpClient(new OrderFlowCarrierHandler(request =>
                request.RequestUri!.AbsolutePath.EndsWith("/soc",StringComparison.Ordinal)
                    ? OrderFlowCarrierResponse(new { order_code = data.Shipment.TrackingCode,detail = new { main_service = 10000,total = 10000 } })
                    : OrderFlowCarrierResponse(new { order_code = data.Shipment.TrackingCode,shop_id = 123,status = "lost",cod_amount = 0,updated_date = at })));
            var carrier = new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),
                TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);
            await carrier.CallbackAsync(new(123,data.Shipment.TrackingCode,data.Order.OrderCode,
                "switch_status","lost",at),default);db.ChangeTracker.Clear();
            var complaint = Assert.Single(await db.Set<OrderComplaint>().AsNoTracking().ToArrayAsync());

            await f.Cases.ResolveComplaintAsync(f.Admin.Id,complaint.Id,
                new("RESOLVED","GHN xác minh mất hàng trước giao; hoàn toàn bộ tiền khách đã trả","REFUND_ONLY",
                    new("Thất lạc trước khi giao; khách không có hàng để gửi trả","REFUND_ONLY",[],[])),default);
            db.ChangeTracker.Clear();
            var refund = Assert.Single(await db.Refunds.AsNoTracking().Where(r => r.PaymentId == data.Payment.Id).ToArrayAsync());
            Assert.Equal(100000m,refund.Amount);Assert.Equal("USER_WALLET",refund.Destination);
            Assert.Equal("APPROVED",refund.Status);Assert.False(refund.RestockReturnedItems);

            await f.Refunds.CompleteWalletAsync(f.Admin.Id,refund.Id,new("Admin xác nhận hoàn tiền cho đơn bị thất lạc trước giao"),default);db.ChangeTracker.Clear();
            await f.Refunds.CompleteWalletAsync(f.Admin.Id,refund.Id,new("Admin xác nhận hoàn tiền cho đơn bị thất lạc trước giao"),default);db.ChangeTracker.Clear();
            await carrier.CallbackAsync(new(123,data.Shipment.TrackingCode,data.Order.OrderCode,
                "switch_status","lost",at),default);db.ChangeTracker.Clear();

            Assert.Equal("COMPLETED",await db.Refunds.Where(r => r.Id == refund.Id).Select(r => r.Status).SingleAsync());
            Assert.Equal("RESOLVED",await db.Set<OrderComplaint>().Where(c => c.Id == complaint.Id).Select(c => c.Status).SingleAsync());
            Assert.Equal(100000m,(await new UserWalletService(f.Repo,f.Config).GetAsync(f.Buyer.Id,default)).AvailableBalance);
            Assert.Equal(1,await db.Set<UserWalletTransaction>().CountAsync(t => t.ReferenceId == refund.Id && t.Type == "REFUND_CREDIT"));
            var order = await db.Orders.AsNoTracking().SingleAsync(o => o.Id == data.Order.Id);
            Assert.Null(order.DeliveredAt);Assert.Null(order.ProtectionExpiresAt);
            Assert.Equal(19,await db.ProductVariants.Select(v => v.StockQuantity).SingleAsync());
            Assert.Equal(0,await db.ProductVariants.Select(v => v.ReservedQuantity).SingleAsync());
            Assert.False(await db.Set<InventoryReservation>().AnyAsync(r => r.OrderId == data.Order.Id && r.Status == "HELD"));
            var movement = Assert.Single(await db.Set<InventoryMovement>().Where(m => m.OrderId == data.Order.Id).ToArrayAsync());
            Assert.Equal(-1,movement.Quantity);Assert.NotEqual("RETURN",movement.Type);Assert.NotEqual("SALE",movement.Type);
            Assert.False(await db.Set<SellerSettlement>().AnyAsync(s => db.Set<SellerOrder>().Any(o => o.Id == s.SellerOrderId && o.OrderId == data.Order.Id)));
            Assert.False(await db.Set<ShopLedgerEntry>().AnyAsync(e => e.OrderId == data.Order.Id && e.Type == "SETTLEMENT_CREDIT"));
            Assert.False(await db.Set<CarrierCompensation>().AnyAsync());
        });
    }

    private static async Task OrderFlowPrepareInTransitAsync(ApplicationDbContext db,Guid orderId,Guid shipmentId)
    {
        var order = await db.Orders.SingleAsync(o => o.Id == orderId);
        order.Status = "SHIPPING";order.DeliveredAt = null;order.CompletedAt = null;order.ProtectionExpiresAt = null;
        var shipment = await db.Shipments.SingleAsync(s => s.Id == shipmentId);
        shipment.Status = "transporting";shipment.DeliveredAt = null;shipment.CollectedCodAmount = 0;
        shipment.ShippedAt = DateTimeOffset.UtcNow.AddMinutes(-10);
        var variant = await db.ProductVariants.SingleAsync();variant.ReservedQuantity = 1;
        db.Add(new InventoryReservation { OrderId = orderId,VariantId = variant.Id,Quantity = 1,Status = "HELD",ExpiresAt = DateTimeOffset.UtcNow.AddHours(1) });
        await db.SaveChangesAsync();db.ChangeTracker.Clear();
    }

    private static HttpResponseMessage OrderFlowCarrierResponse(object data)
        => new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new { code = 200,data }),Encoding.UTF8,"application/json") };
    private sealed class OrderFlowCarrierHandler(Func<HttpRequestMessage,HttpResponseMessage> response):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct) => Task.FromResult(response(request));
    }
}
