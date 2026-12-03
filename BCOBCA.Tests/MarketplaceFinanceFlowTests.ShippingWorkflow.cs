using BCOBCA.BLL.Common;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task LegacyActualReturnInvoiceSupportsPolicyAllocationAndReservedDeductionRelease()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var data=await f.Add("LEGACY-RETURN-WORKFLOW",1,"MOMO",earnings:false);
            var charge=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Kind="CUSTOMER_RETURN",EstimatedAmount=20000,Reference="GHN-LEGACY-RETURN-INVOICE"};
            var refund=new Refund{PaymentId=data.Payment.Id,Reason="Customer changed mind",Status="APPROVED",Mode="RETURN_REFUND",Amount=100000,CreatedAt=DateTimeOffset.UtcNow.AddHours(-1),ReturnReceivedAt=DateTimeOffset.UtcNow};
            db.AddRange(charge,refund);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var published=data.Order.CreatedAt.AddDays(-1);var disclosed=data.Order.CreatedAt.AddHours(1);
            await f.Ledger.DecideShippingLiabilityAsync(f.Admin.Id,charge.Id,new(Guid.NewGuid(),"CUSTOMER_CHANGE_AFTER_DELIVERY","POLICY-TEST","Valid published customer return policy","REFUND",refund.Id,new("v1","PUBLIC-TEST",published,"DISCLOSED-TEST",disclosed)),default);
            db.ChangeTracker.Clear();
            await f.Ledger.DeductCustomerReturnFeeAsync(f.Admin.Id,charge.Id,new(Guid.NewGuid(),refund.Id,5000,"PREPARE-TEST","Prepare valid return deduction"),default);db.ChangeTracker.Clear();
            Assert.Equal(5000,(await f.Ledger.ShippingDetailAsync(f.Admin.Id,charge.Id,default)).CustomerDeductionReserved);
            await ShippingChargeRules.ValidateRefundDeductionAsync(f.Repo,await db.Refunds.AsNoTracking().SingleAsync(),default);
            await f.Ledger.ReleaseCustomerReturnDeductionAsync(f.Admin.Id,charge.Id,new(Guid.NewGuid(),refund.Id,5000,"RELEASE-TEST","Release before manual refund"),default);db.ChangeTracker.Clear();
            Assert.Equal(0,(await f.Ledger.ShippingDetailAsync(f.Admin.Id,charge.Id,default)).CustomerDeductionReserved);
            Assert.Equal(0,(await db.Refunds.SingleAsync()).ShippingDeductionAmount);
        });
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ShippingDetailExposesWorkflowAndRecognizesLegacyActualInvoices(bool legacy)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var data=await f.Add("SHIPPING-WORKFLOW",0,"MOMO",earnings:false);
            var charge=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,EstimatedAmount=32000,
                ActualAmount=legacy?null:32000,Reference="GHN-INVOICE-TEST",ActualConfirmedAt=legacy?null:DateTimeOffset.UtcNow};
            var refund=new Refund{PaymentId=data.Payment.Id,Reason="Concluded customer return",Status="APPROVED",Mode="RETURN_REFUND",Amount=10000,ReturnReceivedAt=DateTimeOffset.UtcNow};
            var related=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,EstimatedAmount=17000,Reference="GHN-RELATED-LEGACY-INVOICE"};
            db.AddRange(charge,related,refund,new OrderComplaint{OrderId=data.Order.Id,UserId=f.Buyer.Id,Subject="Active complaint",Status="OPEN"});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var detail=await f.Ledger.ShippingDetailAsync(f.Admin.Id,charge.Id,default);
            Assert.True(detail.ActualConfirmed);Assert.Equal(32000,detail.Amount);
            Assert.NotNull(detail.Workflow);Assert.Equal(data.Order.OrderCode,detail.Workflow.OrderCode);
            Assert.Equal(data.Shipment.TrackingCode,detail.Workflow.TrackingCode);Assert.True(detail.Workflow.CustomerPaymentVerified);
            Assert.Equal(await db.Orders.Select(o=>o.DeliveredAt).SingleAsync(),detail.Workflow.DeliveredAt);Assert.True(detail.Workflow.HasActiveAfterSales);
            Assert.True(Assert.Single(detail.Cases).ReturnReceived);
            await f.Ledger.DecideShippingLiabilityAsync(f.Admin.Id,charge.Id,new(Guid.NewGuid(),"SHOP_FAULT","RESOLVED-RETURN-TEST","Confirmed shop fault","REFUND",refund.Id),default);
            db.ChangeTracker.Clear();
            var assigned=await f.Ledger.ShippingDetailAsync(f.Admin.Id,charge.Id,default);
            Assert.Equal(32000,assigned.ShopLiability);Assert.Equal(0,assigned.UnassignedLiability);
            var relatedResult=await f.Ledger.ShippingDetailAsync(f.Admin.Id,related.Id,default);
            Assert.Equal(17000,relatedResult.ShopLiability);Assert.Equal(0,relatedResult.UnassignedLiability);
        });
    }
}
