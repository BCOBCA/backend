using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task BuyerReturnRequiresAtLeastOneUploadedImageOrVideo()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db);
            await f.Initialize();
            var data = await f.Add("RETURN-V2-NO-PROOF", 0, "ONLINE");

            await Assert.ThrowsAsync<BusinessException>(() => f.Cases.RequestAsync(
                f.Buyer.Id, data.Order.Id, "return-v2-no-proof",
                new("Sản phẩm nhận được bị hỏng", "RETURN_REFUND", [], []), default));

            Assert.Empty(await db.Refunds.AsNoTracking().Where(r => r.PaymentId == data.Payment.Id).ToArrayAsync());
        });
    }

    [Fact]
    public async Task BuyerCannotReuseEvidenceUploadedByAnotherAccount()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db);
            await f.Initialize();
            var data = await f.Add("RETURN-V2-FOREIGN-PROOF", 0, "ONLINE");
            var foreignProof = await ReturnV2ProofAsync(db, f.Owner.Id);

            await Assert.ThrowsAsync<BusinessException>(() => f.Cases.RequestAsync(
                f.Buyer.Id, data.Order.Id, "return-v2-foreign-proof",
                new("Sản phẩm nhận được bị hỏng", "RETURN_REFUND", [], [foreignProof]), default));

            Assert.Empty(await db.Refunds.AsNoTracking().Where(r => r.PaymentId == data.Payment.Id).ToArrayAsync());
        });
    }

    [Fact]
    public async Task OwnedBuyerEvidenceCreatesReturnAndSellerCanEscalateItsRefusalToAdmin()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db);
            await f.Initialize();
            var data = await f.Add("RETURN-V2-SELLER-COMPLAINT", 0, "ONLINE");
            var buyerProof = await ReturnV2ProofAsync(db, f.BuyerAccount.Id);
            var sellerProof = await ReturnV2ProofAsync(db, f.Owner.Id);
            var refundId = await f.Cases.RequestAsync(
                f.Buyer.Id, data.Order.Id, "return-v2-seller-complaint",
                new("Sản phẩm nhận được bị hỏng", "RETURN_REFUND", [], [buyerProof]), default);
            db.ChangeTracker.Clear();
            Assert.Equal("WAITING_SHOP", (await db.Refunds.AsNoTracking().SingleAsync(r => r.Id == refundId)).ReturnStage);

            await f.Cases.DecideAsync(f.Owner.Id, f.Shop.Id, refundId,
                new("REJECT", "Shop không đồng ý với tình trạng được mô tả", [sellerProof]), default);
            var complaintId = await f.Cases.ShopComplainAsync(f.Owner.Id, f.Shop.Id, refundId,
                new ComplaintInput(refundId, "Shop đề nghị admin xem xét bằng chứng hai bên", [sellerProof]), default);
            db.ChangeTracker.Clear();

            var complaint = await db.Set<OrderComplaint>().AsNoTracking().SingleAsync(c => c.Id == complaintId);
            Assert.Equal(data.Order.Id, complaint.OrderId);
            Assert.Equal(refundId, complaint.RefundId);
            Assert.Equal(f.Buyer.Id, complaint.UserId);
            Assert.Equal(f.Owner.Id, complaint.InitiatorAccountId);
            Assert.Equal("SHOP", complaint.InitiatorSide);
            Assert.Contains(await db.Set<Notification>().AsNoTracking().ToArrayAsync(),
                n => n.RecipientAccountId == f.Admin.Id &&
                     (n.TargetId == complaintId || n.TargetId == data.Order.Id || n.TargetId == refundId));
        });
    }

    [Fact]
    public async Task AdminAcceptReturnRequiresSellerConfirmationBeforeBuyerCanRecordReturnShipment()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db);
            await f.Initialize();
            var data = await f.Add("RETURN-V2-CONFIRM", 0, "ONLINE");
            var refund = ReturnV2EscalatedRefund(data.Payment.Id);
            db.Add(refund);
            db.Add(new RefundLine { RefundId = refund.Id, OrderItemId = data.Item.Id, Quantity = 1, Amount = 100000 });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            await f.Cases.AdminDecisionAsync(f.Admin.Id, refund.Id,
                new("ACCEPT_RETURN", "Bằng chứng của khách phù hợp, yêu cầu shop xác nhận hoàn", [],
                    new("SHOP_FAULT", "RETURN-V2-ADMIN-PROOF")), default);
            db.ChangeTracker.Clear();
            var waiting = await db.Refunds.AsNoTracking().SingleAsync(r => r.Id == refund.Id);
            Assert.Equal("PENDING", waiting.Status);
            Assert.Equal("WAITING_SHOP_CONFIRM", waiting.ReturnStage);
            var conclusion = await f.Ledger.ShippingConclusionAsync(f.Admin.Id, "REFUND", refund.Id, default);
            Assert.NotNull(conclusion);
            Assert.Equal("SHOP_FAULT", conclusion.Cause);
            Assert.Equal("RETURN-V2-ADMIN-PROOF", conclusion.EvidenceReference);
            await Assert.ThrowsAsync<BusinessException>(() => f.Cases.ShipmentAsync(f.Buyer.Id, refund.Id,
                new("GHN", "RETURN-V2-BEFORE-CONFIRM", "Khách gửi hàng hoàn về shop"), default));
            db.ChangeTracker.Clear();

            await f.Cases.ConfirmReturnAsync(f.Owner.Id, f.Shop.Id, refund.Id,
                "Shop xác nhận thực hiện quyết định của admin", default);
            db.ChangeTracker.Clear();
            var confirmed = await db.Refunds.AsNoTracking().SingleAsync(r => r.Id == refund.Id);
            Assert.Equal("PENDING", confirmed.Status);
            Assert.Equal("WAITING_RETURN", confirmed.ReturnStage);
            Assert.Contains(await db.Set<AfterSalesEvent>().AsNoTracking().Where(e => e.RefundId == refund.Id).ToArrayAsync(),
                e => e.ActorAccountId == f.Owner.Id);
        });
    }

    [Fact]
    public async Task AdminRejectReturnReleasesSellerHoldExactlyOnceAndNotifiesBothParties()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db);
            await f.Initialize();
            var data = await f.Add("RETURN-V2-REJECT", 8, "ONLINE");
            Assert.True(await f.Ledger.SettleOneAsync(default));
            db.ChangeTracker.Clear();
            var refund = ReturnV2EscalatedRefund(data.Payment.Id);
            await using (var tx = await f.Repo.BeginTransactionAsync(default))
            {
                db.Add(refund);
                await f.Repo.SaveChangesAsync(default);
                await MarketplaceLedger.CoordinateAsync(f.Repo, f.Shop.Id, default);
                MarketplaceLedger.Post(f.Repo, f.Shop.Id, "RETURN_HOLD", -95000,
                    $"return-hold:{refund.Id}:{data.Settlement!.Id}", "Tạm giữ để admin xét yêu cầu hoàn",
                    data.Order.Id, actor: f.BuyerAccount.Id, sourceId: refund.Id);
                await f.Repo.SaveChangesAsync(default);
                await tx.CommitAsync(default);
            }
            db.ChangeTracker.Clear();
            Assert.Equal(95000m, await MarketplaceLedger.ReturnHoldAsync(f.Repo, f.Shop.Id, default));
            var decisionAt = DateTimeOffset.UtcNow;

            await f.Cases.AdminDecisionAsync(f.Admin.Id, refund.Id,
                new("REJECT", "Bằng chứng không chứng minh lỗi hàng của shop", []), default);
            db.ChangeTracker.Clear();

            var rejected = await db.Refunds.AsNoTracking().SingleAsync(r => r.Id == refund.Id);
            Assert.Equal("REJECTED", rejected.Status);
            Assert.Equal("REJECTED", rejected.ReturnStage);
            Assert.NotNull(rejected.ClosedAt);
            Assert.Equal(0m, await MarketplaceLedger.ReturnHoldAsync(f.Repo, f.Shop.Id, default));
            Assert.Equal(95000m, await MarketplaceLedger.NetAsync(f.Repo, f.Shop.Id, default));
            Assert.Single(await db.Set<ShopLedgerEntry>().AsNoTracking()
                .Where(e => e.SourceId == refund.Id && e.Type == "RETURN_RELEASE").ToArrayAsync());
            var notifications = await db.Set<Notification>().AsNoTracking()
                .Where(n => n.CreatedAt >= decisionAt && (n.TargetId == data.Order.Id || n.TargetId == refund.Id))
                .ToArrayAsync();
            Assert.Contains(notifications, n => n.RecipientAccountId == f.BuyerAccount.Id);
            Assert.Contains(notifications, n => n.RecipientAccountId == f.Owner.Id);
            Assert.Equal("PAID", (await db.Payments.AsNoTracking().SingleAsync(p => p.Id == data.Payment.Id)).Status);
        });
    }

    private static async Task<string> ReturnV2ProofAsync(ApplicationDbContext db, Guid uploader)
    {
        var id = Guid.NewGuid();
        var url = $"https://res.cloudinary.com/fixture/image/upload/return-proof-{id:N}.jpg";
        db.Add(new AfterSalesAttachment
        {
            Id = id,
            UploaderAccountId = uploader,
            Url = url,
            MediaType = "image/jpeg",
            FileName = "return-proof.jpg",
            SizeBytes = 1024,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return url;
    }

    private static Refund ReturnV2EscalatedRefund(Guid paymentId) => new()
    {
        PaymentId = paymentId,
        Amount = 100000,
        Status = "PENDING",
        ReturnStage = "ESCALATED",
        Mode = "RETURN_REFUND",
        Reason = "Yêu cầu đang chờ admin xem xét bằng chứng",
        IdempotencyKey = "return-v2-" + Guid.NewGuid().ToString("N"),
        CreatedAt = DateTimeOffset.UtcNow
    };
}
