using BCOBCA.DAL.Context;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task MissingOriginalFeeNeverAccruesAtCurrentRateOrMarksOrderSettled()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("MISSING-ORIGINAL-FEE",8,earnings:false);
            db.RemoveRange(await db.Set<AuditLog>().Where(a=>a.Action=="ORIGINAL_FUNDING_CAPTURED").ToArrayAsync());
            var order=await db.Orders.SingleAsync();order.Status="COMPLETED";order.PlatformFeeRateSnapshot=null;await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await f.Ledger.SettleOneAsync(default);db.ChangeTracker.Clear();
            Assert.Empty(await db.Set<SellerSettlement>().ToArrayAsync());Assert.Empty(await db.Set<ShopLedgerEntry>().ToArrayAsync());Assert.Null((await db.Orders.SingleAsync()).SettledAt);
            await using(var tx=await f.Repo.BeginTransactionAsync(default)){await f.Finance.AccrueOrderAsync(data.Order.Id,default);await tx.CommitAsync();}
            db.ChangeTracker.Clear();Assert.Empty(await db.Set<SellerSettlement>().ToArrayAsync());Assert.Empty(await db.Set<PointTransaction>().ToArrayAsync());
            Assert.True((await db.Orders.SingleAsync()).FinanceReviewRequired);
        });
    }

    [Fact]
    public async Task ExistingRewardMarkerCannotSilentlyCloseAnOrderWithMissingSettlement()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("MISSING-SETTLEMENT-MARKER",8,earnings:false);
            (await db.Orders.SingleAsync()).Status="COMPLETED";
            db.Add(new PointTransaction{MembershipId=await db.Set<UserMembership>().Select(m=>m.Id).SingleAsync(),ReferenceId=data.Order.Id,ReferenceType="Order",Type="ORDER_EARN",Points=10,Description="Existing reward marker",CreatedAt=DateTimeOffset.UtcNow});
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await f.Ledger.SettleOneAsync(default);db.ChangeTracker.Clear();
            var order=await db.Orders.SingleAsync();Assert.Null(order.SettledAt);Assert.True(order.FinanceReviewRequired);
            Assert.Empty(await db.Set<SellerSettlement>().ToArrayAsync());Assert.Empty(await db.Set<ShopLedgerEntry>().ToArrayAsync());
            Assert.Single(await db.Set<PointTransaction>().ToArrayAsync());
            await Assert.ThrowsAsync<BusinessException>(()=>f.Ledger.ReviewFundingAsync(f.Admin.Id,data.Order.Id,new FundingReviewInput([new(data.Item.Id,0)],"SOURCE-REVIEW","Không được dùng rà soát trợ giá để xóa lỗi thiếu quyết toán",.05m),default));
        });
    }
}
