using BCOBCA.BLL.Common;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task LegacyDiscountFundingMustBeReviewedAndPendingReturnKeepsTheVerifiedSubsidy()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("LEGACY-FUNDING",3,quantity:2);
            var order=await db.Orders.SingleAsync();order.TotalAmount=80000;order.DiscountAmount=20000;order.PlatformFeeRateSnapshot=null;
            var item=await db.OrderItems.SingleAsync();item.TotalPrice=80000;item.DiscountAmount=20000;
            (await db.Payments.SingleAsync()).Amount=80000;(await db.Shipments.SingleAsync()).CollectedCodAmount=80000;
            (await db.SellerOrders.SingleAsync()).TotalAmount=80000;var settlement=await db.SellerSettlements.SingleAsync();settlement.GrossAmount=80000;settlement.FeeAmount=4000;settlement.NetAmount=76000;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            // Exercise the migration against populated pre-review data in this scratch DB only.
            await db.GetService<IMigrator>().MigrateAsync("20261128101809_CarrierCompensationEvidence");await db.GetService<IMigrator>().MigrateAsync();db.ChangeTracker.Clear();
            Assert.True((await db.Orders.AsNoTracking().SingleAsync()).FinanceReviewRequired);
            await f.Match(data.Shipment,80000,"LEGACY-FUNDING-RECEIPT",80000);db.ChangeTracker.Clear();Assert.False(await f.Ledger.SettleOneAsync(default));
            var id=await f.Cases.RequestAsync(f.Buyer.Id,data.Order.Id,"legacy-half-return",new("Yêu cầu trả một sản phẩm sai mẫu","REFUND_ONLY",[new(data.Item.Id,1)],[]),default);db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.ReviewFundingAsync(f.Admin.Id,data.Order.Id,new([new(data.Item.Id,20000)],"ORIGINAL-VOUCHER-INVOICE","Chưa xác minh tỷ lệ phí sàn gốc"),default));db.ChangeTracker.Clear();
            await f.Ledger.ReviewFundingAsync(f.Admin.Id,data.Order.Id,new([new(data.Item.Id,20000)],"ORIGINAL-VOUCHER-INVOICE","Đối chiếu chứng từ gốc, sàn chịu toàn bộ voucher",.05m),default);db.ChangeTracker.Clear();
            Assert.False((await db.Orders.AsNoTracking().SingleAsync()).FinanceReviewRequired);Assert.Equal(10000,(await db.Set<RefundLine>().SingleAsync()).PlatformVoucherSubsidy);
            settlement=await db.SellerSettlements.AsNoTracking().SingleAsync();Assert.Equal(100000,settlement.GrossAmount);Assert.Equal(5000,settlement.FeeAmount);
            await f.Cases.DecideAsync(f.Owner.Id,f.Shop.Id,id,new("ACCEPT","Đồng ý hoàn phần sản phẩm sai mẫu",[]),default);db.ChangeTracker.Clear();
            await f.Refunds.SetRefundStatusAsync(f.Admin.Id,id,new("COMPLETED","BANK-LEGACY-HALF",false,"Đã đối chiếu hoàn khách phần thanh toán gốc"),default);db.ChangeTracker.Clear();
            order=await db.Orders.SingleAsync();order.DeliveredAt=DateTimeOffset.UtcNow.AddDays(-8);order.ProtectionExpiresAt=order.DeliveredAt.Value.AddDays(7);(await db.Shipments.SingleAsync()).DeliveredAt=order.DeliveredAt;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.True(await f.Ledger.SettleOneAsync(default));Assert.Equal(47500,(await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default)).Summary.AvailableBalance);
            Assert.Equal(1,await db.Set<AfterSalesEvent>().CountAsync(e=>e.Action=="LEGACY_VOUCHER_FUNDING_REVIEW"));
        });
    }
    [Theory]
    [InlineData(80000)]
    [InlineData(0)]
    public async Task PlatformFundsVoucherAndPartialReturnsReverseOnlyCustomerCashAndOriginalSubsidy(decimal customerPaid)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db);await f.Initialize();var data = await f.Add("PLATFORM-VOUCHER",3,"ONLINE",quantity:2,earnings:false);
            var subsidy = 100000-customerPaid;
            var order = await db.Orders.SingleAsync();order.TotalAmount = customerPaid;order.DiscountAmount = subsidy;
            var payment = await db.Payments.SingleAsync();payment.Amount = customerPaid;
            var item = await db.OrderItems.SingleAsync();item.TotalPrice = customerPaid;item.DiscountAmount = subsidy;item.PlatformVoucherSubsidy = subsidy;
            var seller = await db.SellerOrders.SingleAsync();seller.TotalAmount = customerPaid;seller.PlatformVoucherSubsidy = subsidy;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await using(var tx = await f.Repo.BeginTransactionAsync(default)) { await f.Finance.AccrueOrderAsync(order.Id,default);await db.SaveChangesAsync();await tx.CommitAsync(); }
            db.ChangeTracker.Clear();
            var accrued = await db.SellerSettlements.AsNoTracking().SingleAsync();Assert.Equal(100000,accrued.GrossAmount);Assert.Equal(5000,accrued.FeeAmount);Assert.Equal(95000,accrued.NetAmount);Assert.Equal(subsidy,accrued.PlatformVoucherSubsidy);
            if(customerPaid>0)await f.Ledger.RecordReceiptAsync(f.Admin.Id,new(payment.Id,customerPaid,"VOUCHER-RECEIPT",DateTimeOffset.UtcNow,"Đã xác minh tiền khách thanh toán",new("receipt.png","image/png",Proof),true),default);
            db.ChangeTracker.Clear();
            for(var n=0;n<2;n++)
            {
                var id=await f.Cases.RequestAsync(f.Buyer.Id,order.Id,"voucher-return-"+n,new("Trả lại một sản phẩm không đúng","REFUND_ONLY",[new(item.Id,1)],[]),default);db.ChangeTracker.Clear();
                await f.Cases.DecideAsync(f.Owner.Id,f.Shop.Id,id,new("ACCEPT","Xác minh và đồng ý hoàn sản phẩm",[]),default);db.ChangeTracker.Clear();
                await f.Refunds.SetRefundStatusAsync(f.Admin.Id,id,new("COMPLETED",customerPaid>0?"VOUCHER-REFUND-"+n:"",false,"Đã đối chiếu khoản hoàn và trợ giá"),default);db.ChangeTracker.Clear();
                var refund=await db.Refunds.AsNoTracking().SingleAsync(r=>r.Id==id);Assert.Equal(customerPaid/2,refund.Amount);
                Assert.Equal(subsidy/2,(await db.Set<RefundLine>().AsNoTracking().SingleAsync(l=>l.RefundId==id)).PlatformVoucherSubsidy);
                if(customerPaid==0)Assert.StartsWith("NO-CASH-REFUND:",refund.ProviderRefundCode);
                if(n==0){Assert.Equal("PARTIALLY_REFUNDED",(await db.Payments.AsNoTracking().SingleAsync()).Status);Assert.Contains(order.Id,await MarketplaceLedger.ReceivedOrderIds(f.Repo).ToArrayAsync());}
            }
            Assert.Equal(customerPaid,await db.Refunds.SumAsync(r=>r.Amount));
            Assert.Equal(subsidy,await db.Set<SettlementRefundAllocation>().SumAsync(a=>a.PlatformVoucherSubsidy));
            accrued=await db.SellerSettlements.AsNoTracking().SingleAsync();Assert.Equal(100000,accrued.RefundedGross);Assert.Equal(5000,accrued.RefundedFee);Assert.Equal(95000,accrued.RefundedNet);
            Assert.Equal("REFUNDED",(await db.Orders.AsNoTracking().SingleAsync()).Status);
        });
    }

    [Fact]
    public async Task AdminExceptionHoldsAlreadyCreditedFundsAndReleasesOnceOnRejection()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("AFTER-SETTLEMENT");
            await f.Match(data.Shipment,100000,"EXCEPTION-RECEIPT",100000);Assert.True(await f.Ledger.SettleOneAsync(default));db.ChangeTracker.Clear();
            var id=await f.Cases.ExceptionAsync(f.Admin.Id,data.Order.Id,"exception-hold",new("Xác minh ngoại lệ sau hạn bảo vệ","REFUND_ONLY",[],[]),default);db.ChangeTracker.Clear();
            var wallet=await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default);Assert.Equal(0,wallet.Summary.AvailableBalance);Assert.Equal(95000,wallet.Summary.DisputedBalance);Assert.Equal(0,wallet.Summary.DebtBalance);
            await f.Cases.AdminDecisionAsync(f.Admin.Id,id,new("REJECT","Kết quả kiểm tra không chấp nhận",[]),default);db.ChangeTracker.Clear();
            wallet=await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default);Assert.Equal(95000,wallet.Summary.AvailableBalance);Assert.Equal(0,wallet.Summary.DisputedBalance);
            Assert.Equal(1,await db.Set<ShopLedgerEntry>().CountAsync(l=>l.Type=="RETURN_RELEASE"));
        });
    }
}
