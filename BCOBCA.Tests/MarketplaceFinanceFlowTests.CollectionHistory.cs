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
    public async Task LaterVerifiedCodCollectionUsesItsActualDateInsteadOfEarlierDeliveryOrWebhookProcessingDate()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("COD-LATE-ACTUAL-COLLECTION",0,paid:false,earnings:false);
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var first=new DateOnly(today.Year,today.Month,1);
            var boundary=new DateTimeOffset(first.ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(7)).ToUniversalTime();var delivered=boundary.AddSeconds(-1);var collected=boundary.AddHours(1);
            var order=await db.Orders.SingleAsync();order.CreatedAt=delivered.AddDays(-1);order.Status="SHIPPING";order.DeliveredAt=null;order.ProtectionExpiresAt=null;
            (await db.Payments.SingleAsync()).CreatedAt=order.CreatedAt;var shipment=await db.Shipments.SingleAsync();shipment.Status="delivering";shipment.DeliveredAt=null;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();var amount=0;var sourceAt=delivered;
            using var http=new HttpClient(new Handler(_=>Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(System.Text.Json.JsonSerializer.Serialize(new{code=200,data=new{order_code=data.Shipment.TrackingCode,shop_id=123,status="delivered",cod_amount=amount,updated_date=sourceAt}}))})));
            var service=new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);
            await service.CallbackAsync(new(123,data.Shipment.TrackingCode,data.Order.OrderCode,"switch_status","delivered",delivered),default);db.ChangeTracker.Clear();Assert.Empty(await db.Set<CarrierCodCollection>().ToArrayAsync());
            amount=100000;sourceAt=collected;
            var callback=new GhnCallback(123,data.Shipment.TrackingCode,data.Order.OrderCode,"cod","delivered",collected);
            await service.CallbackAsync(callback,default);db.ChangeTracker.Clear();await service.CallbackAsync(callback,default);db.ChangeTracker.Clear();
            Assert.Equal(collected,(await db.Set<CarrierCodCollection>().SingleAsync()).CollectedAt);Assert.Equal(collected,(await db.Payments.SingleAsync()).PaidAt);
            Assert.Equal(collected,(await db.PaymentTransactions.SingleAsync()).CreatedAt);
            Assert.Equal(0,(await f.Reports.OverviewAsync(f.Admin.Id,new(first.AddMonths(-1),first.AddDays(-1)),default)).Period["customerPaid"]);
            var current=await f.Reports.OverviewAsync(f.Admin.Id,new(first,today),default);Assert.Equal(100000,current.Period["customerPaid"]);Assert.Equal(5000,current.Period["platformFee"]);Assert.Equal(0,current.Period["cashIncoming"]);
        });
    }

    [Fact]
    public async Task UnverifiedPaidCodCannotAccrueSettleShowPendingOrExecuteARefund()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("UNVERIFIED-COD-ENTITLEMENT");
            db.RemoveRange(await db.Set<ShipmentEvent>().ToArrayAsync());await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.False(await f.Ledger.SettleOneAsync(default));db.ChangeTracker.Clear();
            var day=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var overview=await f.Reports.OverviewAsync(f.Admin.Id,new(day,day),default);Assert.Equal(0,overview.Balances["shopPending"]);
            Assert.Equal(0,(await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default)).Summary.PendingBalance);
            var request=await Assert.ThrowsAsync<BusinessException>(()=>f.Cases.RequestAsync(f.Buyer.Id,data.Order.Id,"unverified-return",new("Không được hoàn tiền chưa thu","REFUND_ONLY",[],[f.ReturnProof()]),default));Assert.Contains("COD",request.Message);
            await using(var tx=await f.Repo.BeginTransactionAsync(default)){await f.Finance.AccrueOrderAsync(data.Order.Id,default);await tx.CommitAsync();}db.ChangeTracker.Clear();
            Assert.True((await db.Orders.SingleAsync()).FinanceReviewRequired);Assert.Empty(await db.PointTransactions.ToArrayAsync());Assert.Empty(await db.Set<ShopLedgerEntry>().ToArrayAsync());
            Assert.Equal("COD_COLLECTION",(await f.Ledger.FundingAsync(f.Admin.Id,data.Order.Id,default)).ReviewCode);
            var refund=new Refund{PaymentId=data.Payment.Id,Amount=100000,Status="APPROVED",Mode="REFUND_ONLY",Reason="Historical unverified obligation"};db.Add(refund);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.SetOriginalRefundStatusAsync(f.Admin.Id,refund.Id,new("COMPLETED","UNVERIFIED-NO-PAYOUT",false,"Không được xác nhận tiền chưa thu"),default));
            Assert.Equal("APPROVED",(await db.Refunds.SingleAsync()).Status);Assert.Empty(await db.PaymentTransactions.ToArrayAsync());
        });
    }

    [Theory]
    [InlineData("delivered")]
    [InlineData("delivering")]
    public async Task LegacyEditedCollectedTotalWithoutAuthenticatedDeliveryIsNotEvidence(string status)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();await f.Add("LEGACY-UNAUTHENTICATED",0);
            db.RemoveRange(await db.Set<ShipmentEvent>().ToArrayAsync());var shipment=await db.Shipments.SingleAsync();shipment.Status=status;shipment.CollectedCodAmount=100000;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();var day=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            var overview=await f.Reports.OverviewAsync(f.Admin.Id,new(day,day),default);
            Assert.Equal(0,overview.Period["customerPaid"]);Assert.Equal(0,overview.Balances["codReceivable"]);Assert.Equal(0,overview.Period["platformFee"]);
        });
    }

    [Fact]
    public async Task InternalDeliveryCannotCreateCustomerPaymentAndRecordedPartialCollectionSurvivesReturn()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("COLLECTION-HISTORY",0,paid:false,earnings:false);
            var day=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var q=new FinancePeriod(day,day);
            Assert.Equal(0,(await f.Reports.OverviewAsync(f.Admin.Id,q,default)).Period["customerPaid"]);
            var collection=new CarrierCodCollection{ShipmentId=data.Shipment.Id,Amount=30000,CollectedAt=data.Shipment.DeliveredAt!.Value};db.Add(collection);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.Equal(30000,(await f.Reports.OverviewAsync(f.Admin.Id,q,default)).Period["customerPaid"]);
            var shipment=await db.Shipments.SingleAsync();shipment.Status="returned";shipment.DeliveredAt=null;
            db.Add(new Shipment{OrderId=data.Order.Id,Carrier="GHN",TrackingCode="REPLACEMENT-HISTORY",Status="delivering"});await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var overview=await f.Reports.OverviewAsync(f.Admin.Id,q,default);Assert.Equal(30000,overview.Period["customerPaid"]);Assert.Equal(30000,overview.Balances["codReceivable"]);
            var row=Assert.Single((await f.Reports.RecordsAsync(f.Admin.Id,"COD_PAYMENTS",q,default)).Items);Assert.Equal(collection.Id,row.Id);Assert.Equal(collection.CollectedAt.Ticks/10,row.CreatedAt.Ticks/10);
            Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
        });
    }

    [Fact]
    public async Task ProviderHeldRefundPreservesGrossAndSuccessfulRefundWithoutInventingBankCash()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("PROVIDER-HELD-REFUND",0,"MOMO",earnings:false);
            var now=DateTimeOffset.UtcNow;db.Add(new Refund{PaymentId=data.Payment.Id,Amount=100000,ActualCashAmount=100000,RoundingDifference=0,Status="COMPLETED",Mode="CANCELLATION",CompletedAt=now,ClosedAt=now,CreatedAt=now,ProviderRefundCode="PROVIDER-REFUND"});await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var day=CommerceRules.VietnamDate(now);var q=new FinancePeriod(day,day);var overview=await f.Reports.OverviewAsync(f.Admin.Id,q,default);
            Assert.Equal(100000,overview.Period["customerPaid"]);Assert.Equal(100000,overview.Period["refundPaid"]);Assert.Equal(0,overview.Period["cashOutgoing"]);
            Assert.Equal(100000,overview.Period["onlineRefundPaid"]);Assert.Equal(0,overview.Period["codRefundPaid"]);Assert.Equal(0,overview.Period["customerPaidNet"]);
            Assert.Empty((await f.Reports.RecordsAsync(f.Admin.Id,"CASH",q,default)).Items);
            Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
        });
    }
}
