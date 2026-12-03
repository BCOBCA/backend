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
    [InlineData(true)]
    [InlineData(false)]
    public async Task FundingReviewCannotRewriteAlreadyEarnedAmountsBeforeWalletSettlement(bool verified)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("EARNED-FUNDING-IMMUTABLE",0);
            if(!verified){db.RemoveRange(await db.Set<ShipmentEvent>().ToArrayAsync());db.RemoveRange(await db.Set<AuditLog>().Where(a=>a.Action=="ORIGINAL_FUNDING_CAPTURED").ToArrayAsync());}
            (await db.Orders.SingleAsync()).FinanceReviewRequired=true;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var review=await f.Ledger.FundingAsync(f.Admin.Id,data.Order.Id,default);Assert.Equal(!verified,review.CanReviewFunding);
            var input=new FundingReviewInput([new(data.Item.Id,0)],"NO-HISTORY-REWRITE","Requires a linked adjustment, not rewriting the original fee");
            if(verified)await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.ReviewFundingAsync(f.Admin.Id,data.Order.Id,input,default));
            else await f.Ledger.ReviewFundingAsync(f.Admin.Id,data.Order.Id,input,default);
            db.ChangeTracker.Clear();
            Assert.Equal(5000,(await db.SellerSettlements.SingleAsync()).FeeAmount);
        });
    }

    [Fact]
    public async Task LaterExcessCollectionCannotMoveTheFirstEarnedFeeIntoAnotherPeriod()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("COD-EXCESS-EARNED");
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var first=new DateOnly(today.Year,today.Month,1);
            var boundary=new DateTimeOffset(first.ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(7)).ToUniversalTime();var original=boundary.AddDays(-1);
            (await db.Orders.SingleAsync()).DeliveredAt=original;(await db.Payments.SingleAsync()).PaidAt=original;
            db.Add(new CarrierCodCollection{ShipmentId=data.Shipment.Id,Amount=100000,CollectedAt=original});await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.Equal(5000,(await f.Reports.OverviewAsync(f.Admin.Id,new(first.AddMonths(-1),first.AddDays(-1)),default)).Period["platformFee"]);
            var replacement=new Shipment{OrderId=data.Order.Id,Carrier="GHN",Status="delivered",TrackingCode="EXCESS-REPLACEMENT"};db.Add(replacement);
            db.Add(new CarrierCodCollection{ShipmentId=replacement.Id,Amount=50000,CollectedAt=boundary.AddHours(1)});await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.Equal(5000,(await f.Reports.OverviewAsync(f.Admin.Id,new(first.AddMonths(-1),first.AddDays(-1)),default)).Period["platformFee"]);
            var current=await f.Reports.OverviewAsync(f.Admin.Id,new(first,today),default);Assert.Equal(0,current.Period["platformFee"]);Assert.Equal(50000,current.Period["customerPaid"]);
        });
    }

    [Fact]
    public async Task CodFeeEligibilityCannotPrecedeTheLastRequiredCollection()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("COD-EARNED-COLLECTION");
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var first=new DateOnly(today.Year,today.Month,1);
            var boundary=new DateTimeOffset(first.ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(7)).ToUniversalTime();
            (await db.Orders.SingleAsync()).DeliveredAt=boundary.AddDays(-1);(await db.Payments.SingleAsync()).PaidAt=boundary.AddDays(-1);
            db.Add(new CarrierCodCollection{ShipmentId=data.Shipment.Id,Amount=30000,CollectedAt=boundary.AddDays(-1)});await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.Equal(0,(await f.Reports.OverviewAsync(f.Admin.Id,new(first.AddMonths(-1),first.AddDays(-1)),default)).Period["platformFee"]);
            db.Add(new CarrierCodCollection{ShipmentId=data.Shipment.Id,Amount=70000,CollectedAt=boundary.AddHours(1)});await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.Equal(0,(await f.Reports.OverviewAsync(f.Admin.Id,new(first.AddMonths(-1),first.AddDays(-1)),default)).Period["platformFee"]);
            Assert.Equal(5000,(await f.Reports.OverviewAsync(f.Admin.Id,new(first,today),default)).Period["platformFee"]);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EarnedFeeAndSubsidyStayInDeliveryPeriodBeforeAndAfterWalletSettlement(bool settled)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();await f.Add("EARNED-PERIOD");
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var first=new DateOnly(today.Year,today.Month,1);
            var boundary=new DateTimeOffset(first.ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(7)).ToUniversalTime();
            var delivery=boundary.AddDays(-1);var order=await db.Orders.SingleAsync();order.DeliveredAt=delivery;
            (await db.Payments.SingleAsync()).PaidAt=delivery;(await db.Shipments.SingleAsync()).DeliveredAt=delivery;
            (await db.Set<ShipmentEvent>().SingleAsync()).OccurredAt=delivery;
            var settlement=await db.SellerSettlements.SingleAsync();settlement.CreatedAt=delivery;settlement.PlatformVoucherSubsidy=10000;settlement.SettledAt=settled?boundary.AddHours(1):null;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var previous=new FinancePeriod(first.AddMonths(-1),first.AddDays(-1));var current=new FinancePeriod(first,today);
            var overview=await f.Reports.OverviewAsync(f.Admin.Id,previous,default);
            Assert.Equal(5000,overview.Period["platformFee"]);Assert.Equal(10000,overview.Period["platformVoucherSubsidy"]);
            var revenue=await f.Reports.RecordsAsync(f.Admin.Id,"ECONOMICS",previous,default);
            Assert.Contains(revenue.Items,r=>r.Type=="PLATFORM_FEE"&&r.Amount==5000&&r.CreatedAt==delivery);
            overview=await f.Reports.OverviewAsync(f.Admin.Id,current,default);
            Assert.Equal(0,overview.Period["platformFee"]);Assert.Equal(0,overview.Period["platformVoucherSubsidy"]);
        });
    }

    [Fact]
    public async Task RefundBeforeWalletSettlementKeepsOriginalFeeAndSeparateLaterReversal()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("FEE-REFUND-PERIOD");
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var first=new DateOnly(today.Year,today.Month,1);
            var boundary=new DateTimeOffset(first.ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(7)).ToUniversalTime();
            (await db.Orders.SingleAsync()).DeliveredAt=boundary.AddDays(-1);
            (await db.Payments.SingleAsync()).PaidAt=boundary.AddDays(-1);(await db.Shipments.SingleAsync()).DeliveredAt=boundary.AddDays(-1);
            (await db.Set<ShipmentEvent>().SingleAsync()).OccurredAt=boundary.AddDays(-1);
            var settlement=await db.SellerSettlements.SingleAsync();settlement.CreatedAt=boundary.AddDays(-1);settlement.PlatformVoucherSubsidy=10000;
            var refund=new Refund{PaymentId=data.Payment.Id,Amount=50000,Reason="Original allocation reversal",Status="COMPLETED",CompletedAt=boundary.AddHours(1)};db.Add(refund);
            db.Add(new SettlementRefundAllocation{RefundId=refund.Id,SettlementId=settlement.Id,GrossAmount=50000,FeeAmount=2500,NetAmount=47500,PlatformVoucherSubsidy=5000,CreatedAt=boundary.AddHours(1)});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var previous=await f.Reports.OverviewAsync(f.Admin.Id,new(first.AddMonths(-1),first.AddDays(-1)),default);
            Assert.Equal(5000,previous.Period["platformFee"]);Assert.Equal(10000,previous.Period["platformVoucherSubsidy"]);
            var current=await f.Reports.OverviewAsync(f.Admin.Id,new(first,today),default);
            Assert.Equal(-2500,current.Period["platformFee"]);Assert.Equal(-5000,current.Period["platformVoucherSubsidy"]);
            Assert.Null((await db.SellerSettlements.SingleAsync()).SettledAt);
        });
    }
}
