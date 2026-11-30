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
    public async Task ZeroCashDeliveryNeedsNoCodCollectionAndNeverPostsZeroMoney()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            await f.Add("NO-CUSTOMER-CASH",8,paid:false,earnings:false);
            var order=await db.Orders.SingleAsync();order.Status="SHIPPING";order.Subtotal=0;order.TotalAmount=0;
            (await db.Payments.SingleAsync()).Amount=0;
            var seller=await db.Set<SellerOrder>().SingleAsync();seller.Subtotal=0;seller.TotalAmount=0;
            var item=await db.Set<OrderItem>().SingleAsync();item.UnitPrice=0;item.TotalPrice=0;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var orders=new OrderService(f.Repo,f.Config,f.Finance,new NoQuote());
            await orders.TransitionAsync(f.Admin.Id,order.Id,new OrderStatusRequest("COMPLETED",false),default);db.ChangeTracker.Clear();
            Assert.Equal("COMPLETED",(await db.Orders.SingleAsync()).Status);Assert.Equal("PAID",(await db.Payments.SingleAsync()).Status);
            Assert.Empty(await db.PaymentTransactions.ToArrayAsync());Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
            Assert.True(await f.Ledger.SettleOneAsync(default));db.ChangeTracker.Clear();Assert.False(await f.Ledger.SettleOneAsync(default));
            Assert.Empty(await db.Set<ShopLedgerEntry>().ToArrayAsync());
            var today=BCOBCA.BLL.Common.CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            Assert.Empty((await f.Reports.RecordsAsync(f.Admin.Id,"CASH",new FinancePeriod(today.AddDays(-10),today),default)).Items);
        });
    }
}
