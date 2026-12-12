using System.Net;
using System.Text;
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
    [Fact]
    public async Task MultipleShipmentsUseLastActualDeliveryAndAccumulateOnlyVerifiedCod()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("MULTI-CARRIER",0,paid:false,earnings:false);
            var order=await db.Orders.SingleAsync();order.Status="SHIPPING";order.DeliveredAt=null;order.ProtectionExpiresAt=null;
            var first=await db.Shipments.SingleAsync();first.Status="delivering";first.DeliveredAt=null;
            var second=new Shipment{OrderId=order.Id,Carrier="GHN",GhnShopId=123,TrackingCode="MULTI-SECOND",Status="delivering"};db.Add(second);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var at=DateTimeOffset.UtcNow.AddHours(-4);at=at.AddTicks(-(at.Ticks%10));
            using var http=new HttpClient(new Handler(r=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(System.Text.Json.JsonSerializer.Serialize(new{code=200,data=new{order_code=r.RequestUri!.ToString().Contains("MULTI-SECOND")?"MULTI-SECOND":"MULTI-CARRIER",shop_id=123,status="delivered",is_cod_collected=false,cod_amount=50000,updated_date=r.RequestUri!.ToString().Contains("MULTI-SECOND")?at.AddHours(2):at}}),Encoding.UTF8,"application/json")})));
            var service=new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);
            var callback=new GhnCallback(123,"MULTI-CARRIER","MULTI-CARRIER","switch_status","delivered",at);
            await service.CallbackAsync(callback,default);db.ChangeTracker.Clear();Assert.Equal("SHIPPING",(await db.Orders.AsNoTracking().SingleAsync()).Status);Assert.Empty(await db.SellerSettlements.ToArrayAsync());
            await service.CallbackAsync(callback with{OrderCode="MULTI-SECOND",Time=at.AddHours(2)},default);db.ChangeTracker.Clear();
            order=await db.Orders.AsNoTracking().SingleAsync();Assert.Equal("COMPLETED",order.Status);Assert.Equal(at.AddHours(2),order.CompletedAt);Assert.Equal("PAID",order.PaymentStatus);Assert.Equal(at.AddHours(2),order.DeliveredAt);Assert.Equal(at.AddHours(2).AddDays(7),order.ProtectionExpiresAt);Assert.Single(await db.SellerSettlements.ToArrayAsync());
            await service.CallbackAsync(callback with{Time=at.AddHours(3)},default);db.ChangeTracker.Clear();
            Assert.Equal(at.AddHours(2).AddDays(7),(await db.Orders.AsNoTracking().SingleAsync()).ProtectionExpiresAt);Assert.Equal(100000,await db.Shipments.SumAsync(s=>s.CollectedCodAmount));Assert.False(await f.Ledger.SettleOneAsync(default));
        });
    }
    private sealed class Handler(Func<HttpRequestMessage,Task<HttpResponseMessage>> callback) : HttpMessageHandler
    { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken) => callback(request); }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task VerifiedCodDeliveryMarksCustomerPaidWithoutWaitingForCollectionFlag(bool initiallyCollected)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();var data = await f.Add("CARRIER-VERIFIED",0,paid:false,earnings:false);
            var order = await db.Orders.SingleAsync(o => o.Id == data.Order.Id);order.Status = "SHIPPING";order.DeliveredAt = null;order.ProtectionExpiresAt = null;
            var shipment = await db.Shipments.SingleAsync(s => s.Id == data.Shipment.Id);shipment.Status = "delivering";shipment.DeliveredAt = null;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();var collected = initiallyCollected;
            var first = initiallyCollected?DateTimeOffset.UtcNow.AddHours(-2):DateTimeOffset.UtcNow.AddDays(-8);first = first.AddTicks(-(first.Ticks%10));
            using var http = new HttpClient(new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(new {code=200,data=new {order_code="CARRIER-VERIFIED",shop_id=123,status="delivered",is_cod_collected=collected,cod_amount=100000,updated_date=first}}),Encoding.UTF8,"application/json") })));
            var service = new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);
            // A caller-supplied old Time must not prematurely expire buyer protection.
            var input = new GhnCallback(123,"CARRIER-VERIFIED","CARRIER-VERIFIED","switch_status","delivered",initiallyCollected?first.AddDays(-20):first);
            await service.CallbackAsync(input,default);db.ChangeTracker.Clear();
            order = await db.Orders.AsNoTracking().SingleAsync();Assert.Equal("COMPLETED",order.Status);Assert.Equal(first,order.CompletedAt);Assert.Equal(first,order.DeliveredAt);Assert.Equal(first.AddDays(7),order.ProtectionExpiresAt);
            var window=await f.Wallet.BuyerReturnWindowAsync(f.Buyer.Id,order.Id,default);Assert.Equal(initiallyCollected,window.CanRequestReturn);
            Assert.Equal("PAID",order.PaymentStatus);
            Assert.Equal(100000,(await db.Shipments.SingleAsync()).CollectedCodAmount);
            Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
            Assert.Equal(!initiallyCollected,await f.Ledger.SettleOneAsync(default));db.ChangeTracker.Clear();
            Assert.False(await f.Ledger.CompleteLegacyDeliveryOneAsync(default));db.ChangeTracker.Clear();
            collected = true;await service.CallbackAsync(input with {Type = "cod",Time = first.AddMinutes(10)},default);db.ChangeTracker.Clear();
            await service.CallbackAsync(input with {Type = "cod",Time = first.AddMinutes(10)},default);
            await service.CallbackAsync(input with {Status = "picked",Time = first.AddMinutes(-10)},default);db.ChangeTracker.Clear();
            order = await db.Orders.AsNoTracking().SingleAsync();Assert.Equal("COMPLETED",order.Status);Assert.Equal(first,order.CompletedAt);Assert.Equal("PAID",order.PaymentStatus);Assert.Equal(first.AddDays(7),order.ProtectionExpiresAt);
            Assert.Equal(1,await db.PaymentTransactions.CountAsync(t => t.EventId == "cod:"+order.Id));Assert.Equal(1,await db.SellerSettlements.CountAsync());
            Assert.False(await f.Ledger.SettleOneAsync(default));Assert.Equal(initiallyCollected?0:95000,(await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default)).Summary.AvailableBalance);
            var collection=Assert.Single(await db.Set<CarrierCodCollection>().ToArrayAsync());Assert.Equal(100000,collection.Amount);Assert.Equal(first,collection.CollectedAt);
            if(initiallyCollected)
            {
                var request=await f.Cases.RequestAsync(f.Buyer.Id,order.Id,"completed-return",new("Yêu cầu hoàn trong bảy ngày sau khi đơn hoàn thành","REFUND_ONLY",[new(data.Item.Id,1)],[f.ReturnProof()]),default);
                Assert.NotEqual(Guid.Empty,request);Assert.Equal("COMPLETED",(await db.Orders.AsNoTracking().SingleAsync()).Status);
                Assert.Equal("PENDING",(await db.Refunds.AsNoTracking().SingleAsync()).Status);
            }
        });
    }
    [Fact]
    public async Task OnlineShipmentNeverCollectsMerchandiseAgainAndFailedCodReturnReleasesHeldInventory()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();var online = await f.Add("ONLINE-SHIP",0,"ONLINE",earnings:false);
            var o = await db.Orders.SingleAsync();o.Status = "CONFIRMED";var s = await db.Shipments.SingleAsync();s.Status = "PENDING";s.TrackingCode = "";s.RequestJson = "{\"cod_amount\":100000,\"payment_type_id\":2}";await db.SaveChangesAsync();db.ChangeTracker.Clear();
            using var http = new HttpClient(new Handler(async r => {
                var json = System.Text.Json.JsonDocument.Parse(await r.Content!.ReadAsStringAsync()).RootElement;
                Assert.Equal(0,json.GetProperty("cod_amount").GetInt32());Assert.Equal(1,json.GetProperty("payment_type_id").GetInt32());
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"code\":200,\"data\":{\"order_code\":\"GHN-ONLINE\"}}",Encoding.UTF8,"application/json") };
            }));
            var orders = TestOrders.Create(f.Repo,f.Config,f.Finance);
            Assert.True(await new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),orders,f.Ledger).CreateOneAsync(default));
            var failed = await f.Add("COD-RETURNED",0,paid:false,earnings:false);o = await db.Orders.SingleAsync(x => x.Id == failed.Order.Id);o.Status = "SHIPPING";o.DeliveredAt = null;o.ProtectionExpiresAt = null;
            s = await db.Shipments.SingleAsync(x => x.Id == failed.Shipment.Id);s.Status = "returned";s.DeliveredAt = null;
            var variant = await db.ProductVariants.SingleAsync();variant.ReservedQuantity = 1;
            db.Add(new InventoryReservation { OrderId = o.Id,VariantId = variant.Id,Quantity = 1,Status = "HELD",ExpiresAt = DateTimeOffset.UtcNow.AddDays(3) });await db.SaveChangesAsync();
            await using (var tx = await f.Repo.BeginTransactionAsync(default)) { await orders.ApplyCarrierStatusAsync(o.Id,"returned",false,default);await tx.CommitAsync(); }
            db.ChangeTracker.Clear();Assert.Equal("RETURNED",(await db.Orders.SingleAsync(x => x.Id == failed.Order.Id)).Status);
            Assert.Equal(0,(await db.ProductVariants.SingleAsync()).ReservedQuantity);Assert.Equal(20,(await db.ProductVariants.SingleAsync()).StockQuantity);
            Assert.Empty(await db.Refunds.ToArrayAsync());Assert.False(await f.Ledger.SettleOneAsync(default));
        });
    }
    [Fact]
    public async Task CompletedRefundDoesNotEraseCarrierReceivableOrBlockLaterRemittance()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();var order = await f.Add("REFUND-BEFORE-COD",3);
            var id = await f.Cases.RequestAsync(f.Buyer.Id,order.Order.Id,"full-return",new("Hoàn tiền do giao sai sản phẩm","REFUND_ONLY",[],[f.ReturnProof()]),default);
            await f.Cases.DecideAsync(f.Owner.Id,f.Shop.Id,id,new("ACCEPT","Xác nhận lỗi và đồng ý hoàn tiền",[]),default);
            await f.SetOriginalRefundStatusAsync(f.Admin.Id,id,new("COMPLETED","FULL-REFUND-BANK",false,"Đã chuyển hoàn thực tế cho khách"),default);db.ChangeTracker.Clear();
            Assert.Equal("REFUNDED",(await db.Payments.SingleAsync()).Status);
            await f.Match(order.Shipment,100000,"LATER-GHN-REMIT",100000);
            Assert.Equal(100000,await db.Set<PlatformReceipt>().SumAsync(r => r.Amount));Assert.False(await f.Ledger.SettleOneAsync(default));
        });
    }
    [Fact]
    public async Task LateOnlineWebhookAccruesBeforePartialRefundAndZeroCreditOrdersCannotStarveWorker()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();var order = await f.Add("LATE-ONLINE",8,"MOMO",paid:false,earnings:false,quantity:3);
            Assert.True(await f.Ledger.CompleteLegacyDeliveryOneAsync(default));db.ChangeTracker.Clear();
            await CaptureOnlineAsync(db,f,order.Payment.Id);
            Assert.Equal(1,await db.SellerSettlements.CountAsync());
            db.ChangeTracker.Clear(); // Each public call represents a separate HTTP request scope.
            var id = await f.Cases.ExceptionAsync(f.Admin.Id,order.Order.Id,"online-partial",new("Hoàn một sản phẩm sai mẫu","REFUND_ONLY",[new(order.Item.Id,1)],[]),default);
            await f.Cases.DecideAsync(f.Owner.Id,f.Shop.Id,id,new("ACCEPT","Đồng ý hoàn tiền một sản phẩm",[]),default);
            await f.SetOriginalRefundStatusAsync(f.Admin.Id,id,new("COMPLETED","ONLINE-PARTIAL-BANK",false,"Đã đối chiếu hoàn tiền khách thực tế"),default);
            var tracked = await db.Orders.SingleAsync();tracked.DeliveredAt = DateTimeOffset.UtcNow.AddDays(-8);tracked.ProtectionExpiresAt = tracked.DeliveredAt.Value.AddDays(7);(await db.Shipments.SingleAsync()).DeliveredAt = tracked.DeliveredAt;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.True(await f.Ledger.SettleOneAsync(default));Assert.Equal(63333.34m,(await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default)).Summary.AvailableBalance);
            var zero = await f.Add("ZERO-MERCHANDISE",3);
            tracked = await db.Orders.SingleAsync(o => o.Id == zero.Order.Id);tracked.TotalAmount = 103000;tracked.ShippingFee = 3000;(await db.Payments.SingleAsync(p => p.Id == zero.Payment.Id)).Amount = 103000;(await db.Shipments.SingleAsync(s => s.Id == zero.Shipment.Id)).CollectedCodAmount = 103000;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            id = await f.Cases.RequestAsync(f.Buyer.Id,zero.Order.Id,"refund-merchandise",new("Hoàn toàn bộ sản phẩm không đúng","REFUND_ONLY",[],[f.ReturnProof()]),default);
            await f.Cases.DecideAsync(f.Owner.Id,f.Shop.Id,id,new("ACCEPT","Đồng ý hoàn tiền toàn bộ sản phẩm",[]),default);
            await f.SetOriginalRefundStatusAsync(f.Admin.Id,id,new("COMPLETED","ZERO-MERCH-REFUND",false,"Đã thực hiện hoàn tiền sản phẩm"),default);
            tracked = await db.Orders.SingleAsync(o => o.Id == zero.Order.Id);tracked.DeliveredAt = DateTimeOffset.UtcNow.AddDays(-9);tracked.ProtectionExpiresAt = tracked.DeliveredAt.Value.AddDays(7);(await db.Shipments.SingleAsync(s => s.Id == zero.Shipment.Id)).DeliveredAt = tracked.DeliveredAt;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await f.Match(zero.Shipment,103000,"ZERO-MERCH-RECEIPT",103000);
            var next = await f.Add("AFTER-ZERO-CREDIT");await f.Match(next.Shipment,100000,"AFTER-ZERO-RECEIPT",100000);
            // All goods were returned. The terminal refunded order needs no
            // zero-money settlement; it must not block the next valid order.
            Assert.True(await f.Ledger.SettleOneAsync(default));Assert.False(await f.Ledger.SettleOneAsync(default));
            Assert.Equal("REFUNDED",(await db.Orders.SingleAsync(o => o.Id == zero.Order.Id)).Status);
            var reversed=await db.SellerSettlements.SingleAsync(s=>s.Id==zero.Settlement!.Id);
            Assert.Equal(0,reversed.NetAmount-reversed.RefundedNet);
            Assert.Empty(await db.Set<ShopLedgerEntry>().Where(e=>e.OrderId==zero.Order.Id&&e.Type=="SETTLEMENT_CREDIT").ToArrayAsync());
        });
    }
}
