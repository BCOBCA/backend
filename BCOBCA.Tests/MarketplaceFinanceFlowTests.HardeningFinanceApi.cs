using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using BCOBCA.API.Controllers;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task HardeningApiPreservesSelectedReturnReason()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var data = await f.Add("HARDEN-API-REASON",1,"ONLINE");
            var input = JsonSerializer.Deserialize<RefundRequest>(JsonSerializer.Serialize(new { reason="Sản phẩm bị hỏng cần hoàn hàng",reasonCode="DAMAGED",mode="RETURN_REFUND",items=Array.Empty<object>(),evidence=new[]{f.ReturnProof()} }),new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            var auth = DispatchProxy.Create<IAuthService,HardeningAuthProxy>();((HardeningAuthProxy)(object)auth).UserId=f.Buyer.Id;
            var controller = new RefundSettlementController(f.Refunds,auth,f.Cases) { ControllerContext = HardeningControllerContext(f.BuyerAccount.Id) };
            controller.Request.Headers["Idempotency-Key"]="harden-api-reason";
            await controller.RequestRefund(data.Order.Id,input,default);db.ChangeTracker.Clear();
            Assert.Equal("DAMAGED",(await db.Refunds.SingleAsync(r=>r.PaymentId==data.Payment.Id)).ReasonCode);
        });
    }

    [Fact]
    public async Task HardeningCompleteWalletApiCreditsAndRestocksOnlyOnce()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var data = await ReturnShipmentV2CaseAsync(db,f,"HARDEN-API-WALLET");
            var refund = await db.Refunds.SingleAsync(r=>r.Id==data.RefundId);refund.Destination="USER_WALLET";refund.ReturnReceivedAt=DateTimeOffset.UtcNow;refund.ReturnStage="INSPECTING";await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await f.Refunds.SetRefundStatusAsync(f.Admin.Id,data.RefundId,new("APPROVED","",true,"Admin duyệt nhập lại kho hàng hoàn"),default);db.ChangeTracker.Clear();
            var beforeStock=await db.ProductVariants.Where(v=>v.Id==f.Variant.Id).Select(v=>v.StockQuantity).SingleAsync();
            var method=typeof(RefundSettlementController).GetMethod("CompleteWallet");Assert.NotNull(method);
            var input=JsonSerializer.Deserialize("{\"reason\":\"Admin xác nhận hoàn vào ví\"}",method.GetParameters()[1].ParameterType,new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var controller = new RefundSettlementController(f.Refunds,null!,f.Cases) { ControllerContext=HardeningControllerContext(f.Admin.Id) };
            await Assert.ThrowsAsync<BusinessException>(() => f.Refunds.CompleteWalletAsync(f.BuyerAccount.Id,data.RefundId,new("Người mua không có quyền duyệt tiền"),default));db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(() => f.Refunds.CompleteWalletAsync(f.Owner.Id,data.RefundId,new("Shop không có quyền duyệt hoàn vào ví"),default));db.ChangeTracker.Clear();
            async Task CompleteConcurrently()
            {
                await using var separate = new ApplicationDbContext(options);
                try { await new Fixture(separate).Refunds.CompleteWalletAsync(f.Admin.Id,data.RefundId,new("Admin xác nhận hoàn vào ví"),default); }
                catch (Exception e) when (DatabaseConflicts.IsConcurrency(e)) { }
            }
            await Task.WhenAll(CompleteConcurrently(),CompleteConcurrently());db.ChangeTracker.Clear();
            await (Task)method.Invoke(controller,[data.RefundId,input,CancellationToken.None])!;db.ChangeTracker.Clear();
            Assert.Equal("COMPLETED",(await db.Refunds.SingleAsync(r=>r.Id==data.RefundId)).Status);
            Assert.Single(await db.Set<UserWalletTransaction>().Where(t=>t.ReferenceId==data.RefundId&&t.Type=="REFUND_CREDIT").ToArrayAsync());
            Assert.Equal(100000m,(await new UserWalletService(f.Repo,f.Config).GetAsync(f.Buyer.Id,default)).AvailableBalance);
            Assert.Equal(beforeStock+1,await db.ProductVariants.Where(v=>v.Id==f.Variant.Id).Select(v=>v.StockQuantity).SingleAsync());
        });
    }

    [Theory]
    [InlineData("EXPENSE")]
    [InlineData("WITHDRAW")]
    public async Task HardeningManualOutflowReversalNeedsVerifiedRecoveryBeforeSpending(string kind)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize(100000);
            var wallet=new PlatformWalletService(f.Repo);await wallet.SaveBankAsync(f.Admin.Id,new("Test Bank","123456789","TEST"),default);
            var request=await wallet.CreateRequestAsync(f.Admin.Id,new(Guid.NewGuid(),kind,100000,"Khoản tiền đã chi thực tế"),default);await wallet.ConfirmAsync(f.Admin.Id,request.Id,"HARDEN-OUT",default);db.ChangeTracker.Clear();
            var original=await db.Set<PlatformWalletEntry>().SingleAsync(e=>e.SourceId==request.Id&&e.Type==kind);
            await wallet.ReverseEntryAsync(f.Admin.Id,original.Id,"Đảo sổ để đối chiếu khoản đã chi",default);db.ChangeTracker.Clear();
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            Assert.Equal(0m,(await wallet.OverviewAsync(f.Admin.Id,today,today,default)).CashAvailable);
            await Assert.ThrowsAsync<BusinessException>(()=>wallet.CreateRequestAsync(f.Admin.Id,new(Guid.NewGuid(),"EXPENSE",1,"Không chi tiền chưa được thu hồi"),default));db.ChangeTracker.Clear();
            await wallet.RecordCashReceiptAsync(f.Admin.Id,new("MANUAL_RECOVERY",original.Id.ToString(),40000,"HARDEN-RECOVERY","STATEMENT-RECOVERY-1","Ngân hàng xác minh thu hồi một phần"),default);db.ChangeTracker.Clear();
            Assert.Equal(40000m,(await wallet.OverviewAsync(f.Admin.Id,today,today,default)).CashAvailable);
            await Assert.ThrowsAsync<BusinessException>(()=>wallet.RecordCashReceiptAsync(f.Admin.Id,new("MANUAL_RECOVERY",original.Id.ToString(),60001,"HARDEN-EXCESS","STATEMENT-RECOVERY-2","Ngân hàng xác minh khoản thu hồi tiếp"),default));
            db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>wallet.RecordCashReceiptAsync(f.Admin.Id,new("MANUAL_CORRECTION",original.Id.ToString(),1,"HARDEN-NO-EVIDENCE"),default));db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>wallet.RecordCashReceiptAsync(f.Admin.Id,new("MANUAL_CORRECTION",original.Id.ToString(),1,"HARDEN-RECOVERY","STATEMENT-DUPLICATE","Không chấp nhận trùng mã ngân hàng"),default));db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>wallet.RecordCashReceiptAsync(f.Admin.Id,new("MANUAL_CORRECTION",original.Id.ToString(),60001,"HARDEN-CROSS-KIND","STATEMENT-CROSS-KIND","Hai loại xác minh phải dùng chung giới hạn"),default));db.ChangeTracker.Clear();
            await wallet.RecordCashReceiptAsync(f.Admin.Id,new("MANUAL_CORRECTION",original.Id.ToString(),60000,"HARDEN-CORRECTION","STATEMENT-CORRECTED","Đã đối chiếu phần ghi nhầm chưa chi"),default);db.ChangeTracker.Clear();
            Assert.Equal(100000m,(await wallet.OverviewAsync(f.Admin.Id,today,today,default)).CashAvailable);
            var history = await wallet.TransactionsAsync(f.Admin.Id,today,today,1,50,"ALL","",default);
            var entry = Assert.Single(history.Items,e=>e.Id==original.Id);Assert.True(entry.IsReversed);Assert.Equal(100000m,entry.VerifiedRecovery);
        });
    }

    [Fact]
    public async Task HardeningAffiliateCostReversalDoesNotReopenUnbackedOffers()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize(10000);
            var wallet=new PlatformWalletService(f.Repo);var program=new AffiliateSponsorship { Name="Harden funding",Status="ACTIVE",Scope="ALL",Rate=.10m,Budget=10000,StartsAt=DateTimeOffset.UtcNow.AddDays(-1),EndsAt=DateTimeOffset.UtcNow.AddDays(1),CreatedAt=DateTimeOffset.UtcNow };db.Add(program);await db.SaveChangesAsync();
            await using(var tx=await f.Repo.BeginTransactionAsync(default)){await wallet.FundAffiliateAsync(f.Admin.Id,program,default);await f.Repo.SaveChangesAsync();await tx.CommitAsync();}
            var data=await f.Add("HARDEN-AFF-RECOVERY",1,"ONLINE");program=await db.Set<AffiliateSponsorship>().SingleAsync(p=>p.Id==program.Id);program.CommittedAmount=10000;await db.SaveChangesAsync();
            var commission=new AffiliateCommission { SponsorshipId=program.Id,OrderItemId=data.Item.Id,PlatformCommissionAmount=10000 };
            await AffiliateSponsorshipBudget.SettleAsync(f.Repo,commission,default);await f.Repo.SaveChangesAsync();db.ChangeTracker.Clear();await wallet.SynchronizeAsync(default);db.ChangeTracker.Clear();
            await AffiliateSponsorshipBudget.ReverseAsync(f.Repo,commission,10000,true,Guid.NewGuid(),default);await f.Repo.SaveChangesAsync();db.ChangeTracker.Clear();await wallet.SynchronizeAsync(default);db.ChangeTracker.Clear();
            Assert.Null(await AffiliateSponsorshipBudget.QuoteAsync(f.Repo,f.Product,100000,DateTimeOffset.UtcNow,default));
            var source = "affiliate-sponsor:" + await db.Set<AffiliateBudgetEntry>().Where(e=>e.Type=="REVERSAL").Select(e=>e.Reference).SingleAsync();
            await wallet.RecordCashReceiptAsync(f.Admin.Id,new("COST_RECOVERY",source,4000,"HARDEN-AFF-IN-PARTIAL"),default);
            await wallet.SynchronizeAsync(default);db.ChangeTracker.Clear();
            Assert.Null(await AffiliateSponsorshipBudget.QuoteAsync(f.Repo,f.Product,100000,DateTimeOffset.UtcNow,default));
            Assert.NotNull(await AffiliateSponsorshipBudget.QuoteAsync(f.Repo,f.Product,40000,DateTimeOffset.UtcNow,default));
            await wallet.RecordCashReceiptAsync(f.Admin.Id,new("COST_RECOVERY",source,6000,"HARDEN-AFF-IN"),default);
            await wallet.SynchronizeAsync(default);db.ChangeTracker.Clear();
            Assert.NotNull(await AffiliateSponsorshipBudget.QuoteAsync(f.Repo,f.Product,100000,DateTimeOffset.UtcNow,default));
        });
    }

    [Fact]
    public async Task HardeningLegacyVoucherFundingOnlyReservesRemainingObligation()
    {
        await SellerVerificationTests.WithDatabase(async options=>{
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize(10000);var wallet=new PlatformWalletService(f.Repo);
            var voucher=new Voucher { Code="HARDEN-LEGACY",DiscountType="FIXED",DiscountValue=1000,UsageLimit=10,PerUserLimit=10,Status="ACTIVE",StartsAt=DateTimeOffset.UtcNow.AddDays(-2),ExpiresAt=DateTimeOffset.UtcNow.AddDays(2) };db.Add(voucher);await db.SaveChangesAsync();
            for(int i=0;i<9;i++){
                var data=await f.Add("HARDEN-LEGACY-"+i,1,"ONLINE");var order=await db.Orders.SingleAsync(o=>o.Id==data.Order.Id);order.TotalAmount=99000;order.DiscountAmount=1000;
                (await db.Payments.SingleAsync(p=>p.Id==data.Payment.Id)).Amount=99000;
                var item=await db.Set<OrderItem>().SingleAsync(x=>x.Id==data.Item.Id);item.TotalPrice=99000;item.PlatformVoucherSubsidy=1000;
                (await db.Set<SellerSettlement>().SingleAsync(s=>s.Id==data.Settlement!.Id)).PlatformVoucherSubsidy=1000;
                db.Add(new VoucherUsage { VoucherId=voucher.Id,UserId=f.Buyer.Id,OrderId=data.Order.Id,Status="APPLIED",DiscountAmount=1000,CreatedAt=DateTimeOffset.UtcNow.AddDays(-1) });await db.SaveChangesAsync();db.ChangeTracker.Clear();
            }
            await wallet.FundLegacyAsync(f.Admin.Id,"VOUCHER",voucher.Id,default);db.ChangeTracker.Clear();
            var today=CommerceRules.VietnamDate(DateTimeOffset.UtcNow);var overview=await wallet.OverviewAsync(f.Admin.Id,today,today,default);
            Assert.Equal(1000m,overview.Held);Assert.Equal(0m,overview.CashAvailable);
        });
    }

    private static ControllerContext HardeningControllerContext(Guid actor)=>new() { HttpContext=new DefaultHttpContext { User=new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub",actor.ToString())],"fixture")) } };
}

public class HardeningAuthProxy:DispatchProxy
{
    public Guid UserId{get;set;}
    protected override object? Invoke(MethodInfo? method,object?[]? args)=>method?.Name=="GetUserIdAsync"?Task.FromResult(UserId):throw new NotSupportedException(method?.Name);
}
