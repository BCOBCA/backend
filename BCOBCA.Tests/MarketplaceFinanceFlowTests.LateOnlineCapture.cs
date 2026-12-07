using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Theory]
    [InlineData("MOMO")]
    [InlineData("PAYOS")]
    public async Task LateVerifiedWebhookCreatesCancellationRefundOnceWithoutManualReceipt(string provider)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var data = await f.Add("LATE-ONLINE-CAPTURE",0,provider,paid:false,earnings:false);
            (await db.Orders.SingleAsync()).Status="CANCELLED";await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await CaptureOnlineAsync(db,f,data.Payment.Id);
            await CaptureOnlineAsync(db,f,data.Payment.Id);
            Assert.Equal("CANCELLED",(await db.Orders.SingleAsync()).Status);
            Assert.Equal("PAID",(await db.Payments.SingleAsync()).Status);
            Assert.Equal("PAID",(await db.Orders.SingleAsync()).PaymentStatus);
            Assert.Single(await db.PaymentTransactions.ToArrayAsync());
            var refund=Assert.Single(await db.Refunds.ToArrayAsync());
            Assert.Equal("CANCELLATION",refund.Mode);Assert.Equal("APPROVED",refund.Status);
            Assert.Empty(await db.SellerSettlements.ToArrayAsync());
            Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
            Assert.Empty(await db.Set<MarketplaceFinancialProof>().ToArrayAsync());
            Assert.True((await db.Orders.SingleAsync()).FinanceReviewRequired); Assert.Empty(await db.Set<UserWalletTransaction>().ToArrayAsync());
        });
    }

    private static async Task CaptureOnlineAsync(ApplicationDbContext db,Fixture f,Guid paymentId)
    {
        var payment=await db.Payments.SingleAsync(p=>p.Id==paymentId);
        payment.ProviderReference="intent-reference";await db.SaveChangesAsync();db.ChangeTracker.Clear();
        var gateway=new LogicGateway(payment.PaymentMethod) {
            Event=new(payment.Id,"intent-reference","captured-"+payment.Id,"provider-"+payment.Id,payment.Amount,"VND","CAPTURED",DateTimeOffset.UtcNow)
        };
        var service=new OnlinePaymentService(f.Repo,f.Finance,[gateway],f.Refunds);
        await service.NotifyAsync(payment.PaymentMethod,"verified",new Dictionary<string,string>(),default);
        db.ChangeTracker.Clear();
    }
}
