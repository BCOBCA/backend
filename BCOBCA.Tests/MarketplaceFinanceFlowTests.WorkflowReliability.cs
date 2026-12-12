// Regression tests for the three reviewed commerce workflow failures.
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Text.Json;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(2000)]
    public async Task Workflow_ReturnedUnpaidCodReleasesUnaccruedSponsorship(int previouslyReleased)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize(platformCapital: 1000000);
            var affiliate=await AddProductAffiliate(db,"AUDIT-RETURN-AFF");
            var product=await db.Products.SingleAsync();product.AffiliateV2Enabled=true;product.AffiliateShopRate=.1m;
            var sponsor=new AffiliateSponsorship{Name="Audit return budget",Status="ACTIVE",Rate=.05m,Budget=10000,StartsAt=DateTimeOffset.UtcNow.AddDays(-1),EndsAt=DateTimeOffset.UtcNow.AddDays(1)};
            db.Add(sponsor);await db.SaveChangesAsync(); await f.FundSponsorshipsAsync();db.ChangeTracker.Clear();
            var links=new AffiliateLinkService(f.Repo,ProductProgramConfig());var link=await links.CreateAsync(affiliate.User.Id,product.Id,default);var visit=await links.TrackAsync(link.Code,null,null,default);
            var data=await f.Add("AUDIT-RETURN-COD",0,paid:false,earnings:false);
            await using(var tx=await f.Repo.BeginTransactionAsync(default)){
                var order=await db.Orders.SingleAsync();order.Status="SHIPPING";order.DeliveredAt=null;order.ProtectionExpiresAt=null;
                var shipment=await db.Shipments.SingleAsync();shipment.Status="returning";shipment.DeliveredAt=null;shipment.ShippedAt=DateTimeOffset.UtcNow.AddHours(-1);
                await AffiliateProductSources.CaptureAsync(f.Repo,order,await db.OrderItems.ToArrayAsync(),visit.Token,default);await f.Repo.SaveChangesAsync();await tx.CommitAsync();
            }
            db.ChangeTracker.Clear();Assert.Equal(5000,(await db.Set<AffiliateSponsorship>().SingleAsync()).CommittedAmount);
            Assert.False(await AffiliateSponsorshipBudget.ReleaseCancelledOneAsync(f.Repo,default));db.ChangeTracker.Clear();
            if(previouslyReleased>0){
                sponsor=await db.Set<AffiliateSponsorship>().SingleAsync();sponsor.CommittedAmount-=previouslyReleased;sponsor.ReleasedAmount+=previouslyReleased;
                AffiliateSponsorshipBudget.Entry(f.Repo,sponsor,await db.OrderItems.SingleAsync(),"RELEASE","workflow-prior-release",previouslyReleased);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            }
            await using(var tx=await f.Repo.BeginTransactionAsync(default)){
                (await db.Shipments.SingleAsync()).Status="returned";
                await TestOrders.Create(f.Repo,f.Config,f.Finance).ApplyCarrierStatusAsync(data.Order.Id,"returned",false,default);
                await tx.CommitAsync();
            }
            db.ChangeTracker.Clear();Assert.Equal("RETURNED",(await db.Orders.SingleAsync()).Status);
            Assert.Empty(await db.Set<AffiliateCommission>().ToArrayAsync());Assert.Empty(await db.Set<Refund>().ToArrayAsync());
            // Paid returns belong to the refund path, even if accrual is missing.
            var payment=await db.Payments.SingleAsync();payment.Status="PAID";payment.PaidAt=DateTimeOffset.UtcNow;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.False(await AffiliateSponsorshipBudget.ReleaseCancelledOneAsync(f.Repo,default));db.ChangeTracker.Clear();
            payment=await db.Payments.SingleAsync();payment.Status="PENDING";payment.PaidAt=null;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            async Task Release(){
                await using var other=new ApplicationDbContext(options);var repo=new BCOBCA.DAL.Repositories.CommerceStore(other);
                try{await AffiliateSponsorshipBudget.ReleaseCancelledOneAsync(repo,default);}
                catch(Exception ex)when(DatabaseConflicts.IsConcurrency(ex)){ }
            }
            await Task.WhenAll(Release(),Release());db.ChangeTracker.Clear();
            Assert.Equal(0,(await db.Set<AffiliateSponsorship>().SingleAsync()).CommittedAmount);
            Assert.Equal(5000,(await db.Set<AffiliateSponsorship>().SingleAsync()).ReleasedAmount);
            Assert.False(await AffiliateSponsorshipBudget.ReleaseCancelledOneAsync(f.Repo,default));
        });
    }

    [Fact]
    public async Task Workflow_CreationLeasePreventsAnotherWorkerFromSendingWhileFirstCallIsOutstanding()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();await f.Add("LEASE-CREATE",0,paid:false,earnings:false);
            var order=await db.Orders.SingleAsync();order.Status="CONFIRMED";order.DeliveredAt=null;order.ProtectionExpiresAt=null;
            var shipment=await db.Shipments.SingleAsync();shipment.Status="PENDING";shipment.TrackingCode="";shipment.DeliveredAt=null;shipment.RequestJson="{\"cod_amount\":100000}";
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var finish=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var calls=0;
            using var http=new HttpClient(new Handler(async _=>{
                Interlocked.Increment(ref calls);entered.SetResult();await finish.Task;
                return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("{\"code\":200,\"data\":{\"order_code\":\"GHN-LEASE\"}}")};
            }));
            var first=new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);
            var running=first.CreateOneAsync(default);
            try{
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(15));
                await using var secondDb=new ApplicationDbContext(options);var secondFixture=new Fixture(secondDb);
                var second=new GhnFulfillmentService(secondFixture.Repo,new GhnQuoteClient(http,f.Config),TestOrders.Create(secondFixture.Repo,f.Config,secondFixture.Finance),secondFixture.Ledger);
                Assert.False(await second.CreateOneAsync(default));Assert.Equal(1,calls);
                // Simulate an expired lease while the original response is still
                // outstanding. The new owner recovers the provider's existing code.
                var expired=await secondDb.Shipments.SingleAsync();expired.NextAttemptAt=DateTimeOffset.UtcNow.AddSeconds(-1);await secondDb.SaveChangesAsync();secondDb.ChangeTracker.Clear();
                using var recoveredHttp=new HttpClient(new Handler(request=>{
                    Assert.Contains("detail-by-client-code",request.RequestUri!.AbsoluteUri);
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(new{code=200,data=new{order_code="GHN-LEASE",client_order_code="LEASE-CREATE",shop_id=123,status="ready_to_pick",cod_amount=100000}}))});
                }));
                var recovery=new GhnFulfillmentService(secondFixture.Repo,new GhnQuoteClient(recoveredHttp,f.Config),TestOrders.Create(secondFixture.Repo,f.Config,secondFixture.Finance),secondFixture.Ledger);
                Assert.True(await recovery.CreateOneAsync(default));
            }finally{finish.TrySetResult();await running;}
            db.ChangeTracker.Clear();shipment=await db.Shipments.SingleAsync();Assert.Equal("GHN-LEASE",shipment.TrackingCode);Assert.Equal(2,shipment.CreationAttempts);
            Assert.Single(await db.Set<OrderStatusHistory>().Where(h=>h.NewStatus=="GHN:ready_to_pick").ToArrayAsync());Assert.Equal(1,calls);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Workflow_RecoveryCreatesOnlyAfterAuthoritativeNotFound(bool missing)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();await f.Add("RECOVERY-MISSING",0,paid:false,earnings:false);
            var order=await db.Orders.SingleAsync();order.Status="CONFIRMED";order.DeliveredAt=null;order.ProtectionExpiresAt=null;
            var shipment=await db.Shipments.SingleAsync();shipment.Status="PENDING";shipment.TrackingCode="";shipment.DeliveredAt=null;shipment.RequestJson="{\"cod_amount\":100000}";shipment.CreationAttempts=1;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();var creates=0;
            using var http=new HttpClient(new Handler(request=>{
                if(request.Method==HttpMethod.Get)return Task.FromResult(new HttpResponseMessage(missing?HttpStatusCode.BadRequest:HttpStatusCode.Forbidden){Content=new StringContent(JsonSerializer.Serialize(new{code=missing?400:403,message=missing?"Đơn hàng không tồn tại":"Permission denied"}))});
                creates++;return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("{\"code\":200,\"data\":{\"order_code\":\"GHN-RETRY\"}}")});
            }));
            var service=new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);
            Assert.True(await service.CreateOneAsync(default));db.ChangeTracker.Clear();
            Assert.Equal(missing?1:0,creates);shipment=await db.Shipments.SingleAsync();Assert.Equal(missing?"GHN-RETRY":"",shipment.TrackingCode);
            if(!missing){Assert.Equal("PENDING",shipment.Status);Assert.NotNull(shipment.NextAttemptAt);}
        });
    }

    [Theory]
    [InlineData("ready_to_pick")]
    [InlineData("picked")]
    [InlineData("delivered")]
    public async Task Workflow_UnknownGhnCreationCannotBeLocallyCancelledWithoutCarrierReconciliation(string recoveredStatus)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("AUDIT-ORPHAN",0,paid:false,earnings:false);
            var order=await db.Orders.SingleAsync();order.Status="CONFIRMED";order.DeliveredAt=null;order.ProtectionExpiresAt=null;
            var shipment=await db.Shipments.SingleAsync();shipment.Status="PENDING";shipment.TrackingCode="";shipment.DeliveredAt=null;shipment.RequestJson="{\"cod_amount\":100000,\"client_order_code\":\"AUDIT-ORPHAN\"}";
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var providerCreated=false;using var stop=new CancellationTokenSource();
            using var http=new HttpClient(new Handler(_=>{providerCreated=true;stop.Cancel();return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("{\"code\":200,\"data\":{\"order_code\":\"GHN-ALREADY-CREATED\"}}")});}));
            var orders=TestOrders.Create(f.Repo,f.Config,f.Finance);var service=new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),orders,f.Ledger);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>service.CreateOneAsync(stop.Token));db.ChangeTracker.Clear();Assert.True(providerCreated);
            shipment=await db.Shipments.SingleAsync();Assert.Equal("",shipment.TrackingCode);Assert.Equal(1,shipment.CreationAttempts);
            await Assert.ThrowsAsync<BusinessException>(()=>orders.TransitionAsync(f.Admin.Id,data.Order.Id,new("CANCELLED"),default));db.ChangeTracker.Clear();
            Assert.NotEqual("CANCELLED",(await db.Orders.SingleAsync()).Status);
            shipment=await db.Shipments.SingleAsync();shipment.NextAttemptAt=DateTimeOffset.UtcNow.AddSeconds(-1);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            using var recoveryHttp=new HttpClient(new Handler(request=>{
                Assert.Equal(HttpMethod.Get,request.Method);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(new{code=200,data=new{order_code="GHN-ALREADY-CREATED",client_order_code="AUDIT-ORPHAN",shop_id=123,status=recoveredStatus,cod_amount=100000,updated_date=DateTimeOffset.UtcNow.AddSeconds(-1)}}))});
            }));
            var recovery=new GhnFulfillmentService(f.Repo,new GhnQuoteClient(recoveryHttp,f.Config),orders,f.Ledger);
            Assert.True(await recovery.CreateOneAsync(default));db.ChangeTracker.Clear();
            shipment=await db.Shipments.SingleAsync();Assert.Equal("GHN-ALREADY-CREATED",shipment.TrackingCode);Assert.Equal(recoveredStatus,shipment.Status);
            if(recoveredStatus=="picked")Assert.Equal("SHIPPING",(await db.Orders.SingleAsync()).Status);
            if(recoveredStatus=="delivered"){Assert.Equal("COMPLETED",(await db.Orders.SingleAsync()).Status);Assert.Equal("PAID",(await db.Payments.SingleAsync()).Status);}
        });
    }

    [Theory]
    [InlineData(false,0,false)]
    [InlineData(true,0,false)]
    [InlineData(false,30000,false)]
    [InlineData(true,30000,false)]
    [InlineData(true,30000,true)]
    public async Task Workflow_LateCodInOpenMonthRemainsProcessableAfterPreviousFinancialMonthLock(bool historicalProviderTime,int priorCollection,bool legacyCollection)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("AUDIT-CLOSED-COD",0,paid:false,earnings:false);
            var day=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var current=new DateOnly(day.Year,day.Month,1);var delivered=CarrierMonthlyRules.Start(current).AddHours(-1);
            var order=await db.Orders.SingleAsync();order.Status="SHIPPING";order.DeliveredAt=null;order.ProtectionExpiresAt=null;
            var shipment=await db.Shipments.SingleAsync();shipment.Status="delivering";shipment.DeliveredAt=null;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var cod=priorCollection;var at=delivered;
            using var http=new HttpClient(new Handler(_=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(new{code=200,data=new{order_code=data.Shipment.TrackingCode,shop_id=123,status="delivered",cod_amount=cod,updated_date=at}}))})));
            var service=new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);
            await service.CallbackAsync(new(123,data.Shipment.TrackingCode!,data.Order.OrderCode,"switch_status","delivered",delivered),default);db.ChangeTracker.Clear();
            if(legacyCollection){
                // Represent pre-journal data: authenticated event + shipment cache.
                db.RemoveRange(await db.Set<CarrierCodCollection>().ToArrayAsync());await db.SaveChangesAsync();db.ChangeTracker.Clear();
            }
            await f.Ledger.ClosePeriodAsync(f.Admin.Id,new(current.AddMonths(-1),"AUDIT-CLOSED-PERIOD","Lock prior financial month before late current-month COD"),default);db.ChangeTracker.Clear();
            cod=100000;at=historicalProviderTime?delivered.AddMinutes(1):DateTimeOffset.UtcNow.AddSeconds(-1);
            await service.CallbackAsync(new(123,data.Shipment.TrackingCode!,data.Order.OrderCode,"cod","delivered",at),default);db.ChangeTracker.Clear();
            Assert.Equal("PAID",(await db.Payments.SingleAsync()).Status);Assert.Equal(100000,await db.Set<CarrierCodCollection>().SumAsync(c=>c.Amount));
            Assert.Equal(delivered,(await db.Shipments.SingleAsync()).DeliveredAt);
            await service.CallbackAsync(new(123,data.Shipment.TrackingCode!,data.Order.OrderCode,"cod","delivered",at),default);db.ChangeTracker.Clear();
            Assert.Equal(priorCollection>0?2:1,await db.Set<CarrierCodCollection>().CountAsync());
            var collection=await db.Set<CarrierCodCollection>().OrderByDescending(c=>c.CollectedAt).FirstAsync();Assert.True(collection.CollectedAt>=CarrierMonthlyRules.Start(current));
            if(historicalProviderTime){
                var audit=await db.Set<AuditLog>().SingleAsync(a=>a.Action=="LATE_COD_POSTED");Assert.Equal(collection.Id,audit.EntityId);
                using var details=JsonDocument.Parse(audit.Details!);Assert.Equal(at,details.RootElement.GetProperty("ProviderCollectedAt").GetDateTimeOffset());
            }
            Assert.Single(await db.SellerSettlements.ToArrayAsync());
            Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
            var oldReport=await f.Reports.OverviewAsync(f.Admin.Id,new(current.AddMonths(-1),current.AddDays(-1)),default);
            var currentReport=await f.Reports.OverviewAsync(f.Admin.Id,new(current,day),default);
            Assert.Equal(0,oldReport.Period["platformFee"]);Assert.Equal(priorCollection,oldReport.Period["customerPaid"]);
            Assert.Equal(5000,currentReport.Period["platformFee"]);Assert.Equal(100000-priorCollection,currentReport.Period["customerPaid"]);
            if((await db.Orders.SingleAsync()).ProtectionExpiresAt<=DateTimeOffset.UtcNow){
                Assert.True(await f.Ledger.SettleOneAsync(default));db.ChangeTracker.Clear();Assert.False(await f.Ledger.SettleOneAsync(default));
            }
            // A cache edit without matching immutable evidence must still be rejected.
            shipment=await db.Shipments.SingleAsync();shipment.CollectedCodAmount++;
            await Assert.ThrowsAsync<BCOBCA.DAL.Repositories.FinancePeriodClosedException>(()=>f.Repo.SaveChangesAsync());db.ChangeTracker.Clear();
            shipment=await db.Shipments.SingleAsync();shipment.DeliveredAt=shipment.DeliveredAt!.Value.AddDays(1);
            await Assert.ThrowsAsync<BCOBCA.DAL.Repositories.FinancePeriodClosedException>(()=>f.Repo.SaveChangesAsync());db.ChangeTracker.Clear();
            var settlement=await db.SellerSettlements.SingleAsync();settlement.FeeAmount++;
            await Assert.ThrowsAsync<BCOBCA.DAL.Repositories.FinancePeriodClosedException>(()=>f.Repo.SaveChangesAsync());db.ChangeTracker.Clear();
        });
    }

}
