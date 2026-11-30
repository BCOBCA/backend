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
    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public async Task BankReceiptReplayUsesStoredMicrosecondPrecisionWithoutAcceptingDifferentMoneyOrTime(int offsetHours)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var data = await f.Add("RECEIPT-TIME-PRECISION", 0, "MOMO", paid: false, earnings: false);
            var now = DateTimeOffset.UtcNow.AddMinutes(-1);
            var received = now.AddTicks(-(now.Ticks % 10) + 7).ToOffset(TimeSpan.FromHours(offsetHours));
            var input = new ReceiptInput(data.Payment.Id, 100000, "BANK-MICROSECOND", received,
                "Đã đối chiếu tiền vào tài khoản sàn", new("bank.png", "image/png", Proof), true);
            var id = await f.Ledger.RecordReceiptAsync(f.Admin.Id, input, default); db.ChangeTracker.Clear();
            var retry = input with { ReceivedAt = received.ToUniversalTime() };
            Assert.Equal(id, await f.Ledger.RecordReceiptAsync(f.Admin.Id, retry, default)); db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(() => f.Ledger.RecordReceiptAsync(f.Admin.Id, retry with { Amount = 99999 }, default));
            await Assert.ThrowsAsync<BusinessException>(() => f.Ledger.RecordReceiptAsync(f.Admin.Id, retry with { ReceivedAt = received.AddTicks(10) }, default));
            Assert.Single(await db.Set<PlatformReceipt>().ToArrayAsync());
            Assert.Single(await db.PaymentTransactions.ToArrayAsync());
            Assert.Single(await db.Set<MarketplaceFinancialProof>().ToArrayAsync());
        });
    }

    [Fact]
    public async Task LateVerifiedBankReceiptCreatesCancellationRefundOnceWithoutRevivingTheOrder()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("LATE-BANK-RECEIPT",0,"MOMO",paid:false,earnings:false);
            (await db.Orders.SingleAsync()).Status="CANCELLED";await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var input=new ReceiptInput(data.Payment.Id,100000,"REAL-BANK-CREDIT",DateTimeOffset.UtcNow,"Ngân hàng xác nhận tiền khách sau khi hủy",new("bank.png","image/png",Proof),true);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.RecordReceiptAsync(f.Admin.Id,input with{Evidence=null},default));db.ChangeTracker.Clear();
            var id=await f.Ledger.RecordReceiptAsync(f.Admin.Id,input,default);db.ChangeTracker.Clear();Assert.Equal(id,await f.Ledger.RecordReceiptAsync(f.Admin.Id,input,default));db.ChangeTracker.Clear();
            Assert.Equal("CANCELLED",(await db.Orders.SingleAsync()).Status);Assert.Equal("PAID",(await db.Payments.SingleAsync()).Status);Assert.Single(await db.Set<PlatformReceipt>().ToArrayAsync());Assert.Single(await db.PaymentTransactions.ToArrayAsync());
            var refund=Assert.Single(await db.Refunds.ToArrayAsync());Assert.Equal("CANCELLATION",refund.Mode);Assert.Equal("APPROVED",refund.Status);Assert.Empty(await db.SellerSettlements.ToArrayAsync());
            var banking=new MarketplaceBankingService(f.Repo,f.Config);var proof=Assert.Single(await banking.EvidenceAsync(f.Admin.Id,"RECEIPT",id,default));
            await Assert.ThrowsAsync<BusinessException>(()=>banking.ProofAsync(f.Owner.Id,proof,default));Assert.NotEmpty((await banking.ProofAsync(f.Admin.Id,proof,default)).Content);
        });
    }
}
