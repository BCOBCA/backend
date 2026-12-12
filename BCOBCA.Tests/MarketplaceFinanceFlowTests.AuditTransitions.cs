using BCOBCA.BLL.Common;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Theory]
    [InlineData("FAILED")]
    [InlineData("PENDING")]
    public async Task OnlineNonSuccessCannotCreateMoneyAndLateNonSuccessCannotDowngradeCapture(string status)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("ONLINE-STATE-AUDIT",0,"MOMO",paid:false,earnings:false);
            var order=await db.Orders.SingleAsync();order.Status="PENDING";order.DeliveredAt=null;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var gateway=new LogicGateway("MOMO");var service=new OnlinePaymentService(f.Repo,f.Finance,[gateway],f.Refunds);
            await service.BeginAsync(f.Buyer.Id,data.Payment.Id,"MOMO",default);db.ChangeTracker.Clear();
            gateway.Event=new(data.Payment.Id,"intent-reference","initial-event","initial-transaction",100000,"VND",status,DateTimeOffset.UtcNow);
            await service.NotifyAsync("MOMO","verified",new Dictionary<string,string>(),default);await service.NotifyAsync("MOMO","verified",new Dictionary<string,string>(),default);db.ChangeTracker.Clear();
            Assert.Empty(await db.PaymentTransactions.ToArrayAsync());Assert.Null((await db.Payments.SingleAsync()).PaidAt);
            gateway.Event=gateway.Event with{EventId="capture-after-retry",TransactionCode="captured-once",Status="CAPTURED"};
            await service.NotifyAsync("MOMO","verified",new Dictionary<string,string>(),default);db.ChangeTracker.Clear();
            gateway.Event=gateway.Event with{EventId="delayed-non-success",TransactionCode="initial-transaction",Status=status};
            await service.NotifyAsync("MOMO","verified",new Dictionary<string,string>(),default);db.ChangeTracker.Clear();
            Assert.Equal("PAID",(await db.Payments.SingleAsync()).Status);Assert.Single(await db.PaymentTransactions.ToArrayAsync());Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());Assert.Empty(await db.SellerSettlements.ToArrayAsync());
        });
    }

    [Fact]
    public async Task SecondVerifiedChargeRequiresReviewAndNeverCreditsTheShopTwice()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("ONLINE-DUPLICATE-CHARGE",0,"MOMO",paid:false,earnings:false);
            (await db.Orders.SingleAsync()).Status="PENDING";await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var gateway=new LogicGateway("MOMO");var service=new OnlinePaymentService(f.Repo,f.Finance,[gateway],f.Refunds);
            await service.BeginAsync(f.Buyer.Id,data.Payment.Id,"MOMO",default);db.ChangeTracker.Clear();
            gateway.Event=new(data.Payment.Id,"intent-reference","first-charge","first-transaction",100000,"VND","CAPTURED",DateTimeOffset.UtcNow);
            await service.NotifyAsync("MOMO","verified",new Dictionary<string,string>(),default);db.ChangeTracker.Clear();
            gateway.Event=gateway.Event with{EventId="second-charge",TransactionCode="second-transaction"};
            var result=await service.NotifyAsync("MOMO","verified",new Dictionary<string,string>(),default);db.ChangeTracker.Clear();
            Assert.True(result.RequiresReview);Assert.True((await db.Orders.SingleAsync()).FinanceReviewRequired);
            Assert.Single(await db.PaymentTransactions.ToArrayAsync());Assert.Empty(await db.SellerSettlements.ToArrayAsync());Assert.Empty(await db.Set<ShopLedgerEntry>().ToArrayAsync());Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
            // This proves a safe review hold, not a complete excess-payment refund workflow.
        });
    }

    [Theory]
    [InlineData("EXCHANGE")]
    [InlineData("EXCHANGE_WITH_DIFFERENCE")]
    public async Task UnsupportedExchangeCannotSilentlyBecomeARefundOrWalletDebit(string mode)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("EXCHANGE-FAIL-CLOSED",0);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Cases.RequestAsync(f.Buyer.Id,data.Order.Id,"unsupported-exchange",new("Yêu cầu đổi hàng cần chính sách riêng",mode,[],[f.ReturnProof()]),default));
            Assert.Empty(await db.Refunds.ToArrayAsync());Assert.Empty(await db.Set<ShopLedgerEntry>().ToArrayAsync());Assert.Empty(await db.PaymentTransactions.ToArrayAsync());
        });
    }
}
