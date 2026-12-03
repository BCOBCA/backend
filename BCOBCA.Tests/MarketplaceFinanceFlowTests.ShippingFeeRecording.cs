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
    public async Task RecordedFeeCanBePaidWithoutManualConfirmationAndStillRejectsOverpayment()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("FEE-NO-CONFIRM");
            var at=DateTimeOffset.UtcNow.AddDays(-2);var day=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            var fee=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Reference="RECORDED-FEE",EstimatedAmount=30000,CreatedAt=at};db.Add(fee);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var rows=await f.Reports.RecordsAsync(f.Admin.Id,"CARRIER_FEES",new(day,day),default);
            Assert.Equal("PAYABLE",Assert.Single(rows.Items).Status);Assert.Equal(30000,rows.Items[0].Amount);
            var period=await f.Reports.CarrierPeriodAsync(f.Admin.Id,new(day,day),default);Assert.Equal(30000,period.OpeningFees);
            var overview=await f.Reports.OverviewAsync(f.Admin.Id,new(day,day),default);Assert.Equal(30000,overview.Balances["carrierPayable"]);Assert.Equal(0,overview.Balances["unverifiedShippingFees"]);
            var input=new CarrierFeePaymentInput(Guid.NewGuid(),day.AddDays(-7),day,20000,"BANK-RECORDED-FEE",DateTimeOffset.UtcNow,[new(fee.Id,20000)],new("fee.png","image/png",Proof),"Thanh toán phí đã ghi nhận",true);
            var id=await f.Ledger.RecordFeePaymentAsync(f.Admin.Id,input,default);db.ChangeTracker.Clear();Assert.Equal(id,await f.Ledger.RecordFeePaymentAsync(f.Admin.Id,input,default));db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordFeePaymentAsync(f.Admin.Id,input with{Id=Guid.NewGuid(),BankReference="OVER-RECORDED-FEE"},default));db.ChangeTracker.Clear();
            period=await f.Reports.CarrierPeriodAsync(f.Admin.Id,new(day,day),default);Assert.Equal(10000,period.ClosingFees);Assert.Equal(20000,period.PaidFees);
            var remaining=Assert.Single((await f.Reports.RecordsAsync(f.Admin.Id,"CARRIER_FEES",new(day,day),default)).Items);
            Assert.Equal(10000,remaining.Amount);Assert.Equal(30000,remaining.SecondaryAmount);Assert.Equal(20000,remaining.FeeAmount);
            Assert.Single(await db.Set<CarrierFeePayment>().ToArrayAsync());Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
        });
    }

    [Fact]
    public async Task CheckoutQuoteNeverBecomesActualFeeOnPickupAndInvoiceCorrectionsKeepTheirHistory()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("AUTO-SHIPPING-FEE");
            var shipment=await db.Shipments.SingleAsync();shipment.ShippedAt=null;shipment.DeliveredAt=null;shipment.Status="PENDING";
            var fee=new ShippingCharge{ShipmentId=shipment.Id,StoreId=f.Shop.Id,Reference="estimate:"+shipment.Id,EstimatedAmount=30000};db.Add(fee);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var day=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var q=new FinancePeriod(day,day);
            Assert.Empty((await f.Reports.RecordsAsync(f.Admin.Id,"CARRIER_FEES",q,default)).Items);
            Assert.Equal(0,(await f.Reports.OverviewAsync(f.Admin.Id,q,default)).Balances["carrierPayable"]);
            shipment=await db.Shipments.SingleAsync();shipment.ShippedAt=DateTimeOffset.UtcNow.AddMinutes(-1);shipment.Status="picked";await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var quote=Assert.Single((await f.Reports.RecordsAsync(f.Admin.Id,"SHIPPING_QUOTES",q,default)).Items);
            Assert.Equal("AWAITING_INVOICE",quote.Status);Assert.Equal(0,quote.Amount);Assert.Equal(30000,quote.SecondaryAmount);
            Assert.Empty((await f.Reports.RecordsAsync(f.Admin.Id,"CHARGES",q,default)).Items);
            Assert.Equal(1,(await f.Reports.OverviewAsync(f.Admin.Id,q,default)).Balances["shippingInvoicePendingCount"]);
            Assert.Empty((await f.Reports.RecordsAsync(f.Admin.Id,"CARRIER_FEES",q,default)).Items);
            Assert.Equal(0,(await f.Reports.OverviewAsync(f.Admin.Id,q,default)).Balances["carrierPayable"]);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordFeePaymentAsync(f.Admin.Id,new(Guid.NewGuid(),day,day,30000,"UNCONFIRMED-QUOTE-CANNOT-BE-PAID",DateTimeOffset.UtcNow,[new(fee.Id,30000)],new("ghn.png","image/png",Proof),"A quote is not a confirmed carrier invoice",true),default));db.ChangeTracker.Clear();
            await f.Ledger.AdjustShippingInvoiceAsync(f.Admin.Id,fee.Id,new(Guid.NewGuid(),30000,DateTimeOffset.UtcNow,"ACTUAL-GHN-FEE","GHN-INVOICE-EVIDENCE","Verified actual GHN invoice"),default);db.ChangeTracker.Clear();
            Assert.Equal(30000,Assert.Single((await f.Reports.RecordsAsync(f.Admin.Id,"CARRIER_FEES",q,default)).Items).Amount);
            Assert.Empty((await f.Reports.RecordsAsync(f.Admin.Id,"SHIPPING_QUOTES",q,default)).Items);
            var overview=await f.Reports.OverviewAsync(f.Admin.Id,q,default);Assert.Equal(30000,overview.Period["shippingTotal"]);Assert.Equal(30000,overview.Balances["carrierPayable"]);
            Assert.Equal(30000,(await f.Reports.CarrierPeriodAsync(f.Admin.Id,q,default)).ChargedFees);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordChargeAsync(f.Admin.Id,new(data.Shipment.Id,"OUTBOUND","PLATFORM",30000,30000,"DUPLICATE-OUTBOUND","Không ghi trùng phí theo đơn"),default));db.ChangeTracker.Clear();
            await f.Ledger.AdjustShippingInvoiceAsync(f.Admin.Id,fee.Id,new(Guid.NewGuid(),0,DateTimeOffset.UtcNow,"GHN-FEE-WAIVER","GHN-WAIVER-EVIDENCE","Verified invoice waiver as a separate adjustment"),default);db.ChangeTracker.Clear();
            Assert.Empty((await f.Reports.RecordsAsync(f.Admin.Id,"CARRIER_FEES",q,default)).Items);Assert.Equal(0,(await f.Reports.OverviewAsync(f.Admin.Id,q,default)).Balances["carrierPayable"]);
            Assert.Equal(3,await db.Set<ShippingChargeEvent>().CountAsync());
        });
    }

    [Fact]
    public async Task RecordingManualFeeUsesOneAmountAndDebitsShopOnlyOnce()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("DIRECT-SHIPPING-FEE");
            var input=new ShippingChargeInput(data.Shipment.Id,"CUSTOMER_RETURN","SHOP",20000,20000,"DIRECT-SHOP-FEE","Ghi nhận phí shop chịu một lần");
            var id=await f.RecordShopChargeAsync(input);db.ChangeTracker.Clear();Assert.Equal(id,await f.RecordShopChargeAsync(input));db.ChangeTracker.Clear();
            var fee=await db.Set<ShippingCharge>().SingleAsync();Assert.Equal(20000,fee.ActualAmount);
            Assert.Equal(-20000,Assert.Single(await db.Set<ShopLedgerEntry>().Where(e=>e.Type=="SHIPPING_DEBIT").ToArrayAsync()).Amount);
        });
    }
}
