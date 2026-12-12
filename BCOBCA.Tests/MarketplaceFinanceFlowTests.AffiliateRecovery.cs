using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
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
    public async Task LegacyAffiliateEvidenceCanBeRestoredAfterPartialRefundWithoutRepeatingRewardsOrShopAccrual()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();await WaitingAffiliateAsync(db,f);var data=await f.Add("AFFILIATE-LEGACY-RESTORE",0,earnings:false,quantity:2);
            db.Add(new AffiliateAttribution{OrderId=data.Order.Id,AffiliateProfileId=(await db.AffiliateProfiles.SingleAsync()).Id,CreatedAt=data.Order.CreatedAt});await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await using(var tx=await f.Repo.BeginTransactionAsync(default)){await f.Finance.AccrueOrderAsync(data.Order.Id,default);await tx.CommitAsync();}db.ChangeTracker.Clear();
            Assert.Empty(await db.AffiliateCommissions.ToArrayAsync());Assert.Single(await db.Set<AfterSalesEvent>().Where(e=>e.Action=="AFFILIATE_ORIGINAL_SNAPSHOT_REVIEW").ToArrayAsync());
            var id=await f.Cases.RequestAsync(f.Buyer.Id,data.Order.Id,"legacy-affiliate-half",new("Một sản phẩm sai mẫu","REFUND_ONLY",[new(data.Item.Id,1)],[f.ReturnProof()]),default);
            await f.Cases.DecideAsync(f.Owner.Id,f.Shop.Id,id,new("ACCEPT","Đồng ý hoàn phần hàng lỗi",[]),default);
            await f.SetOriginalRefundStatusAsync(f.Admin.Id,id,new("COMPLETED","LEGACY-AFFILIATE-REFUND",false,"Giao dịch mô phỏng trong dữ liệu kiểm thử"),default);db.ChangeTracker.Clear();
            // Explicit verified-original evidence restoration in the isolated fixture,
            // never a current-rate fallback or a production backfill.
            var line=await db.OrderItems.SingleAsync();line.AffiliateCommissionRateSnapshot=.1m;line.AffiliateCommissionAmountSnapshot=10000;line.AffiliateRankSnapshot=0;line.AffiliateRankNameSnapshot="Hạng gốc đã xác minh";
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            for(var repeat=0;repeat<2;repeat++){
                await using var tx=await f.Repo.BeginTransactionAsync(default);await f.Finance.AccrueOrderAsync(data.Order.Id,default);await tx.CommitAsync();db.ChangeTracker.Clear();
            }
            var commission=Assert.Single(await db.AffiliateCommissions.ToArrayAsync());Assert.Equal(10000,commission.CommissionAmount);Assert.Equal(5000,commission.ReversedAmount);
            Assert.Equal(5000,(await db.AffiliateWallets.SingleAsync()).PendingBalance);Assert.Single(await db.SellerSettlements.ToArrayAsync());
            Assert.Single(await db.PointTransactions.Where(p=>p.ReferenceId==data.Order.Id&&p.Type=="ORDER_EARN").ToArrayAsync());
            Assert.Equal(5000,Assert.Single(await db.Set<AffiliateWalletTransaction>().Where(t=>t.ReferenceType=="Commission"&&t.Type=="PENDING_CREDIT").ToArrayAsync()).Amount);
        });
    }

    [Fact]
    public async Task PartialAffiliateRefundLimitsPaidAllocationAndLaterFullRefundCreatesRecoverableDebt()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var affiliate=await WaitingAffiliateAsync(db,f);var data=await f.Add("AFFILIATE-NET-PAYOUT",0,earnings:false,quantity:2);
            await using(var tx=await f.Repo.BeginTransactionAsync(default)){
                await AffiliateSources.CaptureAsync(f.Repo,await db.Orders.SingleAsync(),await db.OrderItems.ToArrayAsync(),null,default);await db.SaveChangesAsync();
                await f.Finance.AccrueOrderAsync(data.Order.Id,default);await tx.CommitAsync();
            }db.ChangeTracker.Clear();
            async Task RefundOne(string key,bool exception){
                var input=new ReturnCaseInput("Hoàn một phần hàng lỗi","REFUND_ONLY",[new(data.Item.Id,1)],[f.ReturnProof()]);
                var id=exception?await f.Cases.ExceptionAsync(f.Admin.Id,data.Order.Id,key,input,default):await f.Cases.RequestAsync(f.Buyer.Id,data.Order.Id,key,input,default);
                await f.Cases.DecideAsync(f.Owner.Id,f.Shop.Id,id,new("ACCEPT","Đồng ý hoàn một sản phẩm",[]),default);
                await f.SetOriginalRefundStatusAsync(f.Admin.Id,id,new("COMPLETED",key,false,"Xác nhận mô phỏng trong cơ sở dữ liệu kiểm thử"),default);db.ChangeTracker.Clear();
            }
            await RefundOne("AFFILIATE-BEFORE-PAYOUT",false);await AgeAffiliateDeliveryAsync(db,data.Order.Id);
            Assert.True(await f.Finance.ReleaseOneCommissionAsync(default));db.ChangeTracker.Clear();Assert.Equal(5000,(await db.AffiliateWallets.SingleAsync()).AvailableBalance);
            await new WithdrawalConfigurationService(f.Repo).UpdateAsync(f.Admin.Id,new(0m,1m,50000000m,WithdrawalConfiguration.InitialRevision),default);db.ChangeTracker.Clear();
            await new UserWalletService(f.Repo,f.Config).TransferAffiliateAsync(affiliate.Id,"fund-recovery-payout",new(5000),default);
            var withdrawal=await f.Finance.WithdrawAsync(affiliate.Id,"affiliate-net-withdraw",new(5000,"Test bank","123456789","AFFILIATE TEST"),default);db.ChangeTracker.Clear();
            await f.Finance.SetWithdrawalStatusAsync(f.Admin.Id,withdrawal,new("APPROVED"),default);db.ChangeTracker.Clear();
            await f.Finance.SaveWithdrawalProofAsync(f.Admin.Id, withdrawal, new("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jp1sAAAAASUVORK5CYII=", "image/png"), default); db.ChangeTracker.Clear();
            await f.Finance.SetWithdrawalStatusAsync(f.Admin.Id,withdrawal,new("PAID","AFFILIATE-NET-BANK"),default);db.ChangeTracker.Clear();
            var commission=await db.AffiliateCommissions.SingleAsync();Assert.Equal("PAID",commission.Status);Assert.Equal(5000,commission.PaidAmount);Assert.Equal(5000,commission.ReversedAmount);
            await RefundOne("AFFILIATE-AFTER-PAYOUT",true);
            var wallet=await db.AffiliateWallets.SingleAsync();Assert.Equal(0,wallet.PendingBalance);Assert.Equal(0,wallet.AvailableBalance);Assert.Equal(5000,wallet.DebtBalance);
            var next=await f.Add("AFFILIATE-DEBT-RECOVERY",0,earnings:false);var product=await db.Products.SingleAsync();product.AffiliateMaxRate=.08m;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await using(var tx=await f.Repo.BeginTransactionAsync(default)){
                await AffiliateSources.CaptureAsync(f.Repo,await db.Orders.SingleAsync(o=>o.Id==next.Order.Id),await db.OrderItems.Where(i=>i.OrderId==next.Order.Id).ToArrayAsync(),null,default);await db.SaveChangesAsync();
                await f.Finance.AccrueOrderAsync(next.Order.Id,default);await tx.CommitAsync();
            }db.ChangeTracker.Clear();await AgeAffiliateDeliveryAsync(db,next.Order.Id);Assert.True(await f.Finance.ReleaseOneCommissionAsync(default));db.ChangeTracker.Clear();
            wallet=await db.AffiliateWallets.SingleAsync();Assert.Equal(0,wallet.DebtBalance);Assert.Equal(3000,wallet.AvailableBalance);
            Assert.Equal(-5000,Assert.Single(await db.Set<AffiliateWalletTransaction>().Where(t=>t.Type=="RECOVERY_DEBIT").ToArrayAsync()).Amount);
        });
    }

    [Fact]
    public async Task AffiliateSnapshotMigrationRoundtripPreservesExistingWalletAndOriginalCommission()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();await WaitingAffiliateAsync(db,f);var data=await f.Add("AFFILIATE-MIGRATION",0,earnings:false);
            await using(var tx=await f.Repo.BeginTransactionAsync(default)){
                await AffiliateSources.CaptureAsync(f.Repo,await db.Orders.SingleAsync(),await db.OrderItems.ToArrayAsync(),null,default);await db.SaveChangesAsync();
                await f.Finance.AccrueOrderAsync(data.Order.Id,default);await tx.CommitAsync();
            }db.ChangeTracker.Clear();
            await db.GetService<IMigrator>().MigrateAsync("20261202022335_VoucherOnlyShippingSupport");db.ChangeTracker.Clear();
            Assert.Equal(10000,(await db.AffiliateWallets.SingleAsync()).PendingBalance);Assert.Equal(10000,await db.AffiliateCommissions.Select(c=>c.CommissionAmount).SingleAsync());
            await db.GetService<IMigrator>().MigrateAsync();db.ChangeTracker.Clear();Assert.False(db.Database.HasPendingModelChanges());
            Assert.Null((await db.OrderItems.SingleAsync()).AffiliateCommissionRateSnapshot);Assert.Equal(10000,(await db.AffiliateWallets.SingleAsync()).PendingBalance);
            Assert.Equal(.1m,(await db.AffiliateCommissions.SingleAsync()).CommissionRate);Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
        });
    }
}
