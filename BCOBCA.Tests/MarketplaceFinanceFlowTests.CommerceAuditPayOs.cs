using System.Net;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task CommerceAuditPayOsOnTimeTransferSurvivesDelayedVerification()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var id = await OrderFlowQrAsync(db,f,true);
            var created = await db.Orders.Select(o => o.CreatedAt).SingleAsync();
            (await db.Payments.SingleAsync()).CreatedAt=created;
            var variant = await db.ProductVariants.SingleAsync(); variant.ReservedQuantity = 1;
            db.Add(new InventoryReservation { OrderId=id, VariantId=variant.Id, Quantity=1, Status="HELD", ExpiresAt=created.AddMinutes(15), CreatedAt=created });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            using var http = new HttpClient(new OrderFlowMoneyHandler(_ => OrderFlowPayOsResponse(100000,"PAID",created.AddMinutes(14))));
            var service = OrderFlowPayOs(f,http);
            await service.RefreshAsync(f.Buyer.Id,id,default); db.ChangeTracker.Clear();
            await service.RefreshAsync(f.Buyer.Id,id,default); db.ChangeTracker.Clear();
            Assert.Equal("PENDING",await db.Orders.Select(o => o.Status).SingleAsync());
            Assert.Equal("PAID",await db.Payments.Select(p => p.Status).SingleAsync());
            Assert.Equal("HELD",await db.Set<InventoryReservation>().Select(r => r.Status).SingleAsync());
            Assert.False(await db.Refunds.AnyAsync());
            Assert.Single(await db.PaymentTransactions.ToArrayAsync());
        });
    }

    [Fact]
    public async Task CommerceAuditReservationSweepDoesNotCancelReferencedQrBeforeReconciliation()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var id = await OrderFlowQrAsync(db,f,true);
            Assert.Equal(0,await TestOrders.Create(f.Repo,f.Config,f.Finance).ExpireOneReservationAsync(default));
            db.ChangeTracker.Clear();
            Assert.Equal("AWAITING_PAYMENT",await db.Orders.Where(o=>o.Id==id).Select(o=>o.Status).SingleAsync());
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CommerceAuditPayOsWorkerRecoversMissingWebhookAndBacksOffOutages(bool outage)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var id=await OrderFlowQrAsync(db,f,outage);var calls=0;
            using var http=new HttpClient(new OrderFlowMoneyHandler(_=>{
                calls++;
                if(outage)throw new HttpRequestException("Synthetic provider outage");
                return OrderFlowPayOsResponse(100000,"PAID",DateTimeOffset.UtcNow.AddSeconds(-1));
            }));
            var service=OrderFlowPayOs(f,http);
            if(outage)await Assert.ThrowsAsync<BCOBCA.BLL.Common.BusinessException>(()=>service.ReconcileOneAsync(default));
            else Assert.True(await service.ReconcileOneAsync(default));
            db.ChangeTracker.Clear();
            Assert.False(await service.ReconcileOneAsync(default));
            Assert.Equal(1,calls);
            Assert.Equal(outage?"AWAITING_PAYMENT":"PENDING",await db.Orders.Where(o=>o.Id==id).Select(o=>o.Status).SingleAsync());
            Assert.Equal(outage?"PENDING":"PAID",await db.Payments.Select(p=>p.Status).SingleAsync());
            Assert.Equal(outage?0:1,await db.PaymentTransactions.CountAsync());
            Assert.Equal(outage?"REVIEW":"PAID",(await service.ReadAsync(f.Buyer.Id,id,default)).Status);
            Assert.Equal(outage?1:0,await db.Set<AuditLog>().CountAsync(a=>a.Action=="PAYOS_RECONCILIATION_REVIEW"));
        });
    }

    [Fact]
    public async Task CommerceAuditPayOsAbandonChecksBankBeforeReleasingDraft()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var id=await OrderFlowQrAsync(db,f,false);
            using var http=new HttpClient(new OrderFlowMoneyHandler(_=>OrderFlowPayOsResponse(100000,"PAID",DateTimeOffset.UtcNow.AddSeconds(-1))));
            var result=await OrderFlowPayOs(f,http).AbandonVerifiedAsync(f.Buyer.Id,id,default);db.ChangeTracker.Clear();
            Assert.Equal("PAID",result.Status);
            Assert.Equal("PENDING",await db.Orders.Select(o=>o.Status).SingleAsync());
            Assert.False(await db.Refunds.AnyAsync());
        });
    }

    [Fact]
    public async Task CommerceAuditPayOsHistoricalCancelledSessionStillReconcilesWithoutResurrection()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var id=await OrderFlowQrAsync(db,f,true);
            var order=await db.Orders.SingleAsync();order.Status="CANCELLED";order.CreatedAt=DateTimeOffset.UtcNow.AddDays(-30);
            await db.SaveChangesAsync();db.ChangeTracker.Clear();var calls=0;
            using var http=new HttpClient(new OrderFlowMoneyHandler(_=>{calls++;return OrderFlowPayOsResponse(100000,"PAID",DateTimeOffset.UtcNow.AddSeconds(-1));}));
            var service=OrderFlowPayOs(f,http);
            Assert.True(await service.ReconcileOneAsync(default));db.ChangeTracker.Clear();
            Assert.False(await service.ReconcileOneAsync(default));
            Assert.Equal(1,calls);
            Assert.Equal("CANCELLED",await db.Orders.Where(o=>o.Id==id).Select(o=>o.Status).SingleAsync());
            Assert.Equal("REFUNDED",await db.Payments.Select(p=>p.Status).SingleAsync());
            Assert.Equal(100000,await db.Set<UserWallet>().Select(w=>w.AvailableBalance).SingleAsync());
            Assert.Single(await db.Refunds.ToArrayAsync());
        });
    }
}
