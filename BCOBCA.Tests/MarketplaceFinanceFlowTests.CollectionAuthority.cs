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
    public async Task AdminDeliveryFlagCannotInventCodCollectionOrCustomerPayment()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("NO-INVENTED-COD",0,paid:false,earnings:false);
            (await db.Orders.SingleAsync()).Status="SHIPPING";await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var orders=new OrderService(f.Repo,f.Config,f.Finance,new NoQuote());
            await Assert.ThrowsAsync<BusinessException>(()=>orders.TransitionAsync(f.Admin.Id,data.Order.Id,new OrderStatusRequest("COMPLETED",true),default));db.ChangeTracker.Clear();
            Assert.Equal("PENDING",(await db.Payments.SingleAsync()).Status);Assert.Empty(await db.PaymentTransactions.ToArrayAsync());Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
            await orders.TransitionAsync(f.Admin.Id,data.Order.Id,new OrderStatusRequest("COMPLETED",false),default);db.ChangeTracker.Clear();
            Assert.Equal("COMPLETED",(await db.Orders.SingleAsync()).Status);Assert.Equal("UNPAID",(await db.Orders.SingleAsync()).PaymentStatus);
        });
    }
}
