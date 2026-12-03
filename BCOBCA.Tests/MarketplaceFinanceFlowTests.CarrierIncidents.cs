using System.Net;
using System.Text;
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
    [InlineData("lost")]
    [InlineData("damage")]
    public async Task CarrierIncidentRequiresAuthenticatedStateAndCreatesOneReviewWithoutInventingMoney(string status)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("CARRIER-INCIDENT",0,"MOMO",paid:true,earnings:false);
            var order=await db.Orders.SingleAsync();order.Status="SHIPPING";order.DeliveredAt=null;order.ProtectionExpiresAt=null;
            var shipment=await db.Shipments.SingleAsync();shipment.Status="delivering";shipment.DeliveredAt=null;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var actual="delivering";var at=DateTimeOffset.UtcNow.AddMinutes(-1);
            using var http=new HttpClient(new Handler(_=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(new{code=200,data=new{order_code=data.Shipment.TrackingCode,shop_id=123,status=actual,is_cod_collected=false,cod_amount=0,updated_date=at}}),Encoding.UTF8,"application/json")})));
            var service=new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);
            var callback=new GhnCallback(123,data.Shipment.TrackingCode,data.Order.OrderCode,"switch_status",status,at);
            await Assert.ThrowsAsync<BusinessException>(()=>service.CallbackAsync(callback,default));db.ChangeTracker.Clear();Assert.Empty(await db.Set<OrderComplaint>().ToArrayAsync());
            actual=status;await service.CallbackAsync(callback,default);db.ChangeTracker.Clear();await service.CallbackAsync(callback,default);db.ChangeTracker.Clear();
            var incident=Assert.Single(await db.Set<OrderComplaint>().ToArrayAsync());Assert.Equal("OPEN",incident.Status);Assert.Equal("SHIPPING",(await db.Orders.SingleAsync()).Status);Assert.False(await f.Ledger.SettleOneAsync(default));
            Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());Assert.Empty(await db.Set<ShopLedgerEntry>().ToArrayAsync());Assert.Empty(await db.Refunds.ToArrayAsync());Assert.Empty(await db.Set<CarrierCompensation>().ToArrayAsync());
        });
    }
}
