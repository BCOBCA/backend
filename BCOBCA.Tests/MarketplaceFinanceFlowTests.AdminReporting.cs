using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;
using System.IO.Compression;
using System.Xml.Linq;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task AdminReportingHistoricalBalancesIgnoreLaterSettlementAndRejectedWithdrawal()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            await f.Add("ADMIN-HISTORY-CUTOFF",8,"ONLINE");
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            var snapshot=DateTimeOffset.UtcNow.AddMinutes(-1);
            // Reserve then reject: the dated decision must not erase the prior reservation.
            db.Add(new ShopWithdrawal{StoreId=f.Shop.Id,Amount=10000,CreatedAt=snapshot.AddMinutes(-1),ReviewedAt=DateTimeOffset.UtcNow,Status="REJECTED",IdempotencyKey="ADMIN-REJECTED-HISTORY"});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.True(await f.Ledger.SettleOneAsync(default));db.ChangeTracker.Clear();
            var q=new FinancePeriod(CommerceRules.VietnamDate(snapshot),today,AsOf:snapshot);
            var historical=await f.Reports.InsightsAsync(f.Admin.Id,q,default);
            Assert.Equal(95000,historical.Overview.Balances["shopPending"]);
            Assert.Equal(10000,historical.Overview.Balances["withdrawalReserved"]);
            Assert.Equal(0,historical.Performance.RevenueNet);Assert.Equal(0,historical.Overview.Period["shopSettled"]);
            var unsettled=await f.Reports.RecordsAsync(f.Admin.Id,"SETTLEMENTS",q with{Status="UNSETTLED"},default);
            Assert.Equal(95000,Assert.Single(unsettled.Items).Amount);
            Assert.Single((await f.Reports.RecordsAsync(f.Admin.Id,"WITHDRAWALS",q with{Status="ACTIVE"},default)).Items);
            var current=await f.Reports.InsightsAsync(f.Admin.Id,new(today,today),default);
            Assert.Equal(0,current.Overview.Balances["withdrawalReserved"]);
            Assert.Equal(0,current.Overview.Balances["shopPending"]);Assert.Equal(5000,current.Performance.RevenueNet);
        });
    }

    [Fact]
    public async Task AdminReportingDoesNotCountPaymentsAfterTheReportSnapshot()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            await f.Add("ADMIN-NO-FUTURE",0,"ONLINE",earnings:false);
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var snapshot=DateTimeOffset.UtcNow;
            (await db.Payments.SingleAsync()).PaidAt=snapshot.AddHours(1);
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var result=await f.Reports.InsightsAsync(f.Admin.Id,new(today,today,AsOf:snapshot),default);
            Assert.Equal(0,result.Overview.Period["customerPaid"]);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Reports.InsightsAsync(f.Admin.Id,new(today,today,AsOf:snapshot.AddDays(1)),default));
        });
    }
    [Fact]
    public async Task AdminReportingWorkbookHasSevenSheetsAndMatchesTheRequestedSnapshot()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var data=await f.Add("ADMIN-SNAPSHOT",0,"ONLINE",earnings:false);
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var snapshot=DateTimeOffset.UtcNow;
            var q=new FinancePeriod(today,today,AsOf:snapshot);
            var before=await f.Reports.InsightsAsync(f.Admin.Id,q,default);
            db.Add(new Refund{PaymentId=data.Payment.Id,Amount=10000,Status="COMPLETED",Destination="ORIGINAL",CreatedAt=DateTimeOffset.UtcNow,CompletedAt=DateTimeOffset.UtcNow});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var bytes=await f.Reports.WorkbookAsync(f.Admin.Id,"SUMMARY",q,default);
            using var zip=new ZipArchive(new MemoryStream(bytes));
            Assert.Equal(7,zip.Entries.Count(e=>e.FullName.StartsWith("xl/worksheets/sheet")));
            foreach(var part in zip.Entries.Where(e=>e.Name.EndsWith(".xml"))){using var reader=new StreamReader(part.Open());XDocument.Parse(await reader.ReadToEndAsync());}
            using var summaryReader=new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());var summary=await summaryReader.ReadToEndAsync();
            Assert.Contains("100000",summary);Assert.Contains("Chưa",summary,StringComparison.OrdinalIgnoreCase);
            var after=await f.Reports.InsightsAsync(f.Admin.Id,q,default);
            Assert.Equal(before.Overview.Period["customerPaid"],after.Overview.Period["customerPaid"]);
            Assert.Equal(0,after.Overview.Period["refundPaid"]);
            var rows=await f.Reports.RecordsAsync(f.Admin.Id,"PAYMENT_EVENTS",q,default);
            var row=Assert.Single(rows.Items);Assert.Equal(0,row.RefundedAmount);Assert.NotEmpty(row.CustomerName);Assert.Equal("PAID",row.PaymentStatus);
            Assert.Empty(await db.Set<ShopLedgerEntry>().ToArrayAsync());Assert.Empty(await db.SellerSettlements.ToArrayAsync());
            await Assert.ThrowsAsync<BusinessException>(()=>f.Reports.WorkbookAsync(f.Owner.Id,"SUMMARY",q,default));
        });
    }
    [Fact]
    public async Task AdminReportingKeepsPaymentAndRefundInTheirOwnPeriodsWithoutDelivery()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var data=await f.Add("ADMIN-PAYMENT-HISTORY",0,"ONLINE",earnings:false);
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var yesterday=today.AddDays(-1);
            var paidAt=new DateTimeOffset(yesterday.ToDateTime(new TimeOnly(12,0)),TimeSpan.FromHours(7)).ToUniversalTime();
            var payment=await db.Payments.SingleAsync();payment.PaidAt=paidAt;payment.Status="PARTIALLY_REFUNDED";
            var order=await db.Orders.SingleAsync();order.Status="CANCELLED";order.DeliveredAt=null;
            db.Add(new Refund{PaymentId=data.Payment.Id,Amount=25000,Status="COMPLETED",Destination="ORIGINAL",CompletedAt=DateTimeOffset.UtcNow,CreatedAt=DateTimeOffset.UtcNow});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var before=await f.Reports.InsightsAsync(f.Admin.Id,new(yesterday,yesterday),default);
            var after=await f.Reports.InsightsAsync(f.Admin.Id,new(today,today),default);
            Assert.Equal(100000,before.Overview.Period["onlinePaid"]);
            Assert.Equal(0,after.Overview.Period["customerPaid"]);
            Assert.Equal(25000,after.Overview.Period["refundPaid"]);
            Assert.Equal(0,after.Overview.Balances["refundPending"]);
            Assert.Equal(-25000,after.Overview.Period["customerPaidNet"]);
            Assert.Equal(0,after.Overview.Period["cashOutgoing"]);
            Assert.Empty(await db.Set<ShopLedgerEntry>().ToArrayAsync());
        });
    }

    [Fact]
    public async Task AdminReportingFeeFollowsActualSettlementAndPreservesVoucherAccrual()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            await f.Add("ADMIN-SETTLED-FEE",8,"ONLINE");
            (await db.SellerSettlements.SingleAsync()).PlatformVoucherSubsidy=12000;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var delivered=today.AddDays(-8);
            var before=await f.Reports.InsightsAsync(f.Admin.Id,new(delivered,delivered),default);
            Assert.Equal(0,before.Performance.RevenueNet);Assert.Equal(12000,before.Performance.VoucherCost);
            Assert.Equal(5000,(await f.Reports.OverviewAsync(f.Admin.Id,new(delivered,delivered),default)).Period["platformFee"]);
            Assert.True(await f.Ledger.SettleOneAsync(default));db.ChangeTracker.Clear();
            var after=await f.Reports.InsightsAsync(f.Admin.Id,new(today,today),default);
            Assert.Equal(5000,after.Performance.RevenueNet);Assert.Equal(0,after.Performance.VoucherCost);
            Assert.Equal(95000,after.Overview.Period["shopSettled"]);
            Assert.Equal(0,after.Overview.Period["shopPaid"]);
            var rows=await f.Reports.RecordsAsync(f.Admin.Id,"REVENUE",new(today,today,SettledFeesOnly:true),default);
            Assert.Equal(after.Performance.RevenueNet,rows.Items.Sum(r=>r.Amount));
            Assert.Equal(0,(await f.Reports.InsightsAsync(f.Admin.Id,new(delivered,delivered),default)).Performance.RevenueNet);
        });
    }

    [Theory]
    [InlineData("ONLINE")]
    [InlineData("WALLET")]
    public async Task AdminReportingTotalEqualsOnlinePlusCodWithoutInventingCash(string method)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            await f.Add("ADMIN-PAYMENT-TOTAL",0,method,earnings:false);
            var order=await db.Orders.SingleAsync();order.Status="PENDING";order.DeliveredAt=null;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var q=new FinancePeriod(today,today);
            var result=await f.Reports.InsightsAsync(f.Admin.Id,q,default);var p=result.Overview.Period;
            Assert.Equal(100000,p["customerPaid"]);Assert.Equal(p["customerPaid"],p["onlinePaid"]+p["codCollected"]);
            Assert.Equal(0,p["cashIncoming"]);Assert.Equal(0,result.Overview.Balances["shopPending"]);
            Assert.Equal(p["onlinePaid"],(await f.Reports.RecordsAsync(f.Admin.Id,"ONLINE_PAYMENTS",q,default)).Items.Sum(r=>r.Amount));
            Assert.Equal(0,result.Performance.RevenueNet);
        });
    }

    [Fact]
    public async Task AdminReportingPendingIncludesDeliveredPreviewWithoutWritingSettlement()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            await f.Add("ADMIN-PENDING-PREVIEW",0,"ONLINE",earnings:false);
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            var result=await f.Reports.InsightsAsync(f.Admin.Id,new(today,today),default);
            Assert.Equal(95000,result.Overview.Balances["shopPending"]);
            Assert.Empty(await db.SellerSettlements.ToArrayAsync());Assert.Empty(await db.Set<ShopLedgerEntry>().ToArrayAsync());
            Assert.Equal(0,result.Performance.RevenueNet);
        });
    }
}
