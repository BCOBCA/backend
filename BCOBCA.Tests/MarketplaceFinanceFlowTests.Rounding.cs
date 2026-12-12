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
    public async Task ThreePartialRefundsPreserveBookCentsAndReturnExactlyTheOriginalBankAmount()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("THREE-ROUNDED-REFUNDS",2,quantity:3);
            var order=await db.Orders.SingleAsync();order.Subtotal=100001;order.TotalAmount=100001;(await db.Payments.SingleAsync()).Amount=100001;(await db.Shipments.SingleAsync()).CollectedCodAmount=100001;
            var item=await db.Set<OrderItem>().SingleAsync();item.TotalPrice=100001;var seller=await db.Set<SellerOrder>().SingleAsync();seller.Subtotal=100001;seller.TotalAmount=100001;
            var settlement=await db.Set<SellerSettlement>().SingleAsync();settlement.GrossAmount=100001;settlement.FeeAmount=5000.05m;settlement.NetAmount=95000.95m;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var banking=new MarketplaceBankingService(f.Repo,f.Config);var bankId=await banking.CreateAsync(f.BuyerAccount.Id,new(Guid.NewGuid(),"CUSTOMER_REFUND",null,new("Test Bank","111111111111","CUSTOMER"),"Tài khoản nhận hoàn tiền"),default);db.ChangeTracker.Clear();
            var bank=Assert.Single(await banking.AccountsAsync(f.BuyerAccount.Id,null,default));bank=await banking.ReviewAsync(f.Admin.Id,bankId,new("VERIFIED","Đã kiểm tra tài khoản nhận hoàn tiền",true,new("bank.png","image/png",Proof),bank.Revision),default);db.ChangeTracker.Clear();
            var transfers=new MarketplaceTransferService(f.Repo,f.Config,f.Ledger,f.Refunds);var expected=new[]{33334m,33333m,33334m};
            for(var i=0;i<3;i++)
            {
                var refund=await f.Cases.RequestAsync(f.Buyer.Id,data.Order.Id,"partial-round-"+i,new("Hoàn một phần sản phẩm bị sai mẫu","REFUND_ONLY",[new(data.Item.Id,1)],[f.ReturnProof()]),default);
                await f.Cases.DecideAsync(f.Owner.Id,f.Shop.Id,refund,new("ACCEPT","Đồng ý hoàn tiền phần sản phẩm đã kiểm tra",[]),default);db.ChangeTracker.Clear();
                (await db.Refunds.SingleAsync(r=>r.Id==refund)).Destination="ORIGINAL";await db.SaveChangesAsync();db.ChangeTracker.Clear();
                var obligation=await db.Refunds.AsNoTracking().SingleAsync(r=>r.Id==refund);
                var execution=await transfers.StartAsync(f.Admin.Id,new(Guid.NewGuid(),"REFUND",refund,bankId,obligation.Amount,bank.Revision,"Chuẩn bị hoàn phần sản phẩm"),default);db.ChangeTracker.Clear();Assert.Equal(expected[i],execution.ExpectedCashAmount);
                await transfers.RecordOutcomeAsync(f.Admin.Id,execution.Id,new("SUCCEEDED",obligation.Amount,"BANK-PART-ROUND-"+i,DateTimeOffset.UtcNow,true,new("paid.png","image/png",Proof),"Đã kiểm tra khoản hoàn thực tế",execution.Revision,CashAmount:expected[i]),default);db.ChangeTracker.Clear();
            }
            Assert.Equal(100001,await db.Refunds.SumAsync(r=>r.Amount));Assert.Equal(100001,await db.Refunds.SumAsync(r=>r.ActualCashAmount??0));Assert.Equal(0,await db.Refunds.SumAsync(r=>r.RoundingDifference??0));
            Assert.Equal(-100001,await db.PaymentTransactions.SumAsync(t=>t.Amount));Assert.Equal("REFUNDED",(await db.Payments.SingleAsync()).Status);
        });
    }

    [Fact]
    public async Task PositiveBookRefundRoundedToZeroNeedsNoBankProfileOrFakeCashTransaction()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("ROUND-ONLY-REFUND",2,quantity:3);
            var order=await db.Orders.SingleAsync();order.DiscountAmount=99999;order.TotalAmount=1;(await db.Payments.SingleAsync()).Amount=1;(await db.Shipments.SingleAsync()).CollectedCodAmount=1;
            var item=await db.Set<OrderItem>().SingleAsync();item.DiscountAmount=99999;item.TotalPrice=1;var seller=await db.Set<SellerOrder>().SingleAsync();seller.DiscountAmount=99999;seller.TotalAmount=1;
            var settlement=await db.Set<SellerSettlement>().SingleAsync();settlement.GrossAmount=1;settlement.FeeAmount=.05m;settlement.NetAmount=.95m;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var refund=await f.Cases.RequestAsync(f.Buyer.Id,data.Order.Id,"rounding-only-refund",new("Hoàn phần sản phẩm sai mẫu","REFUND_ONLY",[new(data.Item.Id,1)],[f.ReturnProof()]),default);
            await f.Cases.DecideAsync(f.Owner.Id,f.Shop.Id,refund,new("ACCEPT","Đồng ý hoàn phần tiền đã được duyệt",[]),default);db.ChangeTracker.Clear();
            (await db.Refunds.SingleAsync(r => r.Id == refund)).Destination = "ORIGINAL";await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var transfers=new MarketplaceTransferService(f.Repo,f.Config,f.Ledger,f.Refunds);var obligation=await db.Refunds.AsNoTracking().SingleAsync();Assert.Equal(.33m,obligation.Amount);
            var execution=await transfers.StartAsync(f.Admin.Id,new(Guid.NewGuid(),"REFUND",refund,null,.33m,Guid.Empty,"Xử lý chênh lệch dưới một đồng"),default);db.ChangeTracker.Clear();Assert.Equal(0,execution.ExpectedCashAmount);
            var input=new TransferOutcomeInput("SUCCEEDED",.33m,"",null,true,null,"Đã kiểm tra khoản không phát sinh tiền chuyển",execution.Revision,CashAmount:0);
            await transfers.RecordOutcomeAsync(f.Admin.Id,execution.Id,input,default);db.ChangeTracker.Clear();await transfers.RecordOutcomeAsync(f.Admin.Id,execution.Id,input,default);db.ChangeTracker.Clear();
            var completed=await db.Refunds.SingleAsync();Assert.Equal("COMPLETED",completed.Status);Assert.Equal(0,completed.ActualCashAmount);Assert.Equal(.33m,completed.RoundingDifference);Assert.Empty(await db.PaymentTransactions.ToArrayAsync());
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);Assert.Empty((await f.Reports.RecordsAsync(f.Admin.Id,"CASH",new FinancePeriod(today,today),default)).Items);
        });
    }

    [Fact]
    public async Task BankPayoutKeepsFractionalWalletDebitAndRecordsActualWholeDongAndVariance()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();await f.Add("ROUND-BANK-PAYOUT");await f.Ledger.SettleOneAsync(default);db.ChangeTracker.Clear();
            var settings=await f.Ledger.SettingsAsync(default);var withdrawal=await f.Ledger.WithdrawAsync(f.Owner.Id,f.Shop.Id,"round-payout",new(50000.50m,"Test Bank","123456789012","SHOP OWNER",settings.Revision),default);
            await f.Ledger.DecideWithdrawalAsync(f.Admin.Id,withdrawal,new("APPROVED","Kiểm tra trước khi chuyển khoản"),default);db.ChangeTracker.Clear();
            var banking=new MarketplaceBankingService(f.Repo,f.Config);var bankId=await banking.CreateAsync(f.Owner.Id,new(Guid.NewGuid(),"SHOP_WITHDRAWAL",f.Shop.Id,new("Test Bank","123456789012","SHOP OWNER"),"Tài khoản của cửa hàng"),default);db.ChangeTracker.Clear();
            var bank=Assert.Single(await banking.AccountsAsync(f.Owner.Id,null,default));bank=await banking.ReviewAsync(f.Admin.Id,bankId,new("VERIFIED","Đã kiểm tra quyền sở hữu tài khoản",true,new("bank.png","image/png",Proof),bank.Revision),default);db.ChangeTracker.Clear();
            var transfers=new MarketplaceTransferService(f.Repo,f.Config,f.Ledger,f.Refunds);var execution=await transfers.StartAsync(f.Admin.Id,new(Guid.NewGuid(),"WITHDRAWAL",withdrawal,bankId,50000.50m,bank.Revision,"Chuẩn bị trả số dư shop"),default);db.ChangeTracker.Clear();
            var outcome=new TransferOutcomeInput("SUCCEEDED",50000.50m,"BANK-ROUND-1",DateTimeOffset.UtcNow,true,new("paid.png","image/png",Proof),"Đã đối chiếu khoản thực chuyển",execution.Revision,CashAmount:50001);
            await Assert.ThrowsAsync<BusinessException>(()=>transfers.RecordOutcomeAsync(f.Admin.Id,execution.Id,outcome with{CashAmount=50000.50m},default));
            await transfers.RecordOutcomeAsync(f.Admin.Id,execution.Id,outcome,default);db.ChangeTracker.Clear();
            var paid=await db.Set<ShopWithdrawal>().SingleAsync();Assert.Equal(50000.50m,paid.Amount);Assert.Equal(50001,paid.ActualCashAmount);Assert.Equal(-.50m,paid.RoundingDifference);
            var wallet=await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default);Assert.Equal(44999.50m,wallet.Summary.AvailableBalance);Assert.Equal(50001,wallet.Summary.PaidTotal);
            Assert.Equal(-50000.50m,(await db.Set<ShopLedgerEntry>().SingleAsync(e=>e.Type=="WITHDRAW_HOLD")).Amount);
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var period=new FinancePeriod(today,today);
            var cash=Assert.Single((await f.Reports.RecordsAsync(f.Admin.Id,"CASH",period,default)).Items);Assert.Equal(-50001,cash.Amount);
            var overview=await f.Reports.OverviewAsync(f.Admin.Id,period,default);Assert.Equal(50001,overview.Period["shopPaid"]);Assert.Equal(.50m,overview.Period["roundingCost"]);
        });
    }
}
