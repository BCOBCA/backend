using BCOBCA.BLL.Common;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task FinancialReviewAlertAndDetailsIncludeTheSameOldOrdersWithoutRequiringSettlement()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var ids=new List<Guid>();
            for(var i=0;i<6;i++)
            {
                var data=await f.Add("REVIEW-OLD-"+i,40,"MOMO",earnings:false);ids.Add(data.Order.Id);
                var order=await db.Orders.SingleAsync(o=>o.Id==data.Order.Id);order.FinanceReviewRequired=true;
                if(i==1){order.Status="PENDING";order.DeliveredAt=null;}
                if(i==2)db.SellerOrders.RemoveRange(await db.SellerOrders.Where(s=>s.OrderId==order.Id).ToArrayAsync());
                if(i==3){order.FinanceReviewRequired=false;order.PlatformFeeRateSnapshot=null;}
                if(i==4)order.Status="CANCELLED";
                if(i==5)(await db.SellerOrders.SingleAsync(s=>s.OrderId==order.Id)).TotalAmount=0;
                await db.SaveChangesAsync();db.ChangeTracker.Clear();
            }
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            var q=new BCOBCA.BLL.DTOs.FinancePeriod(today,today,Status:"FINANCE_REVIEW");
            var insights=await f.Reports.InsightsAsync(f.Admin.Id,q with{Status=null},default);var overview=insights.Overview;
            Assert.Equal(6,overview.Balances["financialReviewCount"]);
            Assert.Equal(6,Assert.Single(insights.Alerts,a=>a.Key=="REVIEW").Count);
            var rows=await f.Reports.RecordsAsync(f.Admin.Id,"SETTLEMENTS",q,default);
            Assert.Equal(6,rows.TotalItems);Assert.Equal(ids.OrderBy(x=>x),rows.Items.Select(r=>r.OrderId!.Value).OrderBy(x=>x));
            Assert.All(rows.Items,r=>{Assert.Equal("FINANCE_REVIEW",r.Status);Assert.False(string.IsNullOrWhiteSpace(r.Reason));});
            Assert.Contains("Thiếu tỷ lệ phí sàn gốc",Assert.Single(rows.Items,r=>r.OrderId==ids[3]).Reason);
            var page=await f.Reports.RecordsAsync(f.Admin.Id,"SETTLEMENTS",q with{Page=2,PageSize=2},default);
            Assert.Equal(6,page.TotalItems);Assert.Equal(2,page.Items.Count());
            var searched=await f.Reports.RecordsAsync(f.Admin.Id,"SETTLEMENTS",q with{Search="REVIEW-OLD-2"},default);
            Assert.Equal(ids[2],Assert.Single(searched.Items).OrderId);
            var older=q with{From=today.AddDays(-60),To=today.AddDays(-50)};
            Assert.Equal(0,(await f.Reports.OverviewAsync(f.Admin.Id,older with{Status=null},default)).Balances["financialReviewCount"]);
            Assert.Empty((await f.Reports.RecordsAsync(f.Admin.Id,"SETTLEMENTS",older,default)).Items);
            foreach(var order in await db.Orders.ToArrayAsync()){order.FinanceReviewRequired=false;order.PlatformFeeRateSnapshot=.05m;}
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.Equal(0,(await f.Reports.OverviewAsync(f.Admin.Id,q with{Status=null},default)).Balances["financialReviewCount"]);
            Assert.Empty((await f.Reports.RecordsAsync(f.Admin.Id,"SETTLEMENTS",q,default)).Items);
        });
    }
}
