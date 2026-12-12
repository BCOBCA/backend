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
    [InlineData(false)]
    [InlineData(true)]
    public async Task PreparedWithdrawalRecordsVerifiedCashDespiteLaterDebtOrReleasesOnlyVerifiedFailure(bool failed)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("WITHDRAWAL-LATER-DEBT");
            await f.Ledger.SettleOneAsync(default);db.ChangeTracker.Clear();var settings=await f.Ledger.SettingsAsync(default);
            var withdrawal=await f.Ledger.WithdrawAsync(f.Owner.Id,f.Shop.Id,"later-debt",new(50000,"Test Bank","123456789012","SHOP OWNER",settings.Revision),default);
            await f.Ledger.DecideWithdrawalAsync(f.Admin.Id,withdrawal,new("APPROVED","Đã xác minh yêu cầu rút"),default);db.ChangeTracker.Clear();
            var banking=new MarketplaceBankingService(f.Repo,f.Config);var bank=await banking.RegisterWithdrawalBankAsync(f.Admin.Id,withdrawal,default);db.ChangeTracker.Clear();
            bank=await banking.ReviewAsync(f.Admin.Id,bank.Id,new("VERIFIED","Đối chiếu đúng chủ tài khoản",true,new("bank.png","image/png",Proof),bank.Revision),default);db.ChangeTracker.Clear();
            var transfers=new MarketplaceTransferService(f.Repo,f.Config,f.Ledger,f.Refunds);var execution=await transfers.StartAsync(f.Admin.Id,new(Guid.NewGuid(),"WITHDRAWAL",withdrawal,bank.Id,50000,bank.Revision,"Chuẩn bị trả tiền theo yêu cầu"),default);db.ChangeTracker.Clear();
            await f.RecordShopChargeAsync(new(data.Shipment.Id,"CUSTOMER_RETURN","SHOP",80000,80000,"DEBT-AFTER-PREPARE","Phí shop chịu phát sinh sau khi đã chuyển"));db.ChangeTracker.Clear();
            var result=new TransferOutcomeInput(failed?"VERIFIED_FAILED":"SUCCEEDED",50000,failed?"BANK-FAIL":"BANK-ACTUAL",DateTimeOffset.UtcNow,true,new("result.png","image/png",Proof),"Đã kiểm tra kết quả thực tế tại ngân hàng",execution.Revision);
            await transfers.RecordOutcomeAsync(f.Admin.Id,execution.Id,result,default);db.ChangeTracker.Clear();
            await transfers.RecordOutcomeAsync(f.Admin.Id,execution.Id,result,default);db.ChangeTracker.Clear();
            var row=await db.Set<ShopWithdrawal>().SingleAsync();Assert.Equal(failed?"FAILED":"PAID",row.Status);
            var wallet=await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default);Assert.Equal(0,wallet.Summary.ReservedBalance);Assert.Equal(failed?0:50000,wallet.Summary.PaidTotal);Assert.Equal(failed?15000:0,wallet.Summary.AvailableBalance);Assert.Equal(failed?0:35000,wallet.Summary.DebtBalance);
            Assert.Single(await db.Set<ShopLedgerEntry>().Where(e=>e.Type==(failed?"WITHDRAW_RELEASE":"WITHDRAW_PAID")).ToArrayAsync());
        });
    }

    [Fact]
    public async Task UnknownShopTransferRetainsReservationAndVerifiedCashPostsOnceWithActualDate()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();await f.Add("WITHDRAWAL-EXECUTION");
            Assert.True(await f.Ledger.SettleOneAsync(default));db.ChangeTracker.Clear();var settings=await f.Ledger.SettingsAsync(default);
            var withdrawal=await f.Ledger.WithdrawAsync(f.Owner.Id,f.Shop.Id,"execution-withdrawal",new(50000,"Test Bank","123456789012","SHOP OWNER",settings.Revision),default);
            await f.Ledger.DecideWithdrawalAsync(f.Admin.Id,withdrawal,new("APPROVED","Đã kiểm tra yêu cầu rút tiền"),default);db.ChangeTracker.Clear();
            var banking=new MarketplaceBankingService(f.Repo,f.Config);var bankId=await banking.CreateAsync(f.Owner.Id,new(Guid.NewGuid(),"SHOP_WITHDRAWAL",f.Shop.Id,new("Test Bank","123456789012","SHOP OWNER"),"Tài khoản của cửa hàng"),default);db.ChangeTracker.Clear();
            var bank=Assert.Single(await banking.AccountsAsync(f.Owner.Id,null,default));var transfers=new MarketplaceTransferService(f.Repo,f.Config,f.Ledger,f.Refunds);
            var input=new StartTransferInput(Guid.NewGuid(),"WITHDRAWAL",withdrawal,bankId,50000,bank.Revision,"Chuẩn bị chuyển tiền theo yêu cầu shop");
            await Assert.ThrowsAsync<BusinessException>(()=>transfers.StartAsync(f.Admin.Id,input,default));
            bank=await banking.ReviewAsync(f.Admin.Id,bankId,new("VERIFIED","Đã đối chiếu tài khoản đúng chủ sở hữu",true,new("verified.png","image/png",Proof),bank.Revision),default);db.ChangeTracker.Clear();input=input with{ExpectedBankRevision=bank.Revision};
            await Assert.ThrowsAsync<BusinessException>(()=>transfers.StartAsync(f.Owner.Id,input,default));
            var execution=await transfers.StartAsync(f.Admin.Id,input,default);db.ChangeTracker.Clear();
            Assert.Equal(execution.Id,(await transfers.StartAsync(f.Admin.Id,input,default)).Id);
            execution=await transfers.RecordOutcomeAsync(f.Admin.Id,execution.Id,new("UNKNOWN",50000,"",null,false,null,"Ngân hàng chưa xác minh kết quả chuyển tiền",execution.Revision),default);db.ChangeTracker.Clear();
            var wallet=await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default);Assert.Equal(50000,wallet.Summary.ReservedBalance);Assert.Equal(45000,wallet.Summary.AvailableBalance);Assert.Equal("APPROVED",(await db.Set<ShopWithdrawal>().SingleAsync()).Status);
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var summary=await f.Reports.ExecutionSummaryAsync(f.Admin.Id,"WITHDRAWAL",new(today,today),default);Assert.Equal(50000,summary.Approved);Assert.Equal(50000,summary.Processing);Assert.Equal(0,summary.Paid);
            await Assert.ThrowsAsync<BusinessException>(()=>transfers.StartAsync(f.Admin.Id,input with{Id=Guid.NewGuid()},default));
            var outcome=new TransferOutcomeInput("SUCCEEDED",50000,"BANK-EXECUTION-1",DateTimeOffset.UtcNow,true,new("paid.png","image/png",Proof),"Đã kiểm tra ngân hàng trừ tiền và người nhận chính xác",execution.Revision);
            await Assert.ThrowsAsync<BusinessException>(()=>transfers.RecordOutcomeAsync(f.Admin.Id,execution.Id,outcome with{Evidence=null},default));
            await Assert.ThrowsAsync<BusinessException>(()=>transfers.RecordOutcomeAsync(f.Admin.Id,execution.Id,outcome with{Amount=51000},default));
            await transfers.RecordOutcomeAsync(f.Admin.Id,execution.Id,outcome,default);db.ChangeTracker.Clear();
            await transfers.RecordOutcomeAsync(f.Admin.Id,execution.Id,outcome,default);db.ChangeTracker.Clear();
            wallet=await f.Wallet.WalletAsync(f.Owner.Id,f.Shop.Id,new(),default);Assert.Equal(0,wallet.Summary.ReservedBalance);Assert.Equal(50000,wallet.Summary.PaidTotal);
            Assert.Single(await db.Set<ShopLedgerEntry>().Where(e=>e.Type=="WITHDRAW_PAID").ToArrayAsync());
            var paid=await db.Set<ShopWithdrawal>().SingleAsync();Assert.Equal("PAID",paid.Status);Assert.InRange(Math.Abs((paid.CompletedAt!.Value-outcome.ExecutedAt!.Value).TotalMilliseconds),0,.01);
            summary=await f.Reports.ExecutionSummaryAsync(f.Admin.Id,"WITHDRAWAL",new(today,today),default);Assert.Equal(50000,summary.Paid);Assert.Equal(0,summary.Processing);Assert.Equal(0,summary.Approved);
            var history=await f.Reports.ShopHistoryAsync(f.Admin.Id,f.Shop.Id,new(today,today),default);Assert.Contains(history.Items,e=>e.ActorAccountId==f.Admin.Id&&e.ActorName==f.Admin.Email);await Assert.ThrowsAsync<BusinessException>(()=>f.Reports.ShopHistoryAsync(f.Owner.Id,f.Shop.Id,new(today,today),default));
        });
    }

    [Fact]
    public async Task VerifiedRefundFailureKeepsItsObligationAndAllowsANewAttempt()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("REFUND-EXECUTION",2);
            var refund=await f.Cases.RequestAsync(f.Buyer.Id,data.Order.Id,"manual-refund-execution",new("Hàng không đúng mô tả cần hoàn tiền","REFUND_ONLY",[],[f.ReturnProof()]),default);
            await f.Cases.DecideAsync(f.Owner.Id,f.Shop.Id,refund,new("ACCEPT","Đồng ý hoàn tiền cho khách",[]),default);db.ChangeTracker.Clear();
            var banking=new MarketplaceBankingService(f.Repo,f.Config);var bankId=await banking.CreateAsync(f.BuyerAccount.Id,new(Guid.NewGuid(),"CUSTOMER_REFUND",null,new("Test Bank","111111111111","CUSTOMER"),"Tài khoản nhận hoàn tiền"),default);db.ChangeTracker.Clear();
            var bank=Assert.Single(await banking.AccountsAsync(f.BuyerAccount.Id,null,default));bank=await banking.ReviewAsync(f.Admin.Id,bankId,new("VERIFIED","Đã đối chiếu thông tin người nhận hoàn tiền",true,new("bank.png","image/png",Proof),bank.Revision),default);db.ChangeTracker.Clear();
            (await db.Refunds.SingleAsync(r=>r.Id==refund)).Destination="ORIGINAL";await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var transfers=new MarketplaceTransferService(f.Repo,f.Config,f.Ledger,f.Refunds);var input=new StartTransferInput(Guid.NewGuid(),"REFUND",refund,bankId,100000,bank.Revision,"Chuẩn bị chuyển tiền hoàn khách");
            var execution=await transfers.StartAsync(f.Admin.Id,input,default);db.ChangeTracker.Clear();
            var outcome=new TransferOutcomeInput("VERIFIED_FAILED",100000,"BANK-FAILURE",DateTimeOffset.UtcNow,false,new("failed.png","image/png",Proof),"Ngân hàng xác minh giao dịch không thành công",execution.Revision);
            await Assert.ThrowsAsync<BusinessException>(()=>transfers.RecordOutcomeAsync(f.Admin.Id,execution.Id,outcome,default));
            await transfers.RecordOutcomeAsync(f.Admin.Id,execution.Id,outcome with{BankResultVerified=true},default);db.ChangeTracker.Clear();
            Assert.Equal("APPROVED",(await db.Refunds.SingleAsync()).Status);Assert.Empty(await db.PaymentTransactions.ToArrayAsync());Assert.False(await f.Ledger.SettleOneAsync(default));
            var retry=await transfers.StartAsync(f.Admin.Id,input with{Id=Guid.NewGuid()},default);Assert.NotEqual(execution.Id,retry.Id);
        });
    }
}
