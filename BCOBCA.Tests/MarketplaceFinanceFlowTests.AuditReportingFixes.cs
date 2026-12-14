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
    public async Task AuditReportingPeriodCashReconcilesOverviewChartDebtDetailsAndExportWithoutShipmentAllocation()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var today = CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var month = new DateOnly(today.Year,today.Month,1).AddMonths(-1);
            var data = await f.Add("AUDIT-PERIOD-REPORT",today.Day+4);
            db.Add(new ShippingCharge { ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Payer="PLATFORM",Kind="OUTBOUND",Reference="AUDIT-PERIOD-FEE",ActualAmount=30000,ActualConfirmedAt=data.Shipment.DeliveredAt });
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await f.Ledger.CloseCarrierMonthAsync(f.Admin.Id,new(month,null,100000,30000),default);db.ChangeTracker.Clear();
            await f.Ledger.RecordPeriodCodReceiptAsync(f.Admin.Id,new(Guid.NewGuid(),month,month.AddMonths(1).AddDays(-1),60000,"AUDIT-PERIOD-COD-BANK",DateTimeOffset.UtcNow,true,"Nháº­n COD theo ká»³ chÆ°a phÃ¢n bá»• váº­n Ä‘Æ¡n"),default);db.ChangeTracker.Clear();
            await f.Ledger.RecordPeriodFeePaymentAsync(f.Admin.Id,new(Guid.NewGuid(),month,month.AddMonths(1).AddDays(-1),20000,"AUDIT-PERIOD-FEE-BANK",DateTimeOffset.UtcNow,new("paid.png","image/png",Proof),"Tráº£ phÃ­ theo ká»³ chÆ°a phÃ¢n bá»• váº­n Ä‘Æ¡n",true),default);db.ChangeTracker.Clear();

            var period = new FinancePeriod(today,today,PageSize:50);
            var overview = await f.Reports.OverviewAsync(f.Admin.Id,period,default);
            Assert.Equal(60000,overview.Period["codMatchedGross"]);Assert.Equal(40000,overview.Balances["codReceivable"]);Assert.Equal(10000,overview.Balances["carrierPayable"]);
            var insights = await f.Reports.InsightsAsync(f.Admin.Id,period,default);
            Assert.Equal(overview.Balances["codReceivable"],Assert.Single(insights.Daily).CodOutstanding);
            var cod = await f.Reports.RecordsAsync(f.Admin.Id,"COD_DEBTS",period,default);
            Assert.Equal(40000,cod.Items.Sum(r=>r.Amount));
            var codPayment = Assert.Single(cod.Items,r=>r.Type=="COD_PERIOD_RECEIPT");
            Assert.Equal(-60000,codPayment.Amount);Assert.Null(codPayment.OrderId);Assert.Null(codPayment.StoreId);
            var fees = await f.Reports.RecordsAsync(f.Admin.Id,"CARRIER_FEES",period,default);
            Assert.Equal(10000,fees.Items.Sum(r=>r.Amount));
            var feePayment = Assert.Single(fees.Items,r=>r.Type=="CARRIER_PERIOD_PAYMENT");
            Assert.Equal(-20000,feePayment.Amount);Assert.Null(feePayment.OrderId);Assert.Null(feePayment.StoreId);
            Assert.Contains("AUDIT-PERIOD-COD-BANK",await f.Reports.ExportAsync(f.Admin.Id,"COD_DEBTS",period,default));
            Assert.Contains("AUDIT-PERIOD-FEE-BANK",await f.Reports.ExportAsync(f.Admin.Id,"CARRIER_FEES",period,default));
            Assert.Empty(await db.Set<CarrierCodLine>().ToArrayAsync());Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
            Assert.Empty(await db.Set<ShopLedgerEntry>().Where(e=>e.Type=="CARRIER_CASH").ToArrayAsync());

            var shop = period with { StoreId=f.Shop.Id };
            Assert.Equal(0,(await f.Reports.OverviewAsync(f.Admin.Id,shop,default)).Period["codMatchedGross"]);
            Assert.DoesNotContain((await f.Reports.RecordsAsync(f.Admin.Id,"COD_DEBTS",shop,default)).Items,r=>r.Type=="COD_PERIOD_RECEIPT");
            Assert.Equal(100000,Assert.Single((await f.Reports.InsightsAsync(f.Admin.Id,shop,default)).Daily).CodOutstanding);
            Assert.Empty((await f.Reports.RecordsAsync(f.Admin.Id,"COD_DEBTS",period with{PaymentMethod="ONLINE"},default)).Items);
            Assert.Empty((await f.Reports.RecordsAsync(f.Admin.Id,"CARRIER_FEES",period with{PaymentMethod="ONLINE"},default)).Items);
        });
    }

    [Fact]
    public async Task AuditReportingDashboardUsesSettlementDateAndRefundReversalsWithoutRewritingPriorRevenue()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var today = CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var thisMonth = new DateOnly(today.Year,today.Month,1);var previousMonth = thisMonth.AddMonths(-1);
            var data = await f.Add("AUDIT-FEE-REPORT",today.Day+4);
            var order = await db.Orders.SingleAsync();order.Status="COMPLETED";
            var settlement = await db.Set<SellerSettlement>().SingleAsync();settlement.CreatedAt=DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var dashboard = new AdminDashboardService(f.Repo);
            Assert.Equal(0,(await dashboard.GetAsync(f.Admin.Id,thisMonth,today,default)).PlatformRevenue.Value);
            settlement = await db.Set<SellerSettlement>().SingleAsync();settlement.CreatedAt=data.Order.DeliveredAt!.Value;settlement.SettledAt=DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.Equal(5000,(await dashboard.GetAsync(f.Admin.Id,thisMonth,today,default)).PlatformRevenue.Value);
            Assert.Equal(0,(await dashboard.GetAsync(f.Admin.Id,previousMonth,thisMonth.AddDays(-1),default)).PlatformRevenue.Value);

            settlement = await db.Set<SellerSettlement>().SingleAsync();settlement.SettledAt=data.Order.DeliveredAt;
            var refund = new Refund { PaymentId=data.Payment.Id,Amount=50000,Status="COMPLETED",CompletedAt=DateTimeOffset.UtcNow,IdempotencyKey="audit-report-refund" };
            db.Add(refund);db.Add(new SettlementRefundAllocation { RefundId=refund.Id,SettlementId=settlement.Id,GrossAmount=50000,FeeAmount=2500,NetAmount=47500 });
            (await db.Payments.SingleAsync()).Status="PARTIALLY_REFUNDED";(await db.Orders.SingleAsync()).PaymentStatus="PARTIALLY_REFUNDED";
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var current = await dashboard.GetAsync(f.Admin.Id,thisMonth,today,default);
            Assert.Equal(-2500,current.PlatformRevenue.Value);Assert.Equal(-2500,current.TradingDaily.Sum(d=>d.PlatformRevenue));
            Assert.Equal(5000,(await dashboard.GetAsync(f.Admin.Id,previousMonth,thisMonth.AddDays(-1),default)).PlatformRevenue.Value);
            Assert.Equal((await f.Reports.InsightsAsync(f.Admin.Id,new(thisMonth,today),default)).Performance.RevenueNet,current.PlatformRevenue.Value);
            var remainder = new Refund { PaymentId=data.Payment.Id,Amount=50000,Status="COMPLETED",CompletedAt=DateTimeOffset.UtcNow,IdempotencyKey="audit-report-refund-remainder" };
            db.Add(remainder);db.Add(new SettlementRefundAllocation { RefundId=remainder.Id,SettlementId=data.Settlement!.Id,GrossAmount=50000,FeeAmount=2500,NetAmount=47500 });
            (await db.Payments.SingleAsync()).Status="REFUNDED";(await db.Orders.SingleAsync()).PaymentStatus="REFUNDED";
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.Equal(5000,(await dashboard.GetAsync(f.Admin.Id,previousMonth,thisMonth.AddDays(-1),default)).PlatformRevenue.Value);
            Assert.Equal(-5000,(await dashboard.GetAsync(f.Admin.Id,thisMonth,today,default)).PlatformRevenue.Value);
        });
    }

    [Theory]
    [InlineData(true,20000,0)]
    [InlineData(false,0,20000)]
    public async Task AuditReportingCarrierFeeCreditsReconcileControlWithoutAssigningPeriodPayments(bool allocatedCredit,decimal expectedPayable,decimal expectedCredit)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var priorMonth=new DateOnly(today.Year,today.Month,1).AddMonths(-1);
            var data=await f.Add("AUDIT-FEE-CONTROL-CREDIT",today.Day+4);
            var first=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Payer="PLATFORM",Kind="OUTBOUND",Reference="AUDIT-CONTROL-INVOICE-A",ActualAmount=allocatedCredit?30000:80000,ActualConfirmedAt=DateTimeOffset.UtcNow};
            db.Add(first);
            if(allocatedCredit){
                db.Add(new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Payer="PLATFORM",Kind="RETURN_TO_SENDER",Reference="AUDIT-CONTROL-INVOICE-B",ActualAmount=100000,ActualConfirmedAt=DateTimeOffset.UtcNow});
                db.Add(new ShopLedgerEntry{StoreId=f.Shop.Id,OrderId=data.Order.Id,SourceId=first.Id,Type="CARRIER_CASH",Reference="AUDIT-CONTROL-ALLOCATED-PAID",CashAmount=-50000});
            }
            db.Add(new CarrierFeePayment{Id=Guid.NewGuid(),IsPeriodPayment=true,From=priorMonth,To=priorMonth.AddMonths(1).AddDays(-1),Amount=allocatedCredit?60000:100000,
                BankReference="AUDIT-CONTROL-PERIOD-PAID",PaidAt=DateTimeOffset.UtcNow,Reason="Đã thanh toán theo kỳ trước điều chỉnh hóa đơn",Content=Proof,ContentType="image/png",FileName="paid.png",ActorAccountId=f.Admin.Id});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var period=new FinancePeriod(today,today,PageSize:50);
            var overview=await f.Reports.OverviewAsync(f.Admin.Id,period,default);
            Assert.Equal(expectedPayable,overview.Balances["carrierPayable"]);Assert.Equal(expectedCredit,overview.Balances["carrierFeeRefundReceivable"]);
            var fees=await f.Reports.RecordsAsync(f.Admin.Id,"CARRIER_FEES",period,default);
            var credits=await f.Reports.RecordsAsync(f.Admin.Id,"CARRIER_FEE_CREDITS",period,default);
            Assert.Equal(expectedPayable,fees.Items.Sum(r=>r.Amount));Assert.Equal(expectedCredit,credits.Items.Sum(r=>r.Amount));
            var debts=await f.Reports.RecordsAsync(f.Admin.Id,"CARRIER_DEBTS",period,default);
            Assert.Equal(expectedPayable,debts.Items.Where(r=>r.Category=="PAYABLE").Sum(r=>r.Amount));
            Assert.Equal(expectedCredit,debts.Items.Where(r=>r.Type=="CARRIER_FEE_CREDIT"||r.Type=="CARRIER_FEE_CONTROL_CREDIT").Sum(r=>r.Amount));
            Assert.All(fees.Items.Concat(credits.Items).Where(r=>r.Type.StartsWith("CARRIER_FEE_CONTROL",StringComparison.Ordinal)),r=>{Assert.Null(r.OrderId);Assert.Null(r.StoreId);});
            var shop=period with{StoreId=f.Shop.Id};
            Assert.Equal(allocatedCredit?100000:80000,(await f.Reports.RecordsAsync(f.Admin.Id,"CARRIER_FEES",shop,default)).Items.Sum(r=>r.Amount));
            Assert.Equal(allocatedCredit?20000:0,(await f.Reports.RecordsAsync(f.Admin.Id,"CARRIER_FEE_CREDITS",shop,default)).Items.Sum(r=>r.Amount));
            Assert.Single(await db.Set<CarrierFeePayment>().ToArrayAsync());Assert.Equal(allocatedCredit?1:0,await db.Set<ShopLedgerEntry>().CountAsync());
        });
    }
}
