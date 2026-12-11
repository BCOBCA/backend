using System.IO.Compression;
using System.Text;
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
    public async Task ActionablePendingSettlementsIncludeCarryoverOutsideTheSelectedPeriod()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            await f.Add("PRIOR-PERIOD-PENDING",3,"ONLINE");
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var q=new FinancePeriod(today,today,Status:"UNSETTLED");
            var queue=await f.Reports.RecordsAsync(f.Admin.Id,"SETTLEMENTS",q,default);
            Assert.Contains(queue.Items,r=>r.Code=="PRIOR-PERIOD-PENDING"&&r.Amount==95000);
            Assert.Empty((await f.Reports.RecordsAsync(f.Admin.Id,"SETTLEMENTS",q with{Status="ALL"},default)).Items);
        });
    }

    [Theory]
    [InlineData(0,0,30000,30000)]
    [InlineData(10000,10000,20000,30000)]
    [InlineData(30000,30000,0,30000)]
    [InlineData(42900,42900,0,42900)]
    [InlineData(30000,30000,12900,42900)]
    [InlineData(0,0,42900,42900)]
    public async Task ShippingPassThroughIsNotAPlatformExpense(decimal shippingDiscount,decimal platformCost,decimal customerCost,decimal shippingFee)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("SHIPPING-PASS-THROUGH");
            var order=await db.Orders.SingleAsync();order.ShippingFee=shippingFee;order.ShippingDiscountAmount=shippingDiscount;order.TotalAmount=100000+shippingFee-shippingDiscount;
            (await db.Payments.SingleAsync()).Amount=order.TotalAmount;(await db.Shipments.SingleAsync()).CollectedCodAmount=order.TotalAmount;
            db.Add(new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Reference="estimate:"+data.Shipment.Id,EstimatedAmount=shippingFee,ActualAmount=shippingFee,ActualConfirmedAt=data.Order.DeliveredAt,Payer="PLATFORM"});await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var q=CurrentPeriod() with{From=CurrentPeriod().To.AddDays(-10)};var summary=await f.Reports.InsightsAsync(f.Admin.Id,q,default);
            var carrier=await f.Reports.CarrierPeriodAsync(f.Admin.Id,q with{StoreId=f.Shop.Id,PaymentMethod="COD"},default);Assert.Equal(shippingFee,carrier.ClosingFees);
            var onlineCarrier=await f.Reports.CarrierPeriodAsync(f.Admin.Id,q with{PaymentMethod="ONLINE"},default);Assert.Equal(0,onlineCarrier.ClosingFees);
            Assert.Equal(shippingFee,summary.Overview.Period["shippingTotal"]);Assert.Equal(platformCost,summary.Overview.Period["platformShippingCost"]);
            Assert.Equal(customerCost,summary.Overview.Period["customerShippingCost"]);Assert.Equal(platformCost,summary.Performance.ShippingCost);
            var debts=await f.Reports.RecordsAsync(f.Admin.Id,"CARRIER_DEBTS",q,default);Assert.Contains(debts.Items,r=>r.Type=="CARRIER_PAYABLE"&&r.Amount==shippingFee);
            Assert.Equal(shippingFee,summary.Overview.Balances["carrierPayable"]);Assert.Equal(0,summary.Performance.VoucherCost);
            if(shippingDiscount==0){
                var refund=await f.Cases.ExceptionAsync(f.Admin.Id,data.Order.Id,"workspace-refund",new("Kiểm tra phân bổ hoàn tiền","REFUND_ONLY",[],[]),default);
                var detail=await f.Reports.RefundBreakdownAsync(f.Admin.Id,refund,default);
                Assert.Equal(order.TotalAmount,detail.CustomerPaid);Assert.Equal(customerCost,Assert.Single(detail.Fees).CustomerCost);
                Assert.Equal(platformCost,Assert.Single(detail.Fees).PlatformCost);
            }
        });
    }

    [Fact]
    public async Task WorkspaceExcludesUnevidencedCodAndSeparatesPerformanceFromBankCash()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var legacy=await f.Add("WORKSPACE-UNVERIFIED",0);
            var shipment=await db.Shipments.SingleAsync();shipment.CollectedCodAmount=0;shipment.Status="delivering";shipment.DeliveredAt=null;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var day=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var q=new FinancePeriod(day,day);
            var summary=await f.Reports.InsightsAsync(f.Admin.Id,q,default);
            Assert.Equal(0,summary.Overview.Period["customerPaid"]);Assert.Equal(100000,summary.Overview.Period["codPaidUnverified"]);
            Assert.Equal(0,summary.Overview.Period["cashIncoming"]);
            Assert.Equal(summary.Performance.RevenueNet-summary.Performance.TotalRecordedCost,summary.Performance.OperatingResult);
            Assert.Null(summary.Performance.PaymentFees);Assert.NotEmpty(summary.Limitations);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Reports.InsightsAsync(f.Owner.Id,q,default));
        });
    }

    [Fact]
    public async Task UnifiedEventsNeverTreatShopWalletCreditsAsActualCashAndExportAllFilteredRows()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("WORKSPACE-EVENTS");
            Assert.True(await f.Ledger.SettleOneAsync(default));db.ChangeTracker.Clear();
            var q=CurrentPeriod();var events=await f.Reports.RecordsAsync(f.Admin.Id,"EVENTS",q,default);
            Assert.Contains(events.Items,e=>e.Type=="SETTLEMENT_CREDIT"&&e.Category=="INTERNAL");
            Assert.Empty((await f.Reports.RecordsAsync(f.Admin.Id,"CASH",q,default)).Items);
            var workbook=await f.Reports.WorkbookAsync(f.Admin.Id,"EVENTS",q with{PageSize=1},default);
            using var zip=new ZipArchive(new MemoryStream(workbook));
            using var reader=new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());var xml=await reader.ReadToEndAsync();
            Assert.Contains("SETTLEMENT_CREDIT",xml);Assert.DoesNotContain("<f>",xml);
            Assert.NotEmpty(await f.Reports.WorkbookAsync(f.Admin.Id,"SUMMARY",q,default));
            Assert.Equal(2,await db.AuditLogs.CountAsync(a=>a.Action=="FINANCE_EXPORT"));
        });
    }

    [Fact]
    public void FinanceWorkbookStoresUntrustedTextAsTextAndMoneyAsNumericCells()
    {
        var bytes=FinanceWorkbook.Write([new FinanceRecordDto{Code="=HYPERLINK(\"https://example.test\")",Amount=1234.56m,CreatedAt=DateTimeOffset.UtcNow}]);
        using var zip=new ZipArchive(new MemoryStream(bytes));using var reader=new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());var xml=reader.ReadToEnd();
        Assert.Contains("inlineStr",xml);Assert.Contains("1234.56",xml);Assert.DoesNotContain("<f>",xml);
    }

    [Fact]
    public async Task PlatformVoucherIsAnExpenseAndDoesNotNetOffCommissionRevenue()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("WORKSPACE-VOUCHER",8,earnings:false);
            var order=await db.Orders.SingleAsync();order.Subtotal=1000000;order.DiscountAmount=150000;order.TotalAmount=850000;order.PlatformFeeRateSnapshot=.1m;
            var payment=await db.Payments.SingleAsync();payment.Amount=850000;
            var item=await db.OrderItems.SingleAsync();item.UnitPrice=1000000;item.TotalPrice=850000;item.DiscountAmount=150000;item.PlatformVoucherSubsidy=50000;
            var seller=await db.SellerOrders.SingleAsync();seller.Subtotal=1000000;seller.TotalAmount=850000;seller.DiscountAmount=150000;seller.PlatformVoucherSubsidy=50000;
            (await db.Shipments.SingleAsync()).CollectedCodAmount=850000;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await using(var tx=await f.Repo.BeginTransactionAsync(default)){await f.Finance.AccrueOrderAsync(order.Id,default);await db.SaveChangesAsync();await tx.CommitAsync();}
            db.ChangeTracker.Clear();Assert.True(await f.Ledger.SettleOneAsync(default));db.ChangeTracker.Clear();
            var summary=await f.Reports.InsightsAsync(f.Admin.Id,CurrentPeriod() with{From=CommerceRules.VietnamDate(order.DeliveredAt!.Value)},default);
            Assert.Equal(90000,summary.Performance.RevenueNet);Assert.Equal(50000,summary.Performance.VoucherCost);Assert.Equal(40000,summary.Performance.OperatingResult);
            // Fees now follow actual settlement; voucher accrual stays in its original period.
            var settlementPeriod=await f.Reports.InsightsAsync(f.Admin.Id,CurrentPeriod(),default);Assert.Equal(90000,settlementPeriod.Performance.RevenueNet);Assert.Equal(0,settlementPeriod.Performance.VoucherCost);
            var shops=await f.Reports.PortfolioAsync(f.Admin.Id,CurrentPeriod() with{From=CurrentPeriod().To.AddDays(-10),StoreId=f.Shop.Id},default);var shop=Assert.Single(shops.Items);
            Assert.Equal(810000,shop.Available);Assert.Equal(100000,shop.ShopDiscount);Assert.Equal(90000,shop.PlatformFee);
            Assert.Empty((await f.Reports.PortfolioAsync(f.Admin.Id,CurrentPeriod() with{StoreId=Guid.NewGuid()},default)).Items);
            var workbook=await f.Reports.WorkbookAsync(f.Admin.Id,"STORES",CurrentPeriod(),default);
            using var zip=new ZipArchive(new MemoryStream(workbook));using var reader=new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());var xml=await reader.ReadToEndAsync();Assert.Contains("810000",xml);
        });
    }
}
