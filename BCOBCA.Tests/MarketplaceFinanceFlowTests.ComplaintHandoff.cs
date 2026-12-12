using BCOBCA.BLL.Common;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task ComplaintRefundDecisionReusesTheApprovedObligationAndKeepsSettlementHeld()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("COMPLAINT-HANDOFF",2);
            var refund=await f.Cases.RequestAsync(f.Buyer.Id,data.Order.Id,"complaint-return",new("Sản phẩm không đúng mô tả","RETURN_REFUND",[],[f.ReturnProof()]),default);
            var complaint=await f.Cases.ComplainAsync(f.Buyer.Id,data.Order.Id,new(refund,"Cần sàn xác minh kết quả xử lý",[]),default);db.ChangeTracker.Clear();
            await f.Cases.ResolveComplaintAsync(f.Admin.Id,complaint,new("RESOLVED","Đã xác minh và quyết định hoàn tiền khách","REFUND_ONLY"),default);db.ChangeTracker.Clear();
            var row=Assert.Single(await db.Refunds.ToArrayAsync());Assert.Equal(refund,row.Id);Assert.Equal("APPROVED",row.Status);Assert.Equal("REFUND_ONLY",row.Mode);
            Assert.Equal(refund,(await db.Set<OrderComplaint>().SingleAsync()).RefundId);Assert.Empty(await db.PaymentTransactions.ToArrayAsync());
            (await db.Orders.SingleAsync()).ProtectionExpiresAt=DateTimeOffset.UtcNow.AddDays(-1);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.False(await f.Ledger.SettleOneAsync(default));
            await Assert.ThrowsAsync<BusinessException>(()=>f.Cases.ResolveComplaintAsync(f.Admin.Id,complaint,new("RESOLVED","Không được tạo nghĩa vụ trùng","REFUND_ONLY"),default));Assert.Single(await db.Refunds.ToArrayAsync());
        });
    }

    [Fact]
    public async Task StandaloneComplaintCreatesOneExplicitFullRefundWithActorHistory()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();var data=await f.Add("COMPLAINT-NEW-REFUND",2);
            var complaint=await f.Cases.ComplainAsync(f.Buyer.Id,data.Order.Id,new(null,"Khách yêu cầu hoàn toàn bộ tiền hàng",[]),default);db.ChangeTracker.Clear();
            await f.Cases.ResolveComplaintAsync(f.Admin.Id,complaint,new("RESOLVED","Đối chiếu bằng chứng và chấp nhận hoàn toàn bộ","REFUND_ONLY",new("Hoàn toàn bộ tiền hàng theo kết luận","REFUND_ONLY",[],[])),default);db.ChangeTracker.Clear();
            var refund=Assert.Single(await db.Refunds.ToArrayAsync());Assert.Equal(100000,refund.Amount);Assert.Equal("APPROVED",refund.Status);
            var detail=await f.Cases.ComplaintDetailAsync(f.Admin.Id,complaint,null,true,default);Assert.Equal(refund.Id,detail.Complaint.RefundId);Assert.Contains(detail.History,e=>e.ActorAccountId==f.Admin.Id&&e.ActorName==f.Admin.Email);
            Assert.Empty(await db.PaymentTransactions.ToArrayAsync());
        });
    }
}
