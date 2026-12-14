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
    [InlineData("COD", 0)]
    [InlineData("COD", 25000)]
    [InlineData("MOMO", 0)]
    [InlineData("MOMO", 25000)]
    public async Task VerifiedDeliveryAutomaticallyRecordsCarrierServiceFeesOnce(string method,int voucher)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var data=await f.Add("AUTO-FEE",0,method,paid:method!="COD",earnings:false);
            var order=await db.Orders.SingleAsync();order.Status="SHIPPING";order.DeliveredAt=null;order.ProtectionExpiresAt=null;
            order.ShippingFee=32000;order.ShippingDiscountAmount=voucher;order.TotalAmount=132000-voucher;
            (await db.Payments.SingleAsync()).Amount=order.TotalAmount;
            var shipment=await db.Shipments.SingleAsync();shipment.Status="delivering";shipment.DeliveredAt=null;
            var charge=new ShippingCharge{ShipmentId=shipment.Id,StoreId=f.Shop.Id,EstimatedAmount=32000,Reference="estimate:"+shipment.Id};db.Add(charge);
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var at=DateTimeOffset.UtcNow.AddHours(-1);at=at.AddTicks(-(at.Ticks%10));
            using var http=new HttpClient(new Handler(r=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(
                r.RequestUri!.AbsolutePath.EndsWith("/soc")
                    ?JsonSerializer.Serialize(new{code=200,data=new{order_code="AUTO-FEE",detail=new{main_service=32000,insurance=0,total=32000}}})
                    :JsonSerializer.Serialize(new{code=200,data=new{order_code="AUTO-FEE",shop_id=123,status="delivered",cod_amount=method=="COD"?132000-voucher:0,updated_date=at}}),Encoding.UTF8,"application/json")})));
            var service=new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);
            var callback=new GhnCallback(123,"AUTO-FEE","AUTO-FEE","switch_status","delivered",at);
            await service.CallbackAsync(callback,default);db.ChangeTracker.Clear();
            await service.CallbackAsync(callback,default);db.ChangeTracker.Clear();
            Assert.Equal(32000,(await db.Set<ShippingCharge>().SingleAsync()).ActualAmount);
            var fee=await ShippingChargeRules.Fees(f.Repo).SingleAsync();
            Assert.True(fee.ActualInvoice);Assert.Equal(32000,fee.Amount);Assert.Equal(voucher,fee.PlatformCost);Assert.Equal(32000-voucher,fee.CustomerCost);
            Assert.Single(await db.Set<ShippingChargeEvent>().Where(e=>e.Kind=="INVOICE").ToArrayAsync());
            Assert.All(await db.Set<ShippingChargeEvent>().ToArrayAsync(),e=>Assert.Null(e.ActorAccountId));
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            var report=await f.Reports.OverviewAsync(f.Admin.Id,new FinancePeriod(today.AddDays(-2),today),default);
            Assert.Equal(0,report.Balances["shippingInvoicePendingCount"]);Assert.Equal(32000,report.Balances["carrierPayable"]);
            Assert.Equal(132000-voucher,report.Period["customerPaid"]);
            Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());Assert.Empty(await db.Set<CarrierFeePayment>().ToArrayAsync());
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(40000)]
    public async Task FeeFailureKeepsDeliveryAndWorkerRechecksProviderBeforeRetry(int actualFee)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var data=await f.Add("FEE-RETRY",0,paid:false,earnings:false);
            var order=await db.Orders.SingleAsync();order.Status="SHIPPING";order.DeliveredAt=null;order.ProtectionExpiresAt=null;
            order.ShippingFee=32000;order.TotalAmount=132000;(await db.Payments.SingleAsync()).Amount=132000;
            var shipment=await db.Shipments.SingleAsync();shipment.Status="delivering";shipment.DeliveredAt=null;
            db.Add(new ShippingCharge{ShipmentId=shipment.Id,StoreId=f.Shop.Id,EstimatedAmount=32000,Reference="estimate:"+shipment.Id});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var at=DateTimeOffset.UtcNow.AddHours(-1);at=at.AddTicks(-(at.Ticks%10));
            var feeAvailable=false;var providerDelivered=true;var feeCalls=0;
            using var http=new HttpClient(new Handler(r=>{
                if(r.RequestUri!.AbsolutePath.EndsWith("/soc"))
                {
                    feeCalls++;
                    return Task.FromResult(new HttpResponseMessage(feeAvailable?HttpStatusCode.OK:HttpStatusCode.ServiceUnavailable){Content=new StringContent(JsonSerializer.Serialize(new{code=200,data=new{order_code="FEE-RETRY",detail=new{main_service=actualFee,total=actualFee}}}))});
                }
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(new{code=200,data=new{order_code="FEE-RETRY",shop_id=123,status=providerDelivered?"delivered":"ready_to_pick",cod_amount=132000,updated_date=at}}))});
            }));
            var service=new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);
            await service.CallbackAsync(new(123,"FEE-RETRY","FEE-RETRY","switch_status","delivered",at),default);db.ChangeTracker.Clear();
            Assert.Equal("COMPLETED",(await db.Orders.SingleAsync()).Status);Assert.Equal("PAID",(await db.Payments.SingleAsync()).Status);
            Assert.Null((await db.Set<ShippingCharge>().SingleAsync()).ActualAmount);Assert.Equal(1,feeCalls);
            Assert.False(await service.SyncOneDeliveredFeeAsync(default));
            async Task MakeDue()
            {
                var row=await db.Shipments.SingleAsync();row.NextAttemptAt=DateTimeOffset.UtcNow.AddMinutes(-1);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            }
            await MakeDue();providerDelivered=false;feeAvailable=true;
            Assert.True(await service.SyncOneDeliveredFeeAsync(default));db.ChangeTracker.Clear();
            Assert.Equal(1,feeCalls);Assert.Null((await db.Set<ShippingCharge>().SingleAsync()).ActualAmount);
            await MakeDue();providerDelivered=true;
            Assert.True(await service.SyncOneDeliveredFeeAsync(default));db.ChangeTracker.Clear();
            var fee=await ShippingChargeRules.Fees(f.Repo).SingleAsync();Assert.Equal(actualFee,fee.Amount);Assert.Equal(Math.Min(32000,actualFee),fee.CustomerCost);
            Assert.Equal(Math.Max(0,actualFee-32000),fee.UnassignedCost);Assert.Equal(0,fee.PlatformCost);
            Assert.Single(await db.Set<ShippingChargeEvent>().Where(e=>e.Kind=="INVOICE").ToArrayAsync());
            Assert.False(await service.SyncOneDeliveredFeeAsync(default));Assert.Equal(2,feeCalls);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LateActualFeePostsInOpenMonthAndLeavesClosedMonthUnchanged(bool carrierOnly)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var data=await f.Add("FEE-CLOSED-MONTH",40,"MOMO",earnings:false);
            var order=await db.Orders.SingleAsync();order.ShippingFee=32000;order.TotalAmount=132000;(await db.Payments.SingleAsync()).Amount=132000;
            var oldDay=CommerceRules.VietnamDate(order.DeliveredAt!.Value);var month=new DateOnly(oldDay.Year,oldDay.Month,1);
            db.Add(new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,EstimatedAmount=32000,Reference="estimate:"+data.Shipment.Id,CreatedAt=order.CreatedAt});
            if(carrierOnly)db.Add(new CarrierMonthlyClosing{Month=month,ClosedByAccountId=f.Admin.Id});
            else db.Add(new ClosedFinancePeriod{Month=month,ClosedByAccountId=f.Admin.Id,Reference="CLOSE-FEE-TEST",Reason="Closed month test"});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            using var http=new HttpClient(new Handler(r=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(
                r.RequestUri!.AbsolutePath.EndsWith("/soc")
                    ?JsonSerializer.Serialize(new{code=200,data=new{order_code="FEE-CLOSED-MONTH",detail=new{main_service=32000,total=32000}}})
                    :JsonSerializer.Serialize(new{code=200,data=new{order_code="FEE-CLOSED-MONTH",shop_id=123,status="delivered",cod_amount=0,updated_date=data.Order.DeliveredAt}}))})));
            var service=new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);
            Assert.True(await service.SyncOneDeliveredFeeAsync(default));db.ChangeTracker.Clear();
            var invoice=await db.Set<ShippingChargeEvent>().SingleAsync(e=>e.Kind=="INVOICE");
            Assert.Equal(CommerceRules.VietnamDate(DateTimeOffset.UtcNow),CommerceRules.VietnamDate(invoice.OccurredAt));
            Assert.Contains("\"PostedAsAdjustment\":true",invoice.DetailsJson);Assert.Null(invoice.ActorAccountId);
            var oldEnd=new DateTimeOffset(month.AddMonths(1).ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(7)).ToUniversalTime();
            Assert.Equal(0,await ShippingChargeRules.Movements(f.Repo).Where(e=>e.At<oldEnd).SumAsync(e=>e.Amount));
            Assert.Equal(32000,(await ShippingChargeRules.Fees(f.Repo).SingleAsync()).Amount);
            if(carrierOnly){var position=await f.Reports.CarrierMonthlyPositionAsync(f.Admin.Id,default);Assert.Equal(0,position.ClosedFees);Assert.Equal(32000,position.CurrentFees);}
        });
    }

    [Theory]
    [InlineData("NONE")]
    [InlineData("COMPLAINT")]
    [InlineData("MANUAL_INVOICE")]
    public async Task LateCodAllocatesExistingInvoiceOnceWithoutMovingDeliveryFeeDate(string intervention)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var data=await f.Add("FEE-LATE-COD",0,paid:false,earnings:false);
            var first=DateTimeOffset.UtcNow.AddDays(-2);first=first.AddTicks(-(first.Ticks%10));var updated=first;var cod=0;
            // Historical delivered records can lack persisted COD evidence. New
            // callbacks must collect the full amount; this fixture repairs history.
            var order=await db.Orders.SingleAsync();order.Status="COMPLETED";order.DeliveredAt=first;order.CompletedAt=first;order.ProtectionExpiresAt=first.AddDays(7);
            order.ShippingFee=32000;order.ShippingDiscountAmount=25000;order.TotalAmount=107000;(await db.Payments.SingleAsync()).Amount=107000;
            var shipment=await db.Shipments.SingleAsync();shipment.Status="delivered";shipment.DeliveredAt=first;shipment.ProviderUpdatedAt=first;
            db.Add(new ShipmentEvent{ShipmentId=shipment.Id,Type="switch_status",Status="delivered",OccurredAt=first});
            db.Add(new ShippingCharge{ShipmentId=shipment.Id,StoreId=f.Shop.Id,EstimatedAmount=32000,Reference="estimate:"+shipment.Id});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            using var http=new HttpClient(new Handler(r=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(
                r.RequestUri!.AbsolutePath.EndsWith("/soc")
                    ?JsonSerializer.Serialize(new{code=200,data=new{order_code="FEE-LATE-COD",detail=new{main_service=32000,total=32000}}})
                    :JsonSerializer.Serialize(new{code=200,data=new{order_code="FEE-LATE-COD",shop_id=123,status="delivered",cod_amount=cod,updated_date=updated}}))})));
            var service=new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);
            var callback=new GhnCallback(123,"FEE-LATE-COD","FEE-LATE-COD","switch_status","delivered",first);
            Assert.True(await service.SyncOneDeliveredFeeAsync(default));db.ChangeTracker.Clear();
            Assert.Equal(32000,(await ShippingChargeRules.Fees(f.Repo).SingleAsync()).UnassignedCost);
            var original=await db.Set<ShippingChargeEvent>().SingleAsync(e=>e.Kind=="INVOICE");Assert.Equal(first,original.OccurredAt);
            if(intervention=="COMPLAINT")
            {
                db.Add(new OrderComplaint{OrderId=order.Id,UserId=f.Buyer.Id,Subject="Pending delivery complaint",Status="OPEN"});
                await db.SaveChangesAsync();db.ChangeTracker.Clear();
            }
            if(intervention=="MANUAL_INVOICE")
            {
                var charge=await db.Set<ShippingCharge>().SingleAsync();
                await f.Ledger.AdjustShippingInvoiceAsync(f.Admin.Id,charge.Id,new(Guid.NewGuid(),32000,DateTimeOffset.UtcNow,"MANUAL-FEE-INVOICE","MANUAL-EVIDENCE","Manually reviewed invoice",original.Id),default);
                db.ChangeTracker.Clear();
            }
            cod=107000;updated=first.AddDays(1);
            await service.CallbackAsync(callback with{Type="cod",Time=updated},default);db.ChangeTracker.Clear();
            await service.CallbackAsync(callback with{Type="cod",Time=updated},default);db.ChangeTracker.Clear();
            if(intervention!="NONE")
            {
                Assert.Equal(32000,(await ShippingChargeRules.Fees(f.Repo).SingleAsync()).UnassignedCost);
                Assert.False(await service.SyncOneDeliveredFeeAsync(default));
                if(intervention=="MANUAL_INVOICE")
                {
                    Assert.Empty(await db.Set<ShippingChargeEvent>().Where(e=>e.Kind=="LIABILITY").ToArrayAsync());return;
                }
                (await db.Set<OrderComplaint>().SingleAsync()).Status="REJECTED";await db.SaveChangesAsync();db.ChangeTracker.Clear();
                Assert.True(await service.SyncOneDeliveredFeeAsync(default));db.ChangeTracker.Clear();
            }
            var fee=await ShippingChargeRules.Fees(f.Repo).SingleAsync();Assert.Equal(32000,fee.Amount);Assert.Equal(7000,fee.CustomerCost);Assert.Equal(25000,fee.PlatformCost);Assert.Equal(0,fee.UnassignedCost);
            Assert.Equal(first,(await db.Set<ShippingChargeEvent>().SingleAsync(e=>e.Kind=="INVOICE")).OccurredAt);
            Assert.Single(await db.Set<ShippingChargeEvent>().Where(e=>e.Kind=="LIABILITY").ToArrayAsync());
            Assert.False(await service.SyncOneDeliveredFeeAsync(default));
        });
    }

    [Fact]
    public async Task ConcurrentFeeWorkersCannotPostTwoInvoices()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var data=await f.Add("FEE-CONCURRENT",0,"MOMO",earnings:false);
            (await db.Orders.SingleAsync()).ShippingFee=32000;
            db.Add(new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,EstimatedAmount=32000,Reference="estimate:"+data.Shipment.Id});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            using var http=new HttpClient(new Handler(r=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(
                r.RequestUri!.AbsolutePath.EndsWith("/soc")
                    ?JsonSerializer.Serialize(new{code=200,data=new{order_code="FEE-CONCURRENT",detail=new{main_service=32000,total=32000}}})
                    :JsonSerializer.Serialize(new{code=200,data=new{order_code="FEE-CONCURRENT",shop_id=123,status="delivered",cod_amount=0,updated_date=data.Order.DeliveredAt}}))})));
            async Task Attempt()
            {
                await using var other=new ApplicationDbContext(options);var worker=new Fixture(other);
                var service=new GhnFulfillmentService(worker.Repo,new GhnQuoteClient(http,worker.Config),TestOrders.Create(worker.Repo,worker.Config,worker.Finance),worker.Ledger);
                try{await service.SyncOneDeliveredFeeAsync(default);}
                catch(Exception ex) when(DatabaseConflicts.IsConcurrency(ex)){}
            }
            await Task.WhenAll(Attempt(),Attempt());db.ChangeTracker.Clear();
            Assert.Single(await db.Set<ShippingChargeEvent>().Where(e=>e.Kind=="INVOICE").ToArrayAsync());
            Assert.Equal(32000,(await ShippingChargeRules.Fees(f.Repo).SingleAsync()).Amount);
        });
    }
}
