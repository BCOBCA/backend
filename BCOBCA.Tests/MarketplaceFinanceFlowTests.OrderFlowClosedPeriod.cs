using BCOBCA.BLL.Common;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task OrderFlowLateBankFactsKeepOriginalDateButPostCashAndRefundInOpenPeriod()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var id=await OrderFlowQrAsync(db,f,true);
            var bankAt=DateTimeOffset.UtcNow.AddMonths(-1);
            (await db.Orders.SingleAsync()).CreatedAt=bankAt.AddMinutes(-5);
            db.Add(new ClosedFinancePeriod { Month=CarrierMonthlyRules.CurrentMonth(bankAt),ClosedByAccountId=f.Admin.Id,Reference="ORDERFLOW-CLOSED-BANK",Reason="Test late verified bank facts" });
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            using var http=new HttpClient(new OrderFlowMoneyHandler(_=>OrderFlowPayOsResponse(100000,"PAID",bankAt)));
            var service=OrderFlowPayOs(f,http);
            await service.RefreshAsync(f.Buyer.Id,id,default);db.ChangeTracker.Clear();
            var source=await db.Set<OnlineBankReceipt>().SingleAsync();
            Assert.Equal(bankAt,source.BankOccurredAt,TimeSpan.FromMilliseconds(1));
            Assert.Equal(CarrierMonthlyRules.CurrentMonth(DateTimeOffset.UtcNow),CarrierMonthlyRules.CurrentMonth(source.PostedAt));
            Assert.Equal(source.PostedAt,await db.Payments.Select(p=>p.PaidAt).SingleAsync());
            Assert.Equal(source.PostedAt,await db.Set<PlatformReceipt>().Select(r=>r.ReceivedAt).SingleAsync());
            Assert.Equal("CANCELLED",await db.Orders.Select(o=>o.Status).SingleAsync());
            Assert.Equal("REFUNDED",await db.Payments.Select(p=>p.Status).SingleAsync());
            Assert.Equal(100000m,await db.Set<UserWallet>().Select(w=>w.AvailableBalance).SingleAsync());
            await service.RefreshAsync(f.Buyer.Id,id,default);db.ChangeTracker.Clear();
            Assert.Equal(1,await db.Set<OnlineBankReceipt>().CountAsync());
            Assert.Equal(1,await db.Set<UserWalletTransaction>().CountAsync(t=>t.Type=="REFUND_CREDIT"));
        });
    }
}
