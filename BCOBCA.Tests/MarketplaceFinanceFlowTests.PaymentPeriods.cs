using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task CodCustomerPaymentCountsEachVerifiedShipmentAmountOnce()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("MULTI-SHIPMENT-PAYMENT",0,paid:false,earnings:false);
            var second=new Shipment{OrderId=data.Order.Id,Carrier="GHN",TrackingCode="SECOND-PAYMENT-SHIPMENT",Status="delivering"};db.Add(second);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var day=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var q=new FinancePeriod(day,day);
            Assert.Equal(0,(await f.Reports.OverviewAsync(f.Admin.Id,q,default)).Period["customerPaid"]);
            db.Add(new CarrierCodCollection{ShipmentId=data.Shipment.Id,Amount=30000,CollectedAt=DateTimeOffset.UtcNow});await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.Equal(30000,(await f.Reports.OverviewAsync(f.Admin.Id,q,default)).Period["customerPaid"]);
            second=await db.Shipments.SingleAsync(s=>s.Id==second.Id);second.Status="delivered";second.DeliveredAt=DateTimeOffset.UtcNow;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.Equal(30000,(await f.Reports.OverviewAsync(f.Admin.Id,q,default)).Period["customerPaid"]);
            db.Add(new CarrierCodCollection{ShipmentId=second.Id,Amount=70000,CollectedAt=second.DeliveredAt!.Value});await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.Equal(100000,(await f.Reports.OverviewAsync(f.Admin.Id,q,default)).Period["customerPaid"]);
            Assert.Equal(2,(await f.Reports.RecordsAsync(f.Admin.Id,"COD_PAYMENTS",q,default)).Items.Count);
            second=await db.Shipments.SingleAsync(s=>s.Id==second.Id);second.Status="cancel";second.DeliveredAt=null;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.Equal(100000,(await f.Reports.OverviewAsync(f.Admin.Id,q,default)).Period["customerPaid"]);
            Assert.Equal(2,await db.Set<CarrierCodCollection>().CountAsync());Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(30000)]
    [InlineData(42900)]
    public async Task CustomerCodPaymentIncludesNetShippingAndStaysInCollectionPeriodDespiteLateSettlement(int shippingDiscount)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var data=await f.Add("COD-PAYMENT-PERIOD",0,paid:false,earnings:false);
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var first=new DateOnly(today.Year,today.Month,1);
            var start=new DateTimeOffset(first.ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(7)).ToUniversalTime();var delivered=start.AddHours(1);
            var order=await db.Orders.SingleAsync();order.CreatedAt=start.AddDays(-1);order.Status="COMPLETED";order.DeliveredAt=delivered;order.ProtectionExpiresAt=delivered.AddDays(7);
            order.Subtotal=95000;order.ShippingFee=42900;order.ShippingDiscountAmount=shippingDiscount;order.TotalAmount=137900-shippingDiscount;
            var payment=await db.Payments.SingleAsync();payment.CreatedAt=order.CreatedAt;payment.Amount=order.TotalAmount;
            var shipment=await db.Shipments.SingleAsync();shipment.DeliveredAt=delivered;
            db.Add(new CarrierCodCollection{ShipmentId=shipment.Id,Amount=order.TotalAmount,CollectedAt=delivered});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var q=new FinancePeriod(first,first);var expected=137900-shippingDiscount;
            var overview=await f.Reports.OverviewAsync(f.Admin.Id,q,default);
            Assert.Equal(expected,overview.Period["customerPaid"]);Assert.Equal(expected,overview.Period["codCollected"]);Assert.Equal(0,overview.Period["onlinePaid"]);Assert.Equal(0,overview.Period["cashIncoming"]);
            var detail=Assert.Single((await f.Reports.RecordsAsync(f.Admin.Id,"COD_PAYMENTS",q,default)).Items);
            Assert.Equal(expected,detail.Amount);Assert.Equal(delivered,detail.CreatedAt);
            var previous=await f.Reports.OverviewAsync(f.Admin.Id,new(first.AddMonths(-1),first.AddDays(-1)),default);Assert.Equal(0,previous.Period["customerPaid"]);
            Assert.Equal("PENDING",(await db.Payments.SingleAsync()).Status);Assert.Single(await db.Set<CarrierCodCollection>().ToArrayAsync());
            order=await db.Orders.SingleAsync();order.ProtectionExpiresAt=DateTimeOffset.UtcNow.AddMinutes(-1);order.SettledAt=DateTimeOffset.UtcNow;
            payment=await db.Payments.SingleAsync();payment.Status="PAID";payment.PaidAt=DateTimeOffset.UtcNow;
            shipment=await db.Shipments.SingleAsync();shipment.CollectedCodAmount=expected;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var after=await f.Reports.OverviewAsync(f.Admin.Id,q,default);Assert.Equal(expected,after.Period["customerPaid"]);
            Assert.Single((await f.Reports.RecordsAsync(f.Admin.Id,"COD_PAYMENTS",q,default)).Items);
            if(today>first){var late=await f.Reports.OverviewAsync(f.Admin.Id,new(today,today),default);Assert.Equal(0,late.Period["customerPaid"]);}
        });
    }

    [Fact]
    public async Task OnlineCustomerPaymentUsesPaidDateBeforeDeliveryAndPreservesGrossAfterRefund()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();await f.Add("ONLINE-PAYMENT-PERIOD",0,"MOMO",earnings:false);
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var first=new DateOnly(today.Year,today.Month,1);
            var start=new DateTimeOffset(first.ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(7)).ToUniversalTime();
            var order=await db.Orders.SingleAsync();order.CreatedAt=start.AddDays(-1);order.Status="SHIPPING";order.DeliveredAt=null;order.ProtectionExpiresAt=null;order.ShippingFee=42900;order.TotalAmount=142900;
            var payment=await db.Payments.SingleAsync();payment.CreatedAt=order.CreatedAt;payment.Amount=order.TotalAmount;payment.PaidAt=start.AddHours(1);
            var shipment=await db.Shipments.SingleAsync();shipment.Status="delivering";shipment.DeliveredAt=null;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();var q=new FinancePeriod(first,first);
            foreach(var status in new[]{"PAID","PARTIALLY_REFUNDED","REFUNDED"}){
                payment=await db.Payments.SingleAsync();payment.Status=status;await db.SaveChangesAsync();db.ChangeTracker.Clear();
                var overview=await f.Reports.OverviewAsync(f.Admin.Id,q,default);
                Assert.Equal(142900,overview.Period["customerPaid"]);Assert.Equal(142900,overview.Period["onlinePaid"]);Assert.Equal(0,overview.Period["codCollected"]);Assert.Equal(0,overview.Period["cashIncoming"]);
                Assert.Equal(142900,Assert.Single((await f.Reports.RecordsAsync(f.Admin.Id,"ONLINE_PAYMENTS",q,default)).Items).Amount);
            }
        });
    }

    [Theory]
    [InlineData("COD",-1,true)]
    [InlineData("COD",0,false)]
    [InlineData("MOMO",-1,true)]
    [InlineData("MOMO",0,false)]
    public async Task CustomerPaymentPeriodsUseVietnamMidnight(string method,int seconds,bool previousMonth)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();await f.Add("VIETNAM-PAYMENT-BOUNDARY",0,method,paid:method!="COD",earnings:false);
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var first=new DateOnly(today.Year,today.Month,1);
            var moment=new DateTimeOffset(first.ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(7)).ToUniversalTime().AddSeconds(seconds);
            if(method=="COD"){
                (await db.Orders.SingleAsync()).DeliveredAt=moment;var shipment=await db.Shipments.SingleAsync();shipment.DeliveredAt=moment;
                db.Add(new CarrierCodCollection{ShipmentId=shipment.Id,Amount=100000,CollectedAt=moment});
            }
            else (await db.Payments.SingleAsync()).PaidAt=moment;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var prior=await f.Reports.OverviewAsync(f.Admin.Id,new(first.AddMonths(-1),first.AddDays(-1)),default);
            var current=await f.Reports.OverviewAsync(f.Admin.Id,new(first,today),default);
            Assert.Equal(previousMonth?100000:0,prior.Period["customerPaid"]);Assert.Equal(previousMonth?0:100000,current.Period["customerPaid"]);
        });
    }
}
