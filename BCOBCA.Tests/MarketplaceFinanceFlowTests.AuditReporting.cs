using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Common;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Theory]
    [InlineData(0,false,"PROTECTION")]
    [InlineData(8,false,"WAITING_PAYMENT")]
    [InlineData(8,true,"READY_TO_SETTLE")]
    public async Task CompletedOrdersAppearBeforeAccrualWithoutPostingAnyFinancialEntry(int days,bool paid,string expected)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("AUDIT-VISIBLE",days,paid:paid,earnings:false);
            var order=await db.Orders.SingleAsync();order.Status="COMPLETED";order.CompletedAt=order.DeliveredAt;order.PlatformFeeRateSnapshot=.12m;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var period=new FinancePeriod(days==0?today:today.AddDays(-29),today);
            var result=await f.Reports.RecordsAsync(f.Admin.Id,"SETTLEMENTS",period,default);var row=Assert.Single(result.Items);
            Assert.Equal(data.Order.Id,row.OrderId);Assert.Equal(expected,row.Status);Assert.Equal("SETTLEMENT_PREVIEW",row.Type);Assert.Equal(88000,row.Amount);Assert.Equal(12000,row.FeeAmount);
            Assert.Single((await f.Reports.RecordsAsync(f.Admin.Id,"SETTLEMENTS",period with{Status=expected},default)).Items);
            var detail=await f.Reports.SettlementDetailAsync(f.Admin.Id,row.Id,default);Assert.Equal(data.Order.Id,detail.Record.OrderId);Assert.Equal(data.Order.ProtectionExpiresAt!.Value.ToUnixTimeSeconds(),detail.ProtectionExpiresAt!.Value.ToUnixTimeSeconds());Assert.Equal("COD",detail.PaymentMethod);Assert.Null(detail.SettledAt);Assert.Equal(row.Amount,detail.NetAfterCharges);
            Assert.Empty(await db.Set<SellerSettlement>().ToArrayAsync());Assert.Empty(await db.Set<ShopLedgerEntry>().ToArrayAsync());Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());Assert.Empty(await db.Set<PointTransaction>().ToArrayAsync());
            if(paid){Assert.True(await f.Ledger.SettleOneAsync(default));db.ChangeTracker.Clear();result=await f.Reports.RecordsAsync(f.Admin.Id,"SETTLEMENTS",period,default);row=Assert.Single(result.Items);Assert.Equal("SETTLED",row.Status);Assert.Equal("SETTLEMENT",row.Type);Assert.Equal(88000,row.Amount);}
        });
    }

    [Fact]
    public async Task SettlementPreviewsUseOriginalFeeRoundingAndNeverInventLegacyFees()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();await f.Add("ROUNDING-PREVIEW",0,earnings:false);
            var order=await db.Orders.SingleAsync();order.Status="COMPLETED";order.PlatformFeeRateSnapshot=.025m;(await db.Set<SellerOrder>().SingleAsync()).TotalAmount=5;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var period=new FinancePeriod(today,today);
            var row=Assert.Single((await f.Reports.RecordsAsync(f.Admin.Id,"SETTLEMENTS",period,default)).Items);Assert.Equal(.13m,row.FeeAmount);Assert.Equal(4.87m,row.Amount);
            (await db.Orders.SingleAsync()).PlatformFeeRateSnapshot=null;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            row=Assert.Single((await f.Reports.RecordsAsync(f.Admin.Id,"SETTLEMENTS",period,default)).Items);Assert.Equal("FINANCE_REVIEW",row.Status);Assert.Contains("gốc",row.Reason);
            (await db.Set<SellerOrder>().SingleAsync()).TotalAmount=0;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            row=Assert.Single((await f.Reports.RecordsAsync(f.Admin.Id,"SETTLEMENTS",period,default)).Items);Assert.Equal("NO_SETTLEMENT",row.Status);Assert.Empty(await db.Set<ShopLedgerEntry>().ToArrayAsync());
        });
    }

    [Fact]
    public async Task ActualCashExcludesWalletHoldsAndIncludesEachPaidBankEventAndAffiliateNetOnce()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("AUDIT-CASH");
            Assert.True(await f.Ledger.SettleOneAsync(default));db.ChangeTracker.Clear();var settings=await f.Ledger.SettingsAsync(default);
            var withdrawal=await f.Ledger.WithdrawAsync(f.Owner.Id,f.Shop.Id,"cash-hold",new(50000,"Test Bank","123456789012","SHOP TEST",settings.Revision),default);db.ChangeTracker.Clear();
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var period=new FinancePeriod(today,today);
            Assert.Empty((await f.Reports.RecordsAsync(f.Admin.Id,"CASH",period,default)).Items);
            await f.Match(data.Shipment,100000,"CASH-IN-BANK",100000);db.ChangeTracker.Clear();
            var feeId=await f.Ledger.RecordChargeAsync(f.Admin.Id,new(data.Shipment.Id,"OUTBOUND","PLATFORM",30000,30000,"CASH-FEE","Phí sàn chịu theo chứng từ"),default);db.ChangeTracker.Clear();
            await f.Ledger.RecordFeePaymentAsync(f.Admin.Id,new(Guid.NewGuid(),today,today,20000,"CASH-FEE-BANK",DateTimeOffset.UtcNow,[new(feeId,20000)],new("paid.png","image/png",Proof),"Đã chuyển một phần phí",true),default);db.ChangeTracker.Clear();
            await f.Ledger.DecideWithdrawalAsync(f.Admin.Id,withdrawal,new("APPROVED","Kiểm tra tài khoản nhận tiền"),default);db.ChangeTracker.Clear();
            await f.Ledger.DecideWithdrawalAsync(f.Admin.Id,withdrawal,new("PAID","Chuyển khoản thành công","CASH-SHOP-BANK"),default);db.ChangeTracker.Clear();
            var affiliate=new AffiliateProfile{UserId=f.Buyer.Id,Status="ACTIVE"};var wallet=new AffiliateWallet{AffiliateProfileId=affiliate.Id,Currency="VND",UpdatedAt=DateTimeOffset.UtcNow};
            db.AddRange(affiliate,wallet,new AffiliateWithdrawal{WalletId=wallet.Id,Amount=10000,FeeAmount=1000,NetAmount=9000,Status="PAID",TransactionReference="CASH-AFFILIATE",RequestedAt=DateTimeOffset.UtcNow,ProcessedAt=DateTimeOffset.UtcNow,IdempotencyKey="cash-aff",RequestHash="cash-aff"},new Refund{PaymentId=data.Payment.Id,Amount=0,Status="COMPLETED",CompletedAt=DateTimeOffset.UtcNow,CreatedAt=DateTimeOffset.UtcNow,IdempotencyKey="cash-zero",RequestHash="cash-zero"});await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var cash=await f.Reports.RecordsAsync(f.Admin.Id,"CASH",period,default);Assert.Equal(4,cash.TotalItems);Assert.Equal(100000,cash.Items.Where(r=>r.Amount>0).Sum(r=>r.Amount));Assert.Equal(-79000,cash.Items.Where(r=>r.Amount<0).Sum(r=>r.Amount));
            Assert.Contains(cash.Items,r=>r.Type=="AFFILIATE_PAID"&&r.Amount==-9000);Assert.DoesNotContain(cash.Items,r=>r.Type is "SETTLEMENT_CREDIT" or "WITHDRAW_HOLD"||r.Amount==0);
            var summary=await f.Reports.CashSummaryAsync(f.Admin.Id,period,default);Assert.Equal(100000,summary.Incoming);Assert.Equal(79000,summary.Outgoing);Assert.Equal(21000,summary.Net);
            var overview=await f.Reports.OverviewAsync(f.Admin.Id,period,default);
            Assert.Equal(summary.Incoming,overview.Period["cashIncoming"]);Assert.Equal(summary.Outgoing,overview.Period["cashOutgoing"]);Assert.Equal(21000,overview.Period["cashNet"]);
            Assert.Equal(9000,overview.Period["affiliateCashPaid"]);Assert.Equal(4,overview.Recent.Length);
            Assert.DoesNotContain(overview.Recent,r=>r.Type is "SETTLEMENT_CREDIT" or "WITHDRAW_HOLD"||r.Amount==0);
            Assert.Single((await f.Reports.RecordsAsync(f.Admin.Id,"CASH",period with{Direction="IN"},default)).Items);
            var csv=await f.Reports.ExportAsync(f.Admin.Id,"CASH",period with{Direction="OUT",TransactionType="AFFILIATE_PAID"},default);Assert.Contains("CASH-AFFILIATE",csv);Assert.DoesNotContain("CASH-IN-BANK",csv);
            _=await f.Reports.RecordsAsync(f.Admin.Id,"CASH",new(new DateOnly(today.Year,1,1),today),default);
        });
    }
}
