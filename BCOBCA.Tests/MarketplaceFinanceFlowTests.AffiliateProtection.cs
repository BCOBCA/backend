using BCOBCA.BLL.Common;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    private static async Task AgeAffiliateDeliveryAsync(ApplicationDbContext db,Guid orderId)
    {
        var at=DateTimeOffset.UtcNow.AddDays(-8);var order=await db.Orders.SingleAsync(o=>o.Id==orderId);
        order.CreatedAt=at.AddDays(-1);order.DeliveredAt=at;order.CompletedAt=at;order.ProtectionExpiresAt=at.AddDays(7);
        var payment=await db.Payments.SingleAsync(p=>p.OrderId==orderId);payment.CreatedAt=order.CreatedAt;payment.PaidAt=at;
        var shipments=await db.Shipments.Where(s=>s.OrderId==orderId).ToArrayAsync();foreach(var shipment in shipments)shipment.DeliveredAt=at;
        var ids=shipments.Select(s=>s.Id).ToArray();foreach(var e in await db.Set<ShipmentEvent>().Where(e=>ids.Contains(e.ShipmentId)).ToArrayAsync())e.OccurredAt=at;
        foreach(var c in await db.Set<CarrierCodCollection>().Where(c=>ids.Contains(c.ShipmentId)).ToArrayAsync())c.CollectedAt=at;
        await db.SaveChangesAsync();db.ChangeTracker.Clear();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AffiliateAutomaticallyReleasesOnlyNetValidMoneyAfterProtectionAndNeverWaitsForRemittance(bool refundBeforeRelease)
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();await WaitingAffiliateAsync(db,f);var data=await f.Add("AFFILIATE-AUTO-NET",0,earnings:false,quantity:2);
            await using(var tx=await f.Repo.BeginTransactionAsync(default)){
                await AffiliateSources.CaptureAsync(f.Repo,await db.Orders.SingleAsync(),await db.OrderItems.ToArrayAsync(),null,default);
                await db.SaveChangesAsync();await f.Finance.AccrueOrderAsync(data.Order.Id,default);await tx.CommitAsync();
            }db.ChangeTracker.Clear();Assert.False(await f.Finance.ReleaseOneCommissionAsync(default));
            async Task RefundHalf(bool exception){
                var input=new BCOBCA.BLL.DTOs.ReturnCaseInput("Hoàn một phần hàng lỗi","REFUND_ONLY",[new(data.Item.Id,1)],[f.ReturnProof()]);
                var id=exception?await f.Cases.ExceptionAsync(f.Admin.Id,data.Order.Id,"affiliate-half",input,default):await f.Cases.RequestAsync(f.Buyer.Id,data.Order.Id,"affiliate-half",input,default);
                await f.Cases.DecideAsync(f.Owner.Id,f.Shop.Id,id,new("ACCEPT","Đồng ý hoàn phần hàng lỗi",[]),default);
                await f.SetOriginalRefundStatusAsync(f.Admin.Id,id,new("COMPLETED","AFFILIATE-TEST-REFUND",false,"Mô phỏng xác nhận hoàn trong cơ sở dữ liệu kiểm thử"),default);db.ChangeTracker.Clear();
            }
            if(refundBeforeRelease){await RefundHalf(false);var day=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);Assert.Equal(0,(await f.Reports.InsightsAsync(f.Admin.Id,new(day,day),default)).Performance.AffiliateCost);}
            await AgeAffiliateDeliveryAsync(db,data.Order.Id);
            Assert.True(await f.Finance.ReleaseOneCommissionAsync(default));db.ChangeTracker.Clear();Assert.False(await f.Finance.ReleaseOneCommissionAsync(default));
            if(!refundBeforeRelease)await RefundHalf(true);
            var wallet=await db.AffiliateWallets.SingleAsync();Assert.Equal(0,wallet.PendingBalance);Assert.Equal(5000,wallet.AvailableBalance);Assert.Equal(0,wallet.DebtBalance);
            Assert.Equal(5000,(await db.AffiliateCommissions.SingleAsync()).ReversedAmount);Assert.Single(await db.Set<AffiliateWalletTransaction>().Where(t=>t.ReferenceType=="Commission"&&t.Type=="CREDIT").ToArrayAsync());
            Assert.Null((await db.Orders.SingleAsync()).SettledAt);Assert.Empty(await db.Set<PlatformReceipt>().ToArrayAsync());
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);Assert.Equal(5000,(await f.Reports.InsightsAsync(f.Admin.Id,new(today,today),default)).Performance.AffiliateCost);
        });
    }

    [Fact]
    public async Task AffiliateDisputeKeepsWaitingFundsAfterSevenDaysAndReleaseResumesAfterRejection()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();await WaitingAffiliateAsync(db,f);var data=await f.Add("AFFILIATE-DISPUTE-HOLD",0,earnings:false);
            await using(var tx=await f.Repo.BeginTransactionAsync(default)){
                await AffiliateSources.CaptureAsync(f.Repo,await db.Orders.SingleAsync(),await db.OrderItems.ToArrayAsync(),null,default);await db.SaveChangesAsync();
                await f.Finance.AccrueOrderAsync(data.Order.Id,default);await tx.CommitAsync();
            }db.ChangeTracker.Clear();await AgeAffiliateDeliveryAsync(db,data.Order.Id);
            var id=await f.Cases.ExceptionAsync(f.Admin.Id,data.Order.Id,"affiliate-dispute",new("Cần xác minh hàng hoàn","REFUND_ONLY",[],[]),default);db.ChangeTracker.Clear();
            Assert.False(await f.Finance.ReleaseOneCommissionAsync(default));Assert.Equal(10000,(await db.AffiliateWallets.SingleAsync()).PendingBalance);
            await f.Cases.DecideAsync(f.Owner.Id,f.Shop.Id,id,new("REJECT","Kết quả xác minh không đủ điều kiện hoàn",[]),default);db.ChangeTracker.Clear();
            Assert.False(await f.Finance.ReleaseOneCommissionAsync(default));
            await f.Cases.AdminDecisionAsync(f.Admin.Id,id,new("REJECT","Kết luận cuối cùng sau khi xác minh",[]),default);db.ChangeTracker.Clear();
            Assert.True(await f.Finance.ReleaseOneCommissionAsync(default));db.ChangeTracker.Clear();Assert.Equal(10000,(await db.AffiliateWallets.SingleAsync()).AvailableBalance);
        });
    }

    private static async Task<User> WaitingAffiliateAsync(ApplicationDbContext db,Fixture f)
    {
        var user=new User{AccountId=f.Owner.Id,FullName="Affiliate waiting fixture",ReferralCode="AFFWAIT01"};
        var profile=new AffiliateProfile{UserId=user.Id,AffiliateCode="AFFWAIT01",Status="ACTIVE",JoinedAt=DateTimeOffset.UtcNow};
        db.AddRange(user,profile,new AffiliateWallet{AffiliateProfileId=profile.Id,Currency="VND"},new UserMembership{UserId=user.Id,TierId=await db.Set<MembershipTier>().Select(t=>t.Id).FirstAsync(),MemberCode="AFFWAIT-MEMBER"});
        (await db.Users.SingleAsync(u=>u.Id==f.Buyer.Id)).ReferredByUserId=user.Id;
        var product=await db.Products.SingleAsync();product.AffiliateEnabled=true;product.AffiliateMaxRate=.1m;product.AffiliateBudget=100000;
        foreach(var rank in await db.Set<AffiliateRank>().ToArrayAsync())rank.CommissionRate=.1m;
        await db.SaveChangesAsync();db.ChangeTracker.Clear();return user;
    }

    [Fact]
    public async Task AffiliatePlacementSnapshotSurvivesRankProductCapBudgetAndEnablementChanges()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();await WaitingAffiliateAsync(db,f);var data=await f.Add("AFFILIATE-ORIGINAL-PLACEMENT",0,earnings:false);
            await using(var tx=await f.Repo.BeginTransactionAsync(default)){
                await AffiliateSources.CaptureAsync(f.Repo,await db.Orders.SingleAsync(),await db.OrderItems.ToArrayAsync(),null,default);
                await db.SaveChangesAsync();await tx.CommitAsync();
            }db.ChangeTracker.Clear();
            var product=await db.Products.SingleAsync();product.AffiliateEnabled=false;product.AffiliateMaxRate=0;product.AffiliateBudget=0;
            foreach(var rank in await db.Set<AffiliateRank>().ToArrayAsync())rank.CommissionRate=.5m;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await using(var tx=await f.Repo.BeginTransactionAsync(default)){await f.Finance.AccrueOrderAsync(data.Order.Id,default);await tx.CommitAsync();}db.ChangeTracker.Clear();
            var commission=Assert.Single(await db.AffiliateCommissions.ToArrayAsync());Assert.Equal(.1m,commission.CommissionRate);Assert.Equal(10000,commission.CommissionAmount);
            var wallet=await db.AffiliateWallets.SingleAsync();Assert.Equal(10000,wallet.PendingBalance);Assert.Equal(0,wallet.AvailableBalance);
        });
    }

    [Fact]
    public async Task AffiliateWaitingFundsCannotBecomeWithdrawableOrOfficialCostBeforeSevenDays()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();await WaitingAffiliateAsync(db,f);var data=await f.Add("AFFILIATE-SEVEN-DAY-WAIT",0,earnings:false);
            await using(var tx=await f.Repo.BeginTransactionAsync(default)){
                await AffiliateSources.CaptureAsync(f.Repo,await db.Orders.SingleAsync(),await db.OrderItems.ToArrayAsync(),null,default);
                await db.SaveChangesAsync();await f.Finance.AccrueOrderAsync(data.Order.Id,default);await tx.CommitAsync();
            }db.ChangeTracker.Clear();
            (await db.Orders.SingleAsync()).SettledAt=DateTimeOffset.UtcNow;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await new BCOBCA.BLL.Services.WithdrawalConfigurationService(f.Repo).UpdateAsync(f.Admin.Id,new(0m,1m,50000000m,WithdrawalConfiguration.InitialRevision),default);db.ChangeTracker.Clear();
            var affiliateId=(await db.AffiliateProfiles.SingleAsync()).UserId;
            await Assert.ThrowsAsync<BusinessException>(()=>f.Finance.WithdrawAsync(affiliateId,"waiting-cannot-withdraw",new(10000,"Test bank","123456789","AFFILIATE TEST"),default));db.ChangeTracker.Clear();
            Assert.Empty(await db.AffiliateWithdrawals.ToArrayAsync());
            var commission=await db.AffiliateCommissions.SingleAsync();await Assert.ThrowsAsync<BusinessException>(()=>f.Finance.ApproveCommissionAsync(f.Admin.Id,commission.Id,default));db.ChangeTracker.Clear();
            var wallet=await db.AffiliateWallets.SingleAsync();Assert.Equal(10000,wallet.PendingBalance);Assert.Equal(0,wallet.AvailableBalance);
            var day=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);Assert.Equal(0,(await f.Reports.InsightsAsync(f.Admin.Id,new(day,day),default)).Performance.AffiliateCost);
        });
    }
}
