using System.Text.Json;
using System.Net;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.Services;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task ConcurrentAutomaticShippingWorkersCreateOnlyOneShopDebt()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("AUTO-CONCURRENT-DEBT",1,"MOMO",earnings:false);
            var charge=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Reference="AUTO-CONCURRENT-ACTUAL",ActualAmount=20000,ActualConfirmedAt=DateTimeOffset.UtcNow,Payer="UNASSIGNED"};
            var complaint=new OrderComplaint{OrderId=data.Order.Id,UserId=f.Buyer.Id,Status="RESOLVED",Subject="Verified shop fault",Resolution="Wrong item evidence verified"};
            db.AddRange(charge,complaint);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await f.Ledger.RecordShippingConclusionAsync(f.Admin.Id,"COMPLAINT",complaint.Id,new("SHOP_FAULT","CONCURRENT-CASE"),default);db.ChangeTracker.Clear();
            var work=Assert.Single(await f.Ledger.PendingAutomaticShippingAsync(default),w=>w.ChargeId==charge.Id);
            async Task Attempt(){await using var other=new ApplicationDbContext(options);var worker=new Fixture(other);
                try{await worker.Ledger.ProcessAutomaticShippingAsync(work,default);}
                catch(Exception ex) when(DatabaseConflicts.IsConcurrency(ex)){} }
            await Task.WhenAll(Attempt(),Attempt());db.ChangeTracker.Clear();await DrainShippingAutomation(f,db);
            Assert.Single(await db.Set<ShippingChargeEvent>().Where(e=>e.Reference.StartsWith("shipping-auto:")).ToArrayAsync());
            Assert.Single(await db.Set<ShopLedgerEntry>().Where(e=>e.Type=="SHIPPING_DEBIT").ToArrayAsync());
            Assert.Equal(20000,(await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default)).Summary.DebtBalance);
        });
    }

    [Fact]
    public async Task AutomaticLiabilityAdjustsOpenPeriodWithoutChangingClosedFeeHistory()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("AUTO-CLOSED-HISTORY",0,"MOMO",earnings:false);
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var month=new DateOnly(today.Year,today.Month,1);var previous=month.AddMonths(-1);
            var at=new DateTimeOffset(month.ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(7)).AddMinutes(-5).ToUniversalTime();
            var charge=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Reference="AUTO-CLOSED-ACTUAL",ActualAmount=20000,ActualConfirmedAt=at,CreatedAt=at,Payer="UNASSIGNED"};
            var complaint=new OrderComplaint{OrderId=data.Order.Id,UserId=f.Buyer.Id,Status="RESOLVED",Subject="Verified platform incident",Resolution="Platform fault evidence verified"};
            db.AddRange(charge,complaint);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await f.Ledger.ClosePeriodAsync(f.Admin.Id,new(previous,"AUTO-CLOSE","Preserve closed shipping fee history"),default);db.ChangeTracker.Clear();
            await f.Ledger.RecordShippingConclusionAsync(f.Admin.Id,"COMPLAINT",complaint.Id,new("PLATFORM_FAULT","CASE-PLATFORM"),default);db.ChangeTracker.Clear();await DrainShippingAutomation(f,db);
            var old=await f.Reports.OverviewAsync(f.Admin.Id,new(previous,month.AddDays(-1)),default);
            var current=await f.Reports.OverviewAsync(f.Admin.Id,new(month,today),default);
            Assert.Equal(20000,old.Period["shippingTotal"]);Assert.Equal(0,old.Period["platformShippingCost"]);
            Assert.Equal(0,current.Period["shippingTotal"]);Assert.Equal(20000,current.Period["platformShippingCost"]);
            var movement=await db.Set<ShippingChargeEvent>().SingleAsync(e=>e.Kind=="LIABILITY");Assert.True(movement.OccurredAt>at);Assert.Contains(complaint.Id.ToString(),movement.DetailsJson);
        });
    }

    [Fact]
    public async Task AmbiguousReturnLinkRemainsRetryableUntilOtherCaseIsRejected()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("AUTO-RETURN-LINK",3,"MOMO",quantity:2);
            var first=await f.Cases.RequestAsync(f.Buyer.Id,data.Order.Id,"first-return",new("First eligible partial return","RETURN_REFUND",[new(data.Item.Id,1)],[f.ReturnProof()]),default);db.ChangeTracker.Clear();
            await f.Cases.DecideAsync(f.Owner.Id,f.Shop.Id,first,new("ACCEPT","Accept first partial return",[]),default);db.ChangeTracker.Clear();
            await f.ReturnDeliveredAsync(first, "FIRST-PARTIAL-RETURN");
            await f.Cases.ShipmentAsync(f.Buyer.Id,first,new("GHN","FIRST-PARTIAL-RETURN","Returned goods handed over"),default);db.ChangeTracker.Clear();
            await f.Cases.InspectAsync(f.Owner.Id,f.Shop.Id,first,new("RECEIVED","Returned goods received"),default);db.ChangeTracker.Clear();
            await f.Cases.InspectAsync(f.Owner.Id,f.Shop.Id,first,new("ACCEPT","Return inspection accepted"),default);db.ChangeTracker.Clear();
            await f.SetOriginalRefundStatusAsync(f.Admin.Id,first,new("COMPLETED","FIRST-PARTIAL-REFUND",false,"Verified first partial refund",DateTimeOffset.UtcNow,50000),default);db.ChangeTracker.Clear();
            var second=await f.Cases.RequestAsync(f.Buyer.Id,data.Order.Id,"second-return",new("Second partial return request","RETURN_REFUND",[new(data.Item.Id,1)],[f.ReturnProof()]),default);db.ChangeTracker.Clear();
            var now=DateTimeOffset.UtcNow;
            var charge=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Kind="CUSTOMER_RETURN",Reference="AMBIGUOUS-RETURN-ACTUAL",ActualAmount=20000,ActualConfirmedAt=now,Payer="UNASSIGNED"};
            db.Add(charge);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var policy=new CustomerReturnPolicyEvidence("v1","published",data.Order.CreatedAt.AddDays(-1),"disclosed",data.Order.CreatedAt.AddHours(-1));
            await f.Ledger.RecordShippingConclusionAsync(f.Admin.Id,"REFUND",first,new("CUSTOMER_CHANGE_AFTER_DELIVERY","CASE-LINK",policy),default);db.ChangeTracker.Clear();
            var work=Assert.Single(await f.Ledger.PendingAutomaticShippingAsync(default),w=>w.ChargeId==charge.Id);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.ProcessAutomaticShippingAsync(work,default));db.ChangeTracker.Clear();
            Assert.False(await db.Set<AuditLog>().AnyAsync(a=>a.Action=="SHIPPING_AUTO_NOT_APPLICABLE"));
            await f.Cases.AdminDecisionAsync(f.Admin.Id,second,new("REJECT","Second return rejected after verification",[]),default);db.ChangeTracker.Clear();
            await DrainShippingAutomation(f,db);
            Assert.Equal(20000,(await f.Ledger.ShippingDetailAsync(f.Admin.Id,charge.Id,default)).CustomerLiability);
        });
    }

    [Fact]
    public async Task AutomaticSourcesPreserveManuallyPropagatedRelatedFeeDecisions()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("MANUAL-RELATED-PRECEDENCE",1,"MOMO",earnings:false);
            var first=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Kind="RETURN_TO_SENDER",Reference="RELATED-RETURN",ActualAmount=20000,ActualConfirmedAt=DateTimeOffset.UtcNow,Payer="UNASSIGNED"};
            var related=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Reference="RELATED-OUTBOUND",ActualAmount=10000,ActualConfirmedAt=DateTimeOffset.UtcNow,Payer="UNASSIGNED"};
            var a=new OrderComplaint{OrderId=data.Order.Id,UserId=f.Buyer.Id,Status="RESOLVED",Subject="Manual shop fault",Resolution="Verified shop fault"};
            var b=new OrderComplaint{OrderId=data.Order.Id,UserId=f.Buyer.Id,Status="RESOLVED",Subject="New platform fault",Resolution="Conflicting later case"};
            db.AddRange(first,related,a,b);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await f.Ledger.DecideShippingLiabilityAsync(f.Admin.Id,first.Id,new(Guid.NewGuid(),"SHOP_FAULT","MANUAL-CASE","Admin verified shop fault","COMPLAINT",a.Id),default);db.ChangeTracker.Clear();
            Assert.True(await db.Set<ShippingChargeEvent>().AnyAsync(e=>e.ShippingChargeId==related.Id&&e.Reference.StartsWith("shipping-related:")));
            await f.Ledger.RecordShippingConclusionAsync(f.Admin.Id,"COMPLAINT",b.Id,new("PLATFORM_FAULT","CONFLICT-CASE"),default);db.ChangeTracker.Clear();
            await DrainShippingAutomation(f,db);
            Assert.Equal(10000,(await f.Ledger.ShippingDetailAsync(f.Admin.Id,related.Id,default)).ShopLiability);
        });
    }

    [Fact]
    public async Task HistoricalManualInvoiceIsNotRepricedByAutomaticFailedShipmentPolling()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("MANUAL-LEGACY-FEE",0,"COD",paid:false,earnings:false);
            var order=await db.Orders.SingleAsync();order.DeliveredAt=null;order.Status="CANCELLED";
            var shipment=await db.Shipments.SingleAsync();shipment.Status="returned";shipment.DeliveredAt=null;shipment.ProviderUpdatedAt=DateTimeOffset.UtcNow.AddDays(-100);shipment.NextAttemptAt=null;
            var charge=new ShippingCharge{ShipmentId=shipment.Id,StoreId=f.Shop.Id,Reference="estimate:"+shipment.Id,ActualAmount=20000,ActualConfirmedAt=DateTimeOffset.UtcNow,Payer="PLATFORM"};
            db.Add(charge);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.Equal(20000,(await f.Ledger.ShippingDetailAsync(f.Admin.Id,charge.Id,default)).Amount);
            Assert.Empty(await db.Set<ShippingChargeEvent>().Where(e=>e.Kind=="INVOICE").ToArrayAsync());
            using var http=new HttpClient(new Handler(r=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(
                r.RequestUri!.AbsolutePath.EndsWith("/soc")
                    ?JsonSerializer.Serialize(new{code=200,data=new{order_code="MANUAL-LEGACY-FEE",detail=new{main_service=32000,total=32000}}})
                    :JsonSerializer.Serialize(new{code=200,data=new{order_code="MANUAL-LEGACY-FEE",shop_id=123,status="returned",cod_amount=100000,updated_date=DateTimeOffset.UtcNow}}))})));
            var service=new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);
            Assert.True(await service.SyncOneFailedFeeAsync(default));db.ChangeTracker.Clear();
            Assert.Equal(20000,(await f.Ledger.ShippingDetailAsync(f.Admin.Id,charge.Id,default)).Amount);
        });
    }

    [Theory]
    [InlineData("COD")]
    [InlineData("MOMO")]
    public async Task AutomaticCustomerReturnRequiresDisclosedPolicyAndReceiptAndNeverTransfersMoney(string method)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var data=await f.Add("AUTO-CUSTOMER-RETURN",3,method,quantity:2);
            var refundId=await f.Cases.RequestAsync(f.Buyer.Id,data.Order.Id,"auto-return",new("Eligible customer change of mind","RETURN_REFUND",[new(data.Item.Id,1)],[f.ReturnProof()]),default);db.ChangeTracker.Clear();
            await f.Cases.DecideAsync(f.Owner.Id,f.Shop.Id,refundId,new("ACCEPT","Accept eligible return",[]),default);db.ChangeTracker.Clear();
            var policy=new CustomerReturnPolicyEvidence("v1","published-terms",data.Order.CreatedAt.AddDays(-1),"checkout-notice",data.Order.CreatedAt.AddHours(-1));
            var input=new ShippingConclusionInput("CUSTOMER_CHANGE_AFTER_DELIVERY","CASE-POLICY",policy);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordShippingConclusionAsync(f.Admin.Id,"REFUND",refundId,input with{CustomerPolicy=policy with{PublishedAt=DateTimeOffset.UtcNow}},default));db.ChangeTracker.Clear();
            await f.Ledger.RecordShippingConclusionAsync(f.Admin.Id,"REFUND",refundId,input,default);db.ChangeTracker.Clear();
            var charge=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Kind="CUSTOMER_RETURN",Reference="AUTO-RETURN-ACTUAL",ActualAmount=20000,ActualConfirmedAt=DateTimeOffset.UtcNow,Payer="UNASSIGNED"};
            db.Add(charge);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var work=Assert.Single(await f.Ledger.PendingAutomaticShippingAsync(default),w=>w.ChargeId==charge.Id);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.ProcessAutomaticShippingAsync(work,default));db.ChangeTracker.Clear();
            await f.ReturnDeliveredAsync(refundId, "AUTO-RETURN-TRACKING");
            await f.Cases.ShipmentAsync(f.Buyer.Id,refundId,new("GHN","AUTO-RETURN-TRACKING","Returned goods handed over"),default);db.ChangeTracker.Clear();
            await f.Cases.InspectAsync(f.Owner.Id,f.Shop.Id,refundId,new("RECEIVED","Returned goods received"),default);db.ChangeTracker.Clear();
            await f.Cases.InspectAsync(f.Owner.Id,f.Shop.Id,refundId,new("ACCEPT","Inspection accepts returned goods"),default);db.ChangeTracker.Clear();
            await DrainShippingAutomation(f,db);
            var detail=await f.Ledger.ShippingDetailAsync(f.Admin.Id,charge.Id,default);
            Assert.Equal(20000,detail.CustomerLiability);Assert.Equal(0,detail.CustomerDeductionReserved);
            Assert.Empty(await db.Set<MarketplaceTransfer>().ToArrayAsync());Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
            Assert.NotEqual("COMPLETED",(await db.Refunds.SingleAsync()).Status);
        });
    }

    [Fact]
    public async Task SuccessfulCaseCannotAssignCustomerReturnFeesUsingCheckoutVoucher()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("AUTO-SUCCESS-SCOPE",1,"MOMO",earnings:false);
            var payment=await db.Payments.SingleAsync();
            var refund=new Refund{PaymentId=payment.Id,Amount=50000,Status="APPROVED",Mode="RETURN_REFUND",ReturnStage="INSPECTING",ReturnReceivedAt=DateTimeOffset.UtcNow,CreatedAt=DateTimeOffset.UtcNow};
            var charge=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Kind="CUSTOMER_RETURN",Reference="SUCCESS-RETURN-ACTUAL",ActualAmount=20000,ActualConfirmedAt=DateTimeOffset.UtcNow,Payer="UNASSIGNED"};
            db.AddRange(refund,charge);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await f.Ledger.RecordShippingConclusionAsync(f.Admin.Id,"REFUND",refund.Id,new("SUCCESS","CASE-NO-FAULT"),default);db.ChangeTracker.Clear();
            await DrainShippingAutomation(f,db);
            var detail=await f.Ledger.ShippingDetailAsync(f.Admin.Id,charge.Id,default);Assert.Equal(20000,detail.UnassignedLiability);Assert.Equal(0,detail.CustomerLiability);
        });
    }

    [Theory]
    [InlineData("GHN-DCD0A8","CUSTOMER_CHANGE_IN_TRANSIT")]
    [InlineData("GHN-DFC1A2","CUSTOMER_UNREACHABLE")]
    [InlineData("GHN-DCD1A5","CUSTOMER_REFUSAL")]
    [InlineData("GHN-DCD0A5","UNDETERMINED")]
    [InlineData("GHN-DCD0A6","UNDETERMINED")]
    [InlineData("GHN-FUTURE-UNKNOWN","UNDETERMINED")]
    public void GhnFailureReasonNeverInfersShopFaultFromAnUnverifiedDamageClaim(string code,string expected)
        =>Assert.Equal(expected,ShippingOutcomeRules.GhnCause(code));

    [Theory]
    [InlineData("COD","GHN-DCD0A8",true)]
    [InlineData("MOMO","GHN-DFC1A2",true)]
    [InlineData("COD","GHN-DCD0A5",false)]
    public async Task VerifiedFailureReasonAndActualReturnFeesAllocateAutomaticallyWithoutDuplicateCost(string method,string code,bool platform)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var data=await f.Add("AUTO-GHN-FAILURE",0,method,paid:method!="COD",earnings:false);
            var order=await db.Orders.SingleAsync();order.Status="SHIPPING";order.DeliveredAt=null;order.ProtectionExpiresAt=null;order.ShippingFee=32000;order.TotalAmount=132000;
            (await db.Payments.SingleAsync()).Amount=132000;
            var shipment=await db.Shipments.SingleAsync();shipment.Status="delivering";shipment.DeliveredAt=null;shipment.CollectedCodAmount=0;
            db.Add(new ShippingCharge{ShipmentId=shipment.Id,StoreId=f.Shop.Id,Reference="estimate:"+shipment.Id,EstimatedAmount=32000});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var at=DateTimeOffset.UtcNow.AddHours(-2);at=at.AddTicks(-(at.Ticks%10));var status="delivery_fail";var returned=0;
            using var http=new HttpClient(new Handler(r=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(
                r.RequestUri!.AbsolutePath.EndsWith("/soc")
                    ?JsonSerializer.Serialize(new{code=200,data=new{order_code="AUTO-GHN-FAILURE",detail=new{main_service=32000,@return=returned,total=32000+returned}}})
                    :JsonSerializer.Serialize(new{code=200,data=new{order_code="AUTO-GHN-FAILURE",shop_id=123,status,cod_amount=method=="COD"?132000:0,updated_date=at}}))})));
            var service=new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);
            await service.CallbackAsync(new(123,"AUTO-GHN-FAILURE","AUTO-GHN-FAILURE","switch_status",status,at,code),default);db.ChangeTracker.Clear();
            Assert.Empty(await db.Set<ShippingChargeEvent>().Where(e=>e.Kind=="INVOICE").ToArrayAsync());
            status="returned";at=at.AddHours(1);
            var final=new GhnCallback(123,"AUTO-GHN-FAILURE","AUTO-GHN-FAILURE","switch_status",status,at);
            await service.CallbackAsync(final,default);db.ChangeTracker.Clear();await DrainShippingAutomation(f,db);
            Assert.Single(await db.Set<ShippingCharge>().ToArrayAsync());
            returned=15000;at=at.AddMinutes(1);
            await service.CallbackAsync(final with{Type="update_fee",Time=at},default);db.ChangeTracker.Clear();await DrainShippingAutomation(f,db);
            await service.CallbackAsync(final with{Type="update_fee",Time=at},default);db.ChangeTracker.Clear();await DrainShippingAutomation(f,db);
            var fees=await ShippingChargeRules.Fees(f.Repo).ToArrayAsync();Assert.Equal(2,fees.Length);Assert.Equal(47000,fees.Sum(x=>x.Amount));
            Assert.Equal(platform?47000:0,fees.Sum(x=>x.PlatformCost));Assert.Equal(platform?0:47000,fees.Sum(x=>x.UnassignedCost));
            Assert.Equal(15000,fees.Single(x=>x.Charge.Kind=="RETURN_TO_SENDER").Amount);
            returned=10000;at=at.AddMinutes(1);
            await service.CallbackAsync(final with{Type="update_fee",Time=at},default);db.ChangeTracker.Clear();await DrainShippingAutomation(f,db);
            Assert.Equal(42000,await ShippingChargeRules.Fees(f.Repo).SumAsync(x=>x.Amount));
            Assert.Equal(2,await db.Set<ShippingCharge>().CountAsync());
            Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());Assert.Empty(await db.Set<MarketplaceTransfer>().ToArrayAsync());
            Assert.All(await db.Refunds.ToArrayAsync(),r=>Assert.NotEqual("COMPLETED",r.Status));
        });
    }

    private static async Task DrainShippingAutomation(Fixture f,ApplicationDbContext db)
    {
        for(var batch=0;batch<4;batch++)
        {
            var work=await f.Ledger.PendingAutomaticShippingAsync(default);if(work.Length==0)return;
            foreach(var item in work){await f.Ledger.ProcessAutomaticShippingAsync(item,default);db.ChangeTracker.Clear();}
        }
        Assert.Empty(await f.Ledger.PendingAutomaticShippingAsync(default));
    }

    [Theory]
    [InlineData("MOMO",true)]
    [InlineData("COD",true)]
    [InlineData("COD",false)]
    public async Task ConfirmedShopFaultAutomaticallyRecoversActualFeesAndPreparesOriginalShippingRefundOnce(string method,bool initiallyPaid)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var data=await f.Add("AUTO-FAULT-"+method+initiallyPaid,1,method,paid:initiallyPaid,earnings:false);
            var order=await db.Orders.SingleAsync();order.ShippingFee=32000;order.TotalAmount=132000;(await db.Payments.SingleAsync()).Amount=132000;
            if(initiallyPaid&&method=="COD")(await db.Shipments.SingleAsync()).CollectedCodAmount=132000;
            var charge=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Reference="ACTUAL-FAULT-INVOICE",ActualAmount=20000,ActualConfirmedAt=DateTimeOffset.UtcNow,Payer="UNASSIGNED"};
            var complaint=new OrderComplaint{OrderId=order.Id,UserId=f.Buyer.Id,Subject="Confirmed shop fault",Status="RESOLVED",Resolution="Wrong goods verified by administrator",ResolvedAt=DateTimeOffset.UtcNow};
            db.AddRange(charge,complaint);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var conclusion=new ShippingConclusionInput("SHOP_FAULT","SHOP-FAULT-PROOF");
            await f.Ledger.RecordShippingConclusionAsync(f.Admin.Id,"COMPLAINT",complaint.Id,conclusion,default);db.ChangeTracker.Clear();
            await f.Ledger.RecordShippingConclusionAsync(f.Admin.Id,"COMPLAINT",complaint.Id,conclusion,default);db.ChangeTracker.Clear();
            await DrainShippingAutomation(f,db);
            Assert.Equal(20000,(await f.Ledger.ShippingDetailAsync(f.Admin.Id,charge.Id,default)).ShopLiability);
            Assert.Equal(20000,(await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default)).Summary.DebtBalance);
            if(!initiallyPaid)
            {
                Assert.Empty(await db.Refunds.ToArrayAsync());
                var payment=await db.Payments.SingleAsync();payment.Status="PAID";payment.PaidAt=DateTimeOffset.UtcNow;
                (await db.Orders.SingleAsync()).PaymentStatus="PAID";
                db.Add(new CarrierCodCollection{ShipmentId=data.Shipment.Id,Amount=132000,CollectedAt=DateTimeOffset.UtcNow});
                await db.SaveChangesAsync();db.ChangeTracker.Clear();await DrainShippingAutomation(f,db);
            }
            var refund=Assert.Single(await db.Refunds.AsNoTracking().ToArrayAsync());Assert.Equal("APPROVED",refund.Status);Assert.Equal(32000,refund.ShippingRefundAmount);
            await DrainShippingAutomation(f,db);
            Assert.Single(await db.Set<ShopLedgerEntry>().Where(e=>e.Type=="SHIPPING_DEBIT").ToArrayAsync());
            Assert.Single(await db.Set<AuditLog>().Where(a=>a.Action=="SHIPPING_CASE_CONCLUDED").ToArrayAsync());
            Assert.Empty(await db.Set<MarketplaceTransfer>().ToArrayAsync());Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
        });
    }

    [Fact]
    public async Task FaultRefundEntitlementDoesNotWaitForAnInvoiceAndFreeTextNeverDeterminesLiability()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("NO-AUTO-TEXT",1,"MOMO",earnings:false);
            var order=await db.Orders.SingleAsync();order.ShippingFee=32000;order.TotalAmount=132000;(await db.Payments.SingleAsync()).Amount=132000;
            var complaint=new OrderComplaint{OrderId=order.Id,UserId=f.Buyer.Id,Status="RESOLVED",Subject="Shop fault in free text",Resolution="Shop at fault text without structured conclusion"};
            db.Add(complaint);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.Empty(await f.Ledger.PendingAutomaticShippingAsync(default));
            await f.Ledger.RecordShippingConclusionAsync(f.Admin.Id,"COMPLAINT",complaint.Id,new("PLATFORM_FAULT","SYSTEM-INCIDENT-PROOF"),default);db.ChangeTracker.Clear();
            await DrainShippingAutomation(f,db);Assert.Equal(32000,(await db.Refunds.SingleAsync()).ShippingRefundAmount);
            Assert.Empty(await db.Set<ShippingChargeEvent>().ToArrayAsync());Assert.Empty(await db.Set<MarketplaceTransfer>().ToArrayAsync());
        });
    }

    [Fact]
    public async Task AutomaticAllocationPreservesManualOverrideAndConflictingFaultSourcesStayUnassigned()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("AUTO-CONFLICT",1,"MOMO",earnings:false);
            var charge=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Reference="CONFLICT-ACTUAL",ActualAmount=20000,ActualConfirmedAt=DateTimeOffset.UtcNow,Payer="UNASSIGNED"};
            var manual=new ShippingCharge{ShipmentId=data.Shipment.Id,StoreId=f.Shop.Id,Reference="MANUAL-ACTUAL",ActualAmount=10000,ActualConfirmedAt=DateTimeOffset.UtcNow,Payer="UNASSIGNED"};
            var a=new OrderComplaint{OrderId=data.Order.Id,UserId=f.Buyer.Id,Status="RESOLVED",Subject="First concluded case",Resolution="Shop fault verified"};
            var b=new OrderComplaint{OrderId=data.Order.Id,UserId=f.Buyer.Id,Status="RESOLVED",Subject="Second concluded case",Resolution="Platform fault verified"};
            db.AddRange(charge,manual,a,b);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await f.Ledger.DecideShippingLiabilityAsync(f.Admin.Id,manual.Id,new(Guid.NewGuid(),"UNDETERMINED","MANUAL-OVERRIDE","Admin preserved explicit manual liability"),default);db.ChangeTracker.Clear();
            await f.Ledger.RecordShippingConclusionAsync(f.Admin.Id,"COMPLAINT",a.Id,new("SHOP_FAULT","CASE-A"),default);db.ChangeTracker.Clear();
            await f.Ledger.RecordShippingConclusionAsync(f.Admin.Id,"COMPLAINT",b.Id,new("PLATFORM_FAULT","CASE-B"),default);db.ChangeTracker.Clear();
            await DrainShippingAutomation(f,db);
            Assert.Equal(20000,(await f.Ledger.ShippingDetailAsync(f.Admin.Id,charge.Id,default)).UnassignedLiability);
            Assert.Equal(10000,(await f.Ledger.ShippingDetailAsync(f.Admin.Id,manual.Id,default)).UnassignedLiability);
            Assert.Empty(await db.Set<ShopLedgerEntry>().Where(e=>e.Type=="SHIPPING_DEBIT").ToArrayAsync());
        });
    }

    [Fact]
    public async Task AdminConclusionCapturesStructuredShippingCauseWithoutInferringFreeTextOrPayingRefund()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var data=await f.Add("AUTOMATIC-SHIPPING-CAUSE",1,"MOMO",earnings:false);
            var complaint=new OrderComplaint{OrderId=data.Order.Id,UserId=f.Buyer.Id,Subject="Wrong item",Status="OPEN"};db.Add(complaint);
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var input=JsonSerializer.Deserialize<ComplaintDecision>("""
                {"status":"RESOLVED","reason":"Confirmed wrong item in the complaint evidence","outcome":"NO_REFUND",
                 "shippingConclusion":{"cause":"SHOP_FAULT","evidenceReference":"CASE-PROOF-1"}}
                """,new JsonSerializerOptions{PropertyNameCaseInsensitive=true})!;
            await f.Cases.ResolveComplaintAsync(f.Admin.Id,complaint.Id,input,default);db.ChangeTracker.Clear();
            var source=await db.Set<AuditLog>().SingleOrDefaultAsync(a=>a.Action=="SHIPPING_CASE_CONCLUDED"&&a.EntityId==complaint.Id);
            Assert.NotNull(source);Assert.Contains("SHOP_FAULT",source.Details!);
            Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());Assert.Empty(await db.Set<MarketplaceTransfer>().ToArrayAsync());
        });
    }
}
