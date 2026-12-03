using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Theory]
    [InlineData("delivered", true, 0, false, 0)]
    [InlineData("DELIVERED", true, 0, false, 0)]
    [InlineData("delivering", true, 0, false, 0)]
    [InlineData("delivered", false, 0, false, 0)]
    [InlineData("delivered", true, 30000, false, 30000)]
    [InlineData("delivered", true, 100000, false, 100000)]
    [InlineData("delivered", true, 0, true, 30000)]
    public async Task LegacyCodRequiresCollectedAmountEvidenceAndNeverInventsBankCash(string status, bool paid, int recordedAmount, bool hasLedger, int expected)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var data=await f.Add("LEGACY-DELIVERED-COD",0,paid:paid,earnings:false);
            var shipment=await db.Shipments.SingleAsync();shipment.Status=status;shipment.CollectedCodAmount=recordedAmount;
            if(status=="delivering")shipment.DeliveredAt=null;
            if(hasLedger)db.Add(new CarrierCodCollection{ShipmentId=shipment.Id,Amount=30000,CollectedAt=shipment.DeliveredAt!.Value});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var day=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var q=new FinancePeriod(day,day);
            var summary=await f.Reports.InsightsAsync(f.Admin.Id,q,default);
            var customerPayment=expected;
            Assert.Equal(customerPayment,summary.Overview.Period["codCollected"]);
            Assert.Equal(customerPayment,summary.Overview.Period["customerPaid"]);
            Assert.Equal(paid?100000-expected:0,summary.Overview.Period["codPaidUnverified"]);
            Assert.Equal(expected,summary.Overview.Balances["codReceivable"]);
            Assert.Equal(0,summary.Overview.Period["cashIncoming"]);
            if(expected==100000)Assert.DoesNotContain(summary.Alerts,a=>a.Key=="COD_EVIDENCE");
            var details=await f.Reports.RecordsAsync(f.Admin.Id,"COD_PAYMENTS",q,default);
            Assert.Equal(customerPayment,details.Items.Sum(r=>r.Amount));
            Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
            Assert.Equal(hasLedger?1:0,await db.Set<CarrierCodCollection>().CountAsync());
        });
    }

    [Theory]
    [InlineData("COD", false, true, 0)]
    [InlineData("COD", true, true, 0)]
    [InlineData("COD", false, false, 0)]
    [InlineData("MOMO", false, true, 0)]
    public async Task LegacyCollectionUsesDeliveryDateAndDoesNotDuplicateAcrossShipments(string method, bool multipleShipments, bool hasDeliveryDate, int expected)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var data=await f.Add("LEGACY-COD-DATE",2,method,earnings:false);
            var shipment=await db.Shipments.SingleAsync();shipment.CollectedCodAmount=0;
            var deliveredAt=shipment.DeliveredAt!.Value;
            if(!hasDeliveryDate)shipment.DeliveredAt=null;
            if(multipleShipments)db.Add(new Shipment{OrderId=data.Order.Id,Carrier="GHN",TrackingCode="SECOND-SHIPMENT",Status="delivered",DeliveredAt=deliveredAt});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var day=CommerceRules.VietnamDate(deliveredAt);var q=new FinancePeriod(day,day);
            var overview=await f.Reports.OverviewAsync(f.Admin.Id,q,default);
            var customerPayment=expected;
            Assert.Equal(customerPayment,overview.Period["codCollected"]);
            Assert.Equal(expected,overview.Balances["codReceivable"]);
            Assert.Equal(0,overview.Period["cashIncoming"]);
            var prior=await f.Reports.OverviewAsync(f.Admin.Id,new FinancePeriod(day.AddDays(-1),day.AddDays(-1)),default);
            Assert.Equal(0,prior.Period["codCollected"]);Assert.Equal(0,prior.Balances["codReceivable"]);
            var after=await f.Reports.OverviewAsync(f.Admin.Id,new FinancePeriod(day.AddDays(1),day.AddDays(1)),default);
            Assert.Equal(0,after.Period["codCollected"]);Assert.Equal(expected,after.Balances["codReceivable"]);
        });
    }
}
