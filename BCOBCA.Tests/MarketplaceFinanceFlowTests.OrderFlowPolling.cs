using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task OrderFlowPollingRecoversMissedDeliveryCallbackAndConsumesStockAndCodOnlyOnce()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db);await f.Initialize();
            var data = await f.Add("ORDERFLOW-POLL-DELIVERED",0,"COD",paid:false,earnings:false);
            await OrderFlowPrepareInTransitAsync(db,data.Order.Id,data.Shipment.Id);
            var order = await db.Orders.SingleAsync(o => o.Id == data.Order.Id);order.Status = "CONFIRMED";
            var shipment = await db.Shipments.SingleAsync(s => s.Id == data.Shipment.Id);
            shipment.Status = "ready_to_pick";shipment.ShippedAt = null;shipment.NextStatusCheckAt = DateTimeOffset.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var calls = 0;var deliveredAt = DateTimeOffset.UtcNow.AddMinutes(-1);
            using var http = new HttpClient(new OrderFlowCarrierHandler(request =>
            {
                calls++;
                return request.RequestUri!.AbsolutePath.EndsWith("/soc",StringComparison.Ordinal)
                    ? OrderFlowCarrierResponse(new { order_code = data.Shipment.TrackingCode,detail = new { main_service = 10000,total = 10000 } })
                    : OrderFlowCarrierResponse(new { order_code = data.Shipment.TrackingCode,shop_id = 123,status = "delivered",cod_amount = 100000,updated_date = deliveredAt });
            }));
            var service = new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),
                TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);

            Assert.True(await OrderFlowSyncOneStatusAsync(service));db.ChangeTracker.Clear();
            Assert.Equal("COMPLETED",await db.Orders.Where(o => o.Id == data.Order.Id).Select(o => o.Status).SingleAsync());
            Assert.Equal("delivered",await db.Shipments.Where(s => s.Id == data.Shipment.Id).Select(s => s.Status).SingleAsync());
            Assert.Equal("PAID",await db.Payments.Where(p => p.Id == data.Payment.Id).Select(p => p.Status).SingleAsync());
            Assert.NotNull(await db.Shipments.Where(s => s.Id == data.Shipment.Id).Select(s => s.LastStatusCheckedAt).SingleAsync());
            var afterDeliveryCalls = calls;
            Assert.False(await OrderFlowSyncOneStatusAsync(service));Assert.Equal(afterDeliveryCalls,calls);

            // A stale retry schedule must not make a fully collected terminal waybill accrue twice.
            await db.Shipments.Where(s => s.Id == data.Shipment.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.NextStatusCheckAt,DateTimeOffset.UtcNow.AddMinutes(-1)));
            db.ChangeTracker.Clear();await OrderFlowSyncOneStatusAsync(service);db.ChangeTracker.Clear();
            Assert.Equal(1,await db.Set<CarrierCodCollection>().CountAsync(c => c.ShipmentId == data.Shipment.Id));
            Assert.Equal(1,await db.PaymentTransactions.CountAsync(t => t.PaymentId == data.Payment.Id && t.Provider == "COD" && t.Status == "SUCCESS"));
            Assert.Equal(1,await db.Set<InventoryMovement>().CountAsync(m => m.OrderId == data.Order.Id && m.Type == "SALE"));
            Assert.Equal(19,await db.ProductVariants.Select(v => v.StockQuantity).SingleAsync());
            Assert.Equal(0,await db.ProductVariants.Select(v => v.ReservedQuantity).SingleAsync());
        });
    }

    [Fact]
    public async Task OrderFlowPollingIgnoresProviderVersionOlderThanCallbackAndSchedulesNextCheck()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db);await f.Initialize();
            var data = await f.Add("ORDERFLOW-POLL-STALE",0,"COD",paid:false,earnings:false);
            await OrderFlowPrepareInTransitAsync(db,data.Order.Id,data.Shipment.Id);
            var newerAt = DateTimeOffset.UtcNow.AddMinutes(-1);var calls = 0;
            using var http = new HttpClient(new OrderFlowCarrierHandler(_ =>
            {
                calls++;
                return OrderFlowCarrierResponse(new { order_code = data.Shipment.TrackingCode,shop_id = 123,status = "ready_to_pick",cod_amount = 100000,updated_date = newerAt.AddMinutes(-5) });
            }));
            var service = new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),
                TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);
            await service.CallbackAsync(new(123,data.Shipment.TrackingCode,data.Order.OrderCode,"switch_status","transporting",newerAt),default);
            db.ChangeTracker.Clear();
            await db.Shipments.Where(s => s.Id == data.Shipment.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.NextStatusCheckAt,DateTimeOffset.UtcNow.AddMinutes(-1)));
            db.ChangeTracker.Clear();

            Assert.True(await OrderFlowSyncOneStatusAsync(service));db.ChangeTracker.Clear();
            var shipment = await db.Shipments.AsNoTracking().SingleAsync(s => s.Id == data.Shipment.Id);
            Assert.Equal("transporting",shipment.Status);
            Assert.InRange((shipment.ProviderUpdatedAt!.Value-newerAt).TotalMilliseconds,-1,1);
            Assert.NotNull(shipment.LastStatusCheckedAt);Assert.True(shipment.NextStatusCheckAt > DateTimeOffset.UtcNow);
            Assert.Equal("SHIPPING",await db.Orders.Where(o => o.Id == data.Order.Id).Select(o => o.Status).SingleAsync());
            Assert.Equal("PENDING",await db.Payments.Where(p => p.Id == data.Payment.Id).Select(p => p.Status).SingleAsync());
            var checkedCalls = calls;
            Assert.False(await OrderFlowSyncOneStatusAsync(service));Assert.Equal(checkedCalls,calls);
            Assert.Equal(20,await db.ProductVariants.Select(v => v.StockQuantity).SingleAsync());
            Assert.Equal(1,await db.ProductVariants.Select(v => v.ReservedQuantity).SingleAsync());
        });
    }

    [Fact]
    public async Task OrderFlowPollingProviderFailureBacksOffWithoutInventingDeliveryOrPayment()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db);await f.Initialize();
            var data = await f.Add("ORDERFLOW-POLL-FAILURE",0,"COD",paid:false,earnings:false);
            await OrderFlowPrepareInTransitAsync(db,data.Order.Id,data.Shipment.Id);
            var calls = 0;
            using var http = new HttpClient(new OrderFlowCarrierHandler(_ => { calls++;throw new HttpRequestException("Synthetic carrier outage"); }));
            var service = new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),
                TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);
            Assert.True(await OrderFlowSyncOneStatusAsync(service));db.ChangeTracker.Clear();
            var shipment = await db.Shipments.AsNoTracking().SingleAsync(s => s.Id == data.Shipment.Id);
            Assert.Equal("transporting",shipment.Status);Assert.Null(shipment.LastStatusCheckedAt);
            Assert.True(shipment.NextStatusCheckAt > DateTimeOffset.UtcNow);
            var failedCalls = calls;
            Assert.False(await OrderFlowSyncOneStatusAsync(service));Assert.Equal(failedCalls,calls);
            Assert.Equal("SHIPPING",await db.Orders.Where(o => o.Id == data.Order.Id).Select(o => o.Status).SingleAsync());
            Assert.Equal("PENDING",await db.Payments.Where(p => p.Id == data.Payment.Id).Select(p => p.Status).SingleAsync());
            Assert.False(await db.PaymentTransactions.AnyAsync(t => t.PaymentId == data.Payment.Id));
        });
    }

    [Fact]
    public async Task OrderFlowUnpaidCodLossCanCloseWithoutRefundAndWritesOffHeldGoodsOnce()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db);await f.Initialize();
            var data = await f.Add("ORDERFLOW-COD-LOST",0,"COD",paid:false,earnings:false);
            await OrderFlowPrepareInTransitAsync(db,data.Order.Id,data.Shipment.Id);
            var at = DateTimeOffset.UtcNow.AddMinutes(-1);
            using var http = new HttpClient(new OrderFlowCarrierHandler(request =>
                request.RequestUri!.AbsolutePath.EndsWith("/soc",StringComparison.Ordinal)
                    ? OrderFlowCarrierResponse(new { order_code = data.Shipment.TrackingCode,detail = new { main_service = 10000,total = 10000 } })
                    : OrderFlowCarrierResponse(new { order_code = data.Shipment.TrackingCode,shop_id = 123,status = "lost",cod_amount = 0,updated_date = at })));
            var service = new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),
                TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);
            await service.CallbackAsync(new(123,data.Shipment.TrackingCode,data.Order.OrderCode,"switch_status","lost",at),default);db.ChangeTracker.Clear();
            var complaint = Assert.Single(await db.Set<OrderComplaint>().AsNoTracking().ToArrayAsync());
            await f.Cases.ResolveComplaintAsync(f.Admin.Id,complaint.Id,new("RESOLVED","Đã xác minh thất lạc; khách COD chưa trả tiền nên không phát sinh hoàn tiền","NO_REFUND"),default);db.ChangeTracker.Clear();
            await service.CallbackAsync(new(123,data.Shipment.TrackingCode,data.Order.OrderCode,"switch_status","lost",at),default);db.ChangeTracker.Clear();

            Assert.Equal("RESOLVED",await db.Set<OrderComplaint>().Where(c => c.Id == complaint.Id).Select(c => c.Status).SingleAsync());
            Assert.Equal(19,await db.ProductVariants.Select(v => v.StockQuantity).SingleAsync());
            Assert.Equal(0,await db.ProductVariants.Select(v => v.ReservedQuantity).SingleAsync());
            Assert.False(await db.Set<InventoryReservation>().AnyAsync(r => r.OrderId == data.Order.Id && r.Status == "HELD"));
            Assert.Equal(1,await db.Set<InventoryMovement>().CountAsync(m => m.OrderId == data.Order.Id && m.Quantity == -1 && m.Type != "SALE" && m.Type != "RETURN"));
            Assert.False(await db.Refunds.AnyAsync(r => r.PaymentId == data.Payment.Id));
            Assert.False(await db.Set<UserWalletTransaction>().AnyAsync());
            Assert.False(await db.PaymentTransactions.AnyAsync(t => t.PaymentId == data.Payment.Id));
            Assert.False(await db.Set<ShopLedgerEntry>().AnyAsync(e => e.OrderId == data.Order.Id && e.Type == "SETTLEMENT_CREDIT"));
        });
    }

    private static async Task<bool> OrderFlowSyncOneStatusAsync(GhnFulfillmentService service)
    {
        var method = typeof(GhnFulfillmentService).GetMethod("SyncOneStatusAsync",[typeof(CancellationToken)]);
        Assert.NotNull(method);
        var result = method.Invoke(service,[CancellationToken.None]);
        var task = Assert.IsAssignableFrom<Task<bool>>(result);
        return await task;
    }
}
