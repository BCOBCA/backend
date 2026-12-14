using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task CommerceAuditCodLegacyMultipleWaybillsRequireReviewBeforeAnyCollection()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var data=await f.Add("AUDIT-COD-LEGACY",0,"COD",paid:false,earnings:false);
            await OrderFlowPrepareInTransitAsync(db,data.Order.Id,data.Shipment.Id);
            db.Add(new Shipment{OrderId=data.Order.Id,Carrier="GHN",GhnShopId=123,TrackingCode="AUDIT-COD-OTHER",Status="delivering"});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var at=DateTimeOffset.UtcNow.AddMinutes(-1);
            using var http=new HttpClient(new ReturnShipmentV2Handler(_=>ReturnShipmentV2Response(new{
                order_code="AUDIT-COD-LEGACY",shop_id=123,status="delivered",cod_amount=100000,updated_date=at
            })));
            var service=new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);
            await service.CallbackAsync(new(123,"AUDIT-COD-LEGACY","AUDIT-COD-LEGACY","switch_status","delivered",at),default);db.ChangeTracker.Clear();
            Assert.False(await db.Set<CarrierCodCollection>().AnyAsync());Assert.False(await db.PaymentTransactions.AnyAsync());
            Assert.Equal("SHIPPING",await db.Orders.Select(o=>o.Status).SingleAsync());
            Assert.Single(await db.Set<AfterSalesEvent>().Where(e=>e.Action=="COD_DELIVERY_AMOUNT_MISMATCH").ToArrayAsync());
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(40000)]
    [InlineData(120000)]
    public async Task CommerceAuditCodDeliveryRequiresFullAmountOrCreatesReviewWithoutPartialCollection(int reported)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var data=await f.Add("AUDIT-COD-FULL",0,"COD",paid:false,earnings:false);
            await OrderFlowPrepareInTransitAsync(db,data.Order.Id,data.Shipment.Id);
            var amount=reported;var at=DateTimeOffset.UtcNow.AddMinutes(-1);
            using var http=new HttpClient(new ReturnShipmentV2Handler(_=>ReturnShipmentV2Response(new{
                order_code="AUDIT-COD-FULL",shop_id=123,status="delivered",cod_amount=amount,updated_date=at
            })));
            var service=new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);
            var callback=new GhnCallback(123,"AUDIT-COD-FULL","AUDIT-COD-FULL","switch_status","delivered",at);
            await service.CallbackAsync(callback,default);db.ChangeTracker.Clear();
            await service.CallbackAsync(callback,default);db.ChangeTracker.Clear();
            Assert.False(await db.Set<CarrierCodCollection>().AnyAsync());
            Assert.False(await db.PaymentTransactions.AnyAsync());
            Assert.Equal("PENDING",await db.Payments.Select(p=>p.Status).SingleAsync());
            Assert.Equal("SHIPPING",await db.Orders.Select(o=>o.Status).SingleAsync());
            Assert.Single(await db.Set<AfterSalesEvent>().Where(e=>e.OrderId==data.Order.Id&&e.Action=="COD_DELIVERY_AMOUNT_MISMATCH").ToArrayAsync());
            Assert.Equal(20,await db.ProductVariants.Select(v=>v.StockQuantity).SingleAsync());
            amount=100000;at=at.AddSeconds(1);
            await service.CallbackAsync(callback with{Time=at},default);db.ChangeTracker.Clear();
            await service.CallbackAsync(callback with{Time=at},default);db.ChangeTracker.Clear();
            Assert.Equal("COMPLETED",await db.Orders.Select(o=>o.Status).SingleAsync());
            Assert.Equal("PAID",await db.Payments.Select(p=>p.Status).SingleAsync());
            Assert.Equal(100000,await db.Set<CarrierCodCollection>().Select(c=>c.Amount).SingleAsync());
            Assert.Single(await db.PaymentTransactions.ToArrayAsync());
            Assert.False(await db.Set<PlatformReceipt>().AnyAsync());
        });
    }
}
