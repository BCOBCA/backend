using BCOBCA.BLL.Common;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PreMarkerKnownCheckoutFundingRemainsRecognizedAndCannotBeRepriced(bool paidOut)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("PRE-MARKER-KNOWN-FUNDING",8);
            db.RemoveRange(await db.Set<AuditLog>().Where(a=>a.Action=="ORIGINAL_FUNDING_CAPTURED").ToArrayAsync());
            var order=await db.Orders.SingleAsync();order.DiscountAmount=20000;order.TotalAmount=80000;
            var item=await db.OrderItems.SingleAsync();item.DiscountAmount=20000;item.TotalPrice=80000;
            (await db.Payments.SingleAsync()).Amount=80000;(await db.Shipments.SingleAsync()).CollectedCodAmount=80000;
            if(paidOut){order.FinanceReviewRequired=true;order.SettledAt=DateTimeOffset.UtcNow;}
            await db.SaveChangesAsync();db.ChangeTracker.Clear();var day=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            var overview=await f.Reports.OverviewAsync(f.Admin.Id,new(day.AddDays(-9),day),default);Assert.Equal(5000,overview.Period["platformFee"]);
            Assert.False((await f.Ledger.FundingAsync(f.Admin.Id,data.Order.Id,default)).CanReviewFunding);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.ReviewFundingAsync(f.Admin.Id,data.Order.Id,new([new(data.Item.Id,20000)],"NO-HISTORY-REWRITE","Preserve original recorded funding"),default));
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task HistoricFundingReviewNeverInfersProvenanceFromOperationalAudit(int runtimeReview)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("LEGACY-FUNDING-OPERATIONAL-HOLD",8);
            db.RemoveRange(await db.Set<AuditLog>().Where(a=>a.Action=="ORIGINAL_FUNDING_CAPTURED").ToArrayAsync());
            var order=await db.Orders.SingleAsync();order.DiscountAmount=20000;order.TotalAmount=80000;order.FinanceReviewRequired=true;
            var item=await db.OrderItems.SingleAsync();item.DiscountAmount=20000;item.TotalPrice=80000;
            (await db.Payments.SingleAsync()).Amount=80000;(await db.Shipments.SingleAsync()).CollectedCodAmount=80000;
            var seller=await db.SellerOrders.SingleAsync();seller.DiscountAmount=20000;seller.TotalAmount=80000;
            var settlement=await db.SellerSettlements.SingleAsync();settlement.GrossAmount=80000;settlement.FeeAmount=4000;settlement.NetAmount=76000;
            if(runtimeReview==1)db.Add(new AuditLog{EntityType="Order",EntityId=order.Id,Action="FINANCE_REVIEW_INCOMPLETE_ACCRUAL",CreatedAt=DateTimeOffset.UtcNow});
            if(runtimeReview==2)db.Add(new AuditLog{EntityType="Payment",EntityId=data.Payment.Id,Action="ONLINE_DUPLICATE_CAPTURE_REVIEW",CreatedAt=DateTimeOffset.UtcNow});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();var day=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            var overview=await f.Reports.OverviewAsync(f.Admin.Id,new(day.AddDays(-9),day),default);
            Assert.Equal(0,overview.Period["platformFee"]);Assert.Equal(0,overview.Balances["shopPending"]);
            Assert.False(await f.Ledger.SettleOneAsync(default));
            var review=await f.Ledger.FundingAsync(f.Admin.Id,data.Order.Id,default);Assert.True(review.Required);
            if(runtimeReview!=0){
                Assert.False(review.CanReviewFunding);Assert.Equal("AMBIGUOUS_FUNDING_PROVENANCE",review.ReviewCode);
                await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.ReviewFundingAsync(f.Admin.Id,data.Order.Id,new([new(data.Item.Id,20000)],"UNPROVEN-FUNDING","Operational audit is not funding evidence"),default));
                db.ChangeTracker.Clear();Assert.True((await db.Orders.SingleAsync()).FinanceReviewRequired);Assert.Equal(4000,(await db.SellerSettlements.SingleAsync()).FeeAmount);return;
            }
            Assert.True(review.CanReviewFunding);
            await f.Ledger.ReviewFundingAsync(f.Admin.Id,data.Order.Id,new([new(data.Item.Id,20000)],"LEGACY-DOCUMENTED-ALLOCATION","Verified original voucher funding allocation"),default);db.ChangeTracker.Clear();
            Assert.Equal(runtimeReview!=0,(await db.Orders.SingleAsync()).FinanceReviewRequired);
            Assert.False((await f.Ledger.FundingAsync(f.Admin.Id,data.Order.Id,default)).CanReviewFunding);
            overview=await f.Reports.OverviewAsync(f.Admin.Id,new(day.AddDays(-9),day),default);Assert.Equal(5000,overview.Period["platformFee"]);
            Assert.Empty(await db.Set<ShopLedgerEntry>().ToArrayAsync());Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LegacyFundingAwaitingEvidenceIsNotFrozenAsEarnedButDuplicateCaptureCannotEraseOriginalFee(bool duplicateCaptureReview)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("PROVISIONAL-ORIGINAL-FUNDING",0);
            var order=await db.Orders.SingleAsync();order.DiscountAmount=20000;order.TotalAmount=80000;order.FinanceReviewRequired=true;
            var payment=await db.Payments.SingleAsync();payment.Amount=80000;(await db.Shipments.SingleAsync()).CollectedCodAmount=80000;
            var item=await db.OrderItems.SingleAsync();item.DiscountAmount=20000;item.TotalPrice=80000;
            var seller=await db.SellerOrders.SingleAsync();seller.TotalAmount=80000;seller.DiscountAmount=20000;
            var settlement=await db.SellerSettlements.SingleAsync();settlement.GrossAmount=80000;settlement.FeeAmount=4000;settlement.NetAmount=76000;
            if(!duplicateCaptureReview)db.RemoveRange(await db.Set<AuditLog>().Where(a=>a.Action=="ORIGINAL_FUNDING_CAPTURED").ToArrayAsync());
            if(duplicateCaptureReview){payment.PaymentMethod="MOMO";(await db.Shipments.SingleAsync()).CollectedCodAmount=0;db.Add(new AuditLog{EntityType="Payment",EntityId=payment.Id,Action="ONLINE_DUPLICATE_CAPTURE_REVIEW",CreatedAt=DateTimeOffset.UtcNow});}
            await db.SaveChangesAsync();db.ChangeTracker.Clear();var day=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            var overview=await f.Reports.OverviewAsync(f.Admin.Id,new(day,day),default);Assert.Equal(duplicateCaptureReview?4000:0,overview.Period["platformFee"]);
            Assert.Equal(duplicateCaptureReview?76000:0,overview.Balances["shopPending"]);Assert.Equal(duplicateCaptureReview?76000:0,(await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default)).Summary.PendingBalance);
            Assert.Equal(!duplicateCaptureReview,(await f.Ledger.FundingAsync(f.Admin.Id,data.Order.Id,default)).CanReviewFunding);
            if(duplicateCaptureReview){
                await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.ReviewFundingAsync(f.Admin.Id,data.Order.Id,new([new(data.Item.Id,20000)],"NOT-A-FUNDING-CORRECTION","Không được sửa phí gốc để xử lý thu tiền lặp"),default));return;
            }
            await f.Ledger.ReviewFundingAsync(f.Admin.Id,data.Order.Id,new([new(data.Item.Id,20000)],"VERIFIED-ORIGINAL-VOUCHER","Chứng từ gốc xác nhận sàn tài trợ 20000"),default);db.ChangeTracker.Clear();
            overview=await f.Reports.OverviewAsync(f.Admin.Id,new(day,day),default);Assert.Equal(5000,overview.Period["platformFee"]);Assert.Equal(20000,overview.Period["platformVoucherSubsidy"]);
            Assert.Equal(95000,overview.Balances["shopPending"]);
            Assert.Equal(95000,(await db.SellerSettlements.SingleAsync()).NetAmount);Assert.Empty(await db.Set<ShopLedgerEntry>().ToArrayAsync());Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
        });
    }
}
