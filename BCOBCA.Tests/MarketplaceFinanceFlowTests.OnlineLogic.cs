using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Theory]
    [InlineData("PAYOS")]
    [InlineData("MOMO")]
    public async Task OnlinePaymentLogicVerifiesBeforePostingAndNeverInventsBankReceipts(string provider)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("ONLINE-LOGIC",0,provider,paid:false,earnings:false);
            var order=await db.Orders.SingleAsync();order.Status="PENDING";order.DeliveredAt=null;order.ProtectionExpiresAt=null;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var gateway=new LogicGateway(provider);var service=new OnlinePaymentService(f.Repo,f.Finance,[gateway],f.Refunds);
            var checkout=await service.BeginAsync(f.Buyer.Id,data.Payment.Id,provider,default);Assert.Equal("intent-reference",checkout.ProviderReference);db.ChangeTracker.Clear();
            gateway.Event=new(data.Payment.Id,"intent-reference","event-one","provider-capture",100000,"VND","CAPTURED",DateTimeOffset.UtcNow);
            await Assert.ThrowsAsync<BusinessException>(()=>service.NotifyAsync(provider,"unsigned",new Dictionary<string,string>(),default));db.ChangeTracker.Clear();Assert.Equal("PENDING",(await db.Payments.SingleAsync()).Status);Assert.Empty(await db.PaymentTransactions.ToArrayAsync());
            await service.NotifyAsync(provider,"verified",new Dictionary<string,string>(),default);db.ChangeTracker.Clear();
            await service.NotifyAsync(provider,"verified",new Dictionary<string,string>(),default);db.ChangeTracker.Clear();
            Assert.Equal("PAID",(await db.Payments.SingleAsync()).Status);Assert.Equal("PAID",(await db.Orders.SingleAsync()).PaymentStatus);Assert.Single(await db.PaymentTransactions.ToArrayAsync());Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());Assert.Empty(await db.Set<ShopLedgerEntry>().ToArrayAsync());
            gateway.Event=gateway.Event with{EventId="event-two"};await service.NotifyAsync(provider,"verified",new Dictionary<string,string>(),default);Assert.Single(await db.PaymentTransactions.ToArrayAsync());
        });
    }

    [Fact]
    public async Task DisabledOnlineProvidersAreFailClosedAndBadAmountsNeverChangePayment()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("ONLINE-CLOSED",0,"PAYOS",paid:false,earnings:false);
            (await db.Orders.SingleAsync()).Status="PENDING";await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var closed=new OnlinePaymentService(f.Repo,f.Finance,[new UnavailableOnlineGateway("PAYOS"),new UnavailableOnlineGateway("MOMO")],f.Refunds);Assert.All(closed.Capabilities(),c=>Assert.False(c.Available));
            await Assert.ThrowsAsync<BusinessException>(()=>closed.BeginAsync(f.Buyer.Id,data.Payment.Id,"PAYOS",default));await Assert.ThrowsAsync<BusinessException>(()=>closed.NotifyAsync("MOMO","verified",new Dictionary<string,string>(),default));
            var gateway=new LogicGateway("PAYOS");var service=new OnlinePaymentService(f.Repo,f.Finance,[gateway],f.Refunds);await service.BeginAsync(f.Buyer.Id,data.Payment.Id,"PAYOS",default);db.ChangeTracker.Clear();
            gateway.Event=new(data.Payment.Id,"intent-reference","event-bad","provider-capture",99999,"VND","CAPTURED",DateTimeOffset.UtcNow);
            await Assert.ThrowsAsync<BusinessException>(()=>service.NotifyAsync("PAYOS","verified",new Dictionary<string,string>(),default));db.ChangeTracker.Clear();Assert.Equal("PENDING",(await db.Payments.SingleAsync()).Status);Assert.Empty(await db.PaymentTransactions.ToArrayAsync());
        });
    }

    [Fact]
    public async Task OnlineRefundUnknownOrFailedKeepsObligationUntilVerifiedProviderSuccess()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("ONLINE-REFUND",2,"MOMO");
            (await db.Payments.SingleAsync()).ProviderReference="intent-reference";await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var id=await f.Cases.RequestAsync(f.Buyer.Id,data.Order.Id,"online-refund",new("Hàng không đúng mô tả","REFUND_ONLY",[],[f.ReturnProof()]),default);
            await f.Cases.DecideAsync(f.Owner.Id,f.Shop.Id,id,new("ACCEPT","Đồng ý hoàn tiền theo kết quả kiểm tra",[]),default);db.ChangeTracker.Clear();
            (await db.Refunds.SingleAsync(r=>r.Id==id)).Destination="ORIGINAL";await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var gateway=new LogicGateway("MOMO");var service=new OnlinePaymentService(f.Repo,f.Finance,[gateway],f.Refunds);
            await Assert.ThrowsAsync<BusinessException>(()=>service.RefundAsync(f.Owner.Id,id,false,default));
            var outcome=await service.RefundAsync(f.Admin.Id,id,false,default);Assert.Equal("UNKNOWN",outcome.Status);db.ChangeTracker.Clear();Assert.Equal("APPROVED",(await db.Refunds.SingleAsync()).Status);Assert.Empty(await db.PaymentTransactions.ToArrayAsync());
            var banking=new MarketplaceBankingService(f.Repo,f.Config);var bankId=await banking.CreateAsync(f.BuyerAccount.Id,new(Guid.NewGuid(),"CUSTOMER_REFUND",null,new("Test Bank","111111111111","CUSTOMER"),"Tài khoản nhận hoàn tiền"),default);db.ChangeTracker.Clear();
            var bank=Assert.Single(await banking.AccountsAsync(f.BuyerAccount.Id,null,default));bank=await banking.ReviewAsync(f.Admin.Id,bankId,new("VERIFIED","Đã kiểm tra đúng tài khoản khách",true,new("bank.png","image/png",Proof),bank.Revision),default);db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>new MarketplaceTransferService(f.Repo,f.Config,f.Ledger,f.Refunds).StartAsync(f.Admin.Id,new(Guid.NewGuid(),"REFUND",id,bankId,100000,bank.Revision,"Không được hoàn ngân hàng khi cổng chưa rõ kết quả"),default));
            gateway.RefundResult=new("FAILED","",DateTimeOffset.UtcNow);outcome=await service.RefundAsync(f.Admin.Id,id,false,default);Assert.Equal("FAILED",outcome.Status);db.ChangeTracker.Clear();Assert.Equal("APPROVED",(await db.Refunds.SingleAsync()).Status);
            gateway.NetworkFailure=true;outcome=await service.RefundAsync(f.Admin.Id,id,false,default);Assert.Equal("UNKNOWN",outcome.Status);db.ChangeTracker.Clear();Assert.Equal("APPROVED",(await db.Refunds.SingleAsync()).Status);Assert.Empty(await db.PaymentTransactions.ToArrayAsync());
            gateway.NetworkFailure=false;
            gateway.RefundResult=new("SUCCEEDED","gateway-refund-reference",DateTimeOffset.UtcNow,100000);await service.RefundAsync(f.Admin.Id,id,false,default);db.ChangeTracker.Clear();
            Assert.Equal("COMPLETED",(await db.Refunds.SingleAsync()).Status);Assert.Equal("REFUNDED",(await db.Payments.SingleAsync()).Status);Assert.Single(await db.PaymentTransactions.ToArrayAsync());Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
            await service.RefundAsync(f.Admin.Id,id,false,default);Assert.Single(await db.PaymentTransactions.ToArrayAsync());
        });
    }

    private sealed class LogicGateway(string provider):IOnlinePaymentGateway
    {
        public string Provider=>provider;public bool Available=>true;
        public VerifiedOnlinePayment Event=null!;
        public OnlineRefundResult RefundResult=new("UNKNOWN","",DateTimeOffset.UtcNow);
        public bool NetworkFailure;
        public Task<OnlineCheckoutResult> CreateOrGetAsync(OnlinePaymentIntent intent,CancellationToken ct)=>Task.FromResult(new OnlineCheckoutResult(intent.PaymentId,provider,"intent-reference","https://gateway.example.test/checkout"));
        public Task<VerifiedOnlinePayment?> VerifyAsync(string body,IReadOnlyDictionary<string,string> headers,CancellationToken ct)=>Task.FromResult(body=="verified"?Event:null);
        public Task<OnlineRefundResult> RefundAsync(OnlineRefundIntent intent,CancellationToken ct)=>NetworkFailure?throw new HttpRequestException("Provider outcome is unknown"):Task.FromResult(RefundResult);
        public Task<OnlineRefundResult> QueryRefundAsync(OnlineRefundIntent intent,CancellationToken ct)=>NetworkFailure?throw new HttpRequestException("Provider outcome is unknown"):Task.FromResult(RefundResult);
    }
}
