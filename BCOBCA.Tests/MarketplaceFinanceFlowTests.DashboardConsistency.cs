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
    [InlineData(false)]
    [InlineData(true)]
    public async Task DashboardExcludesInternallyCompletedCodUntilAuthenticatedPaymentEvidence(bool legacyEvidence)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var data=await f.Add("DASHBOARD-INTERNAL-COD",0,paid:false,earnings:false);
            var order=await db.Orders.SingleAsync();order.Status="COMPLETED";order.Subtotal=95000;order.ShippingFee=42900;order.TotalAmount=137900;
            var payment=await db.Payments.SingleAsync();payment.Amount=137900;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var from=today.AddDays(-3);
            var dashboard=new AdminDashboardService(f.Repo);
            var result=await dashboard.GetAsync(f.Admin.Id,from,today,default);
            Assert.Equal(1,result.Orders.Value);Assert.Equal(1,result.Statuses.Single(s=>s.Key=="completed").Count);
            Assert.Equal(0,result.Gmv.Value);Assert.All(result.TradingDaily,d=>Assert.Equal(0,d.Gmv));Assert.Empty(result.TopProducts);
            Assert.Equal(0,(await f.Reports.OverviewAsync(f.Admin.Id,new FinancePeriod(from,today),default)).Period["customerPaid"]);

            // A manually set payment flag still cannot stand in for GHN collection evidence.
            order=await db.Orders.SingleAsync();order.PaymentStatus="PAID";
            payment=await db.Payments.SingleAsync();payment.Status="PAID";payment.PaidAt=DateTimeOffset.UtcNow;
            // Fixture already has a seller row; record a fee to guard dashboard revenue too.
            var seller=await db.SellerOrders.SingleAsync();
            db.Add(new SellerSettlement{SellerOrderId=seller.Id,StoreId=f.Shop.Id,BrandId=f.Brand.Id,GrossAmount=95000,FeeAmount=4750,NetAmount=90250,Status="PENDING",CreatedAt=DateTimeOffset.UtcNow,SettledAt=DateTimeOffset.UtcNow});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            result=await dashboard.GetAsync(f.Admin.Id,from,today,default);
            Assert.Equal(0,result.Gmv.Value);Assert.Equal(0,result.PlatformRevenue.Value);Assert.Empty(result.TopProducts);

            if (legacyEvidence)
            {
                (await db.Shipments.SingleAsync()).CollectedCodAmount=137900;
                db.Add(new ShipmentEvent{ShipmentId=data.Shipment.Id,Type="switch_status",Status="delivered",OccurredAt=DateTimeOffset.UtcNow});
            }
            else db.Add(new CarrierCodCollection{ShipmentId=data.Shipment.Id,Amount=137900,CollectedAt=DateTimeOffset.UtcNow});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            result=await dashboard.GetAsync(f.Admin.Id,from,today,default);
            Assert.Equal(95000,result.Gmv.Value);Assert.Equal(4750,result.PlatformRevenue.Value);Assert.Single(result.TopProducts);
            Assert.Equal(result.Gmv.Value,result.TradingDaily.Sum(d=>d.Gmv));
            Assert.Equal(95000,result.TradingDaily.Single(d=>d.Date==CommerceRules.VietnamDate(order.CreatedAt)).Gmv);
            Assert.Equal(137900,(await f.Reports.OverviewAsync(f.Admin.Id,new FinancePeriod(from,today),default)).Period["customerPaid"]);
            Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
        });
    }
}
