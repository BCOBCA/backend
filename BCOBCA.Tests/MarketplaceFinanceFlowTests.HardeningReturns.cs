using BCOBCA.BLL.Common;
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
    [Theory]
    [InlineData("ONLINE_REFUND_PROCESSING")]
    [InlineData("ONLINE_REFUND_UNKNOWN")]
    [InlineData("ONLINE_REFUND_SUCCEEDED")]
    public async Task HardeningRestockDecisionCannotChangeDuringGatewayExecution(string state)
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var data=await ReturnShipmentV2CaseAsync(db,f,"HARDEN-EXECUTION-STOCK");
            var refund=await db.Refunds.SingleAsync(r=>r.Id==data.RefundId);refund.Status="APPROVED";refund.ReturnStage="APPROVED_REFUND";refund.ReturnReceivedAt=DateTimeOffset.UtcNow;
            db.Add(new AuditLog { EntityType="Refund",EntityId=refund.Id,Action=state,AccountId=f.Admin.Id,Details="Synthetic gateway execution" });
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(()=>f.Refunds.SetRefundStatusAsync(f.Admin.Id,data.RefundId,new("APPROVED","",true,"Không thay đổi lựa chọn giữa lúc thực hiện tiền"),default));db.ChangeTracker.Clear();
            Assert.False(await db.Refunds.Where(r=>r.Id==data.RefundId).Select(r=>r.RestockReturnedItems).SingleAsync());
        });
    }

    [Theory]
    [InlineData("cancel",true)]
    [InlineData("delivered",false)]
    public async Task HardeningPendingRejectionReleasesMoneyOnlyAfterVerifiedCarrierCancellation(string carrierStatus,bool released)
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var data = await ReturnShipmentV2CaseAsync(db,f,"HARDEN-CANCEL-RELEASE");
            var id = await f.Cases.CreateReturnShipmentAsync(f.Owner.Id,f.Shop.Id,data.RefundId,default);
            var shipment = await db.Set<ReturnShipment>().SingleAsync(s=>s.Id==id);shipment.TrackingCode="CANCEL-VERIFY";shipment.CreationAttempts=1;shipment.Status="ready_to_pick";
            db.Add(new ShopLedgerEntry { StoreId=f.Shop.Id,OrderId=data.OrderId,Type="RETURN_HOLD",Amount=-100000,SourceId=data.RefundId,Reference="hardening-return-hold",Reason="Giữ tiền hồ sơ cần đối soát" });
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await f.Cases.AdminDecisionAsync(f.Admin.Id,data.RefundId,new("REJECT","Admin kết luận không chấp nhận, chờ xác minh hủy",[]),default);db.ChangeTracker.Clear();
            Assert.Equal("CANCEL_PENDING",await db.Refunds.Where(r=>r.Id==data.RefundId).Select(r=>r.ReturnStage).SingleAsync());
            Assert.Equal(100000m,await MarketplaceLedger.ReturnHoldAsync(f.Repo,f.Shop.Id,default));
            using var http=new HttpClient(new ReturnShipmentV2Handler(_=>ReturnShipmentV2Response(new { order_code="CANCEL-VERIFY",shop_id=123,status=carrierStatus,cod_amount=0,updated_date=DateTimeOffset.UtcNow })));
            await new ReturnShipmentService(f.Repo,new GhnQuoteClient(http,f.Config),f.Ledger).ProcessOneAsync(default);db.ChangeTracker.Clear();
            var refund=await db.Refunds.SingleAsync(r=>r.Id==data.RefundId);
            Assert.Equal(released?"REJECTED":"PENDING",refund.Status);Assert.Equal(released?"REJECTED":"ESCALATED",refund.ReturnStage);
            Assert.Equal(released?0m:100000m,await MarketplaceLedger.ReturnHoldAsync(f.Repo,f.Shop.Id,default));
            Assert.Equal(released?1:0,await db.Set<ShopLedgerEntry>().CountAsync(e=>e.Type=="RETURN_RELEASE"&&e.SourceId==data.RefundId));
        });
    }

    [Fact]
    public async Task HardeningStaleCarrierStateCannotMoveReturnBackToWaitingPickup()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db=new ApplicationDbContext(options);var f=new Fixture(db);await f.Initialize();
            var data=await ReturnShipmentV2CaseAsync(db,f,"HARDEN-STALE");
            var id=await f.Cases.CreateReturnShipmentAsync(f.Owner.Id,f.Shop.Id,data.RefundId,default);
            var shipment=await db.Set<ReturnShipment>().SingleAsync(s=>s.Id==id);shipment.TrackingCode="STALE-RET";shipment.Status="transporting";shipment.ProviderUpdatedAt=DateTimeOffset.UtcNow;
            var refund=await db.Refunds.SingleAsync(r=>r.Id==data.RefundId);refund.ReturnStage="IN_TRANSIT";refund.StageDueAt=null;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            using var http=new HttpClient(new ReturnShipmentV2Handler(_=>ReturnShipmentV2Response(new { order_code="STALE-RET",shop_id=123,status="ready_to_pick",cod_amount=0,updated_date=DateTimeOffset.UtcNow.AddDays(-1) })));
            await new ReturnShipmentService(f.Repo,new GhnQuoteClient(http,f.Config),f.Ledger).ProcessOneAsync(default);db.ChangeTracker.Clear();
            Assert.Equal("transporting",await db.Set<ReturnShipment>().Where(s=>s.Id==id).Select(s=>s.Status).SingleAsync());
            Assert.Equal("IN_TRANSIT",await db.Refunds.Where(r=>r.Id==data.RefundId).Select(r=>r.ReturnStage).SingleAsync());
        });
    }

    [Fact]
    public async Task HardeningMigrationBackfillsReliableDeadlineAndQuarantinesUnknownLegacyFailure()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var reliable = await ReturnShipmentV2CaseAsync(db,f,"HARDEN-MIGRATION-RECEIVED");
            var unknown = await ReturnShipmentV2CaseAsync(db,f,"HARDEN-MIGRATION-UNKNOWN");
            var queued = await ReturnShipmentV2CaseAsync(db,f,"HARDEN-MIGRATION-QUEUE");
            var shipmentId = await f.Cases.CreateReturnShipmentAsync(f.Owner.Id,f.Shop.Id,queued.RefundId,default);
            db.ChangeTracker.Clear();
            var received = await db.Refunds.SingleAsync(r=>r.Id==reliable.RefundId);
            received.ReturnStage="INSPECTING";received.ReturnReceivedAt=DateTimeOffset.UtcNow.AddMinutes(-30);received.ShopResponseDueAt=DateTimeOffset.UtcNow.AddDays(-2);
            var missing = await db.Refunds.SingleAsync(r=>r.Id==unknown.RefundId);missing.ReturnStage="RECEIVED";
            var shipment = await db.Set<ReturnShipment>().SingleAsync(s=>s.Id==shipmentId);shipment.Status="FAILED";shipment.TrackingCode="LEGACY-UNKNOWN";
            await db.SaveChangesAsync();var actualReceived=received.ReturnReceivedAt!.Value;db.ChangeTracker.Clear();
            var migrator=db.GetService<IMigrator>();await migrator.MigrateAsync("20261212070328_WalletReturnsV2");await migrator.MigrateAsync();
            var migrated=await db.Refunds.AsNoTracking().SingleAsync(r=>r.Id==reliable.RefundId);
            var hours=await db.Set<MarketplaceFinanceConfiguration>().Select(c=>c.ShopResponseHours).SingleAsync();
            Assert.InRange((migrated.StageDueAt!.Value-actualReceived.AddHours(hours)).TotalMilliseconds,-1,1);
            Assert.Equal("ESCALATED",(await db.Refunds.AsNoTracking().SingleAsync(r=>r.Id==unknown.RefundId)).ReturnStage);
            Assert.Equal("ESCALATED",(await db.Refunds.AsNoTracking().SingleAsync(r=>r.Id==queued.RefundId)).ReturnStage);
            var legacy=await db.Set<ReturnShipment>().AsNoTracking().SingleAsync(s=>s.Id==shipmentId);
            Assert.Equal("RECONCILE_REQUIRED",legacy.Status);Assert.Equal(1,legacy.AttemptNumber);Assert.NotNull(legacy.NextAttemptAt);
            await Assert.ThrowsAsync<BusinessException>(()=>f.Cases.CreateReturnShipmentAsync(f.Owner.Id,f.Shop.Id,queued.RefundId,default));
        });
    }

    [Fact]
    public async Task HardeningCancelledReturnStillRecordsVerifiedCarrierInvoiceOnce()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var data = await ReturnShipmentV2CaseAsync(db,f,"HARDEN-CANCEL-FEE");
            var id = await f.Cases.CreateReturnShipmentAsync(f.Owner.Id,f.Shop.Id,data.RefundId,default);
            var shipment = await db.Set<ReturnShipment>().SingleAsync(s => s.Id == id);
            shipment.Status = "CANCELLED";shipment.TrackingCode = "VERIFIED-CANCEL-FEE";shipment.NextAttemptAt = null;
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            using var http = new HttpClient(new ReturnShipmentV2Handler(_ => ReturnShipmentV2Response(new { order_code = "VERIFIED-CANCEL-FEE",detail = new Dictionary<string,int> { ["main_service"] = 10000,["return"] = 5000,["total"] = 15000 } })));
            var worker = new ReturnShipmentService(f.Repo,new GhnQuoteClient(http,f.Config),f.Ledger);
            Assert.True(await worker.SyncOneFeeAsync(default));db.ChangeTracker.Clear();
            Assert.False(await worker.SyncOneFeeAsync(default));
            var fee = await db.Set<ShippingCharge>().SingleAsync(c => c.Reference == "return-waybill:" + id);
            Assert.Equal(15000m,fee.ActualAmount);Assert.Equal("UNASSIGNED",fee.Payer);
            Assert.Null((await db.Refunds.SingleAsync(r => r.Id == data.RefundId)).ReturnReceivedAt);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HardeningAdminDecisionDuringCarrierCallIsObservedBeforeWorkerWrites(bool reject)
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var data = await ReturnShipmentV2CaseAsync(db,f,"HARDEN-INFLIGHT");
            var id = await f.Cases.CreateReturnShipmentAsync(f.Owner.Id,f.Shop.Id,data.RefundId,default);
            var calls = 0;
            using var http = new HttpClient(new HardeningAsyncCarrierHandler(async _ =>
            {
                calls++;
                await using var adminDb = new ApplicationDbContext(options);var admin = new Fixture(adminDb);
                await admin.Cases.AdminDecisionAsync(f.Admin.Id,data.RefundId,new(reject ? "REJECT" : "REQUEST_EVIDENCE","Admin xét hồ sơ trong lúc GHN đang xử lý",[]),default);
                return ReturnShipmentV2Response(new { order_code = "INFLIGHT-RET" });
            }));
            await new ReturnShipmentService(f.Repo,new GhnQuoteClient(http,f.Config),f.Ledger).ProcessOneAsync(default);
            db.ChangeTracker.Clear();
            var refund = await db.Refunds.SingleAsync(r => r.Id == data.RefundId);
            Assert.Equal(reject ? "CANCEL_PENDING" : "ESCALATED",refund.ReturnStage);
            Assert.Equal("PENDING",refund.Status);Assert.Equal(1,calls);
            var shipment = await db.Set<ReturnShipment>().SingleAsync(s => s.Id == id);
            Assert.Equal("INFLIGHT-RET",shipment.TrackingCode);
            if (reject) Assert.Equal("CANCEL_REQUESTED",shipment.Status);
        });
    }

    [Fact]
    public async Task HardeningVerifiedCancelledWaybillCanBeReplacedWithoutDeletingHistory()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var data = await ReturnShipmentV2CaseAsync(db,f,"HARDEN-REPLACE");
            var oldId = await f.Cases.CreateReturnShipmentAsync(f.Owner.Id,f.Shop.Id,data.RefundId,default);
            var old = await db.Set<ReturnShipment>().SingleAsync(s => s.Id == oldId);
            old.Status = "CANCELLED";old.TrackingCode = "CANCELLED-OLD";
            var refund = await db.Refunds.SingleAsync(r => r.Id == data.RefundId);refund.ReturnStage = "ESCALATED";
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await f.Cases.AdminDecisionAsync(f.Admin.Id,data.RefundId,new("ACCEPT_RETURN","Cho phép tạo lại sau khi GHN xác minh hủy",[]),default);
            await f.Cases.ConfirmReturnAsync(f.Owner.Id,f.Shop.Id,data.RefundId,"Xác nhận chuẩn bị vận đơn hoàn thay thế",default);
            var newId = await f.Cases.CreateReturnShipmentAsync(f.Owner.Id,f.Shop.Id,data.RefundId,default);
            Assert.NotEqual(oldId,newId);db.ChangeTracker.Clear();
            var history = await db.Set<ReturnShipment>().OrderBy(s => s.AttemptNumber).ToArrayAsync();
            Assert.Equal(2,history.Length);Assert.Equal("CANCELLED-OLD",history[0].TrackingCode);
            Assert.Equal(2,history[1].AttemptNumber);Assert.NotEqual(history[0].ClientReference,history[1].ClientReference);
            Assert.Equal(newId,await f.Cases.CreateReturnShipmentAsync(f.Owner.Id,f.Shop.Id,data.RefundId,default));
        });
    }

    private sealed class HardeningAsyncCarrierHandler(Func<HttpRequestMessage,Task<HttpResponseMessage>> respond):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct) => respond(request);
    }

    [Fact]
    public async Task HardeningCarrierDeliveryCannotOverrideAdminEvidenceReviewOrLetSellerApprove()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var data = await ReturnShipmentV2CaseAsync(db, f, "HARDEN-EVIDENCE");
            var id = await f.Cases.CreateReturnShipmentAsync(f.Owner.Id, f.Shop.Id, data.RefundId, default);
            var requests = 0;
            using var http = new HttpClient(new ReturnShipmentV2Handler(_ => ++requests == 1
                ? ReturnShipmentV2Response(new { order_code = "HARDEN-EVIDENCE-RET" })
                : ReturnShipmentV2Response(new { order_code = "HARDEN-EVIDENCE-RET", shop_id = 123, status = "delivered", cod_amount = 0, updated_date = DateTimeOffset.UtcNow })));
            var worker = new ReturnShipmentService(f.Repo, new GhnQuoteClient(http, f.Config), f.Ledger);
            await worker.ProcessOneAsync(default); db.ChangeTracker.Clear();
            await f.Cases.AdminDecisionAsync(f.Admin.Id, data.RefundId,
                new("REQUEST_EVIDENCE", "Admin yêu cầu kiểm tra thêm bằng chứng hai bên", []), default);
            await HardeningShipmentDueAsync(db, id);
            await worker.ProcessOneAsync(default); db.ChangeTracker.Clear();

            var refund = await db.Refunds.AsNoTracking().SingleAsync(r => r.Id == data.RefundId);
            Assert.Equal("ESCALATED", refund.ReturnStage);
            Assert.NotNull(refund.ReturnReceivedAt);
            Assert.Equal("DELIVERED", (await db.Set<ReturnShipment>().AsNoTracking().SingleAsync(s => s.Id == id)).Status);
            await Assert.ThrowsAsync<BusinessException>(() => f.Cases.InspectAsync(f.Owner.Id, f.Shop.Id, data.RefundId,
                new("ACCEPT", "Shop không được tự duyệt khi admin còn xem xét"), default));
        });
    }

    [Fact]
    public async Task HardeningNewReturnDeliveryGetsInspectionDeadlineInsteadOfExpiredInitialResponseDeadline()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var data = await ReturnShipmentV2CaseAsync(db, f, "HARDEN-DEADLINE");
            (await db.Refunds.SingleAsync(r => r.Id == data.RefundId)).ShopResponseDueAt = DateTimeOffset.UtcNow.AddDays(-2);
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var id = await f.Cases.CreateReturnShipmentAsync(f.Owner.Id, f.Shop.Id, data.RefundId, default);
            var requests = 0;
            using var http = new HttpClient(new ReturnShipmentV2Handler(_ => ++requests == 1
                ? ReturnShipmentV2Response(new { order_code = "HARDEN-DEADLINE-RET" })
                : ReturnShipmentV2Response(new { order_code = "HARDEN-DEADLINE-RET", shop_id = 123, status = "delivered", cod_amount = 0, updated_date = DateTimeOffset.UtcNow })));
            var worker = new ReturnShipmentService(f.Repo, new GhnQuoteClient(http, f.Config), f.Ledger);
            await worker.ProcessOneAsync(default); await HardeningShipmentDueAsync(db, id);
            await worker.ProcessOneAsync(default); db.ChangeTracker.Clear();
            Assert.False(await f.Cases.EscalateOneAsync(default));
            var refund = await db.Refunds.AsNoTracking().SingleAsync(r => r.Id == data.RefundId);
            Assert.Equal("RECEIVED", refund.ReturnStage);
            var dueProperty = typeof(Refund).GetProperty("StageDueAt");
            Assert.NotNull(dueProperty);
            Assert.True((DateTimeOffset?)dueProperty.GetValue(refund) > DateTimeOffset.UtcNow);
        });
    }

    [Fact]
    public async Task HardeningTemporaryCarrierDeliveryFailureContinuesPollingUntilDelivered()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var data = await ReturnShipmentV2CaseAsync(db, f, "HARDEN-REDELIVER");
            var id = await f.Cases.CreateReturnShipmentAsync(f.Owner.Id, f.Shop.Id, data.RefundId, default);
            var requests = 0; var carrierStatus = "delivery_fail";
            using var http = new HttpClient(new ReturnShipmentV2Handler(_ => ++requests == 1
                ? ReturnShipmentV2Response(new { order_code = "HARDEN-REDELIVER-RET" })
                : ReturnShipmentV2Response(new { order_code = "HARDEN-REDELIVER-RET", shop_id = 123, status = carrierStatus, cod_amount = 0, updated_date = DateTimeOffset.UtcNow })));
            var worker = new ReturnShipmentService(f.Repo, new GhnQuoteClient(http, f.Config), f.Ledger);
            await worker.ProcessOneAsync(default); await HardeningShipmentDueAsync(db, id);
            await worker.ProcessOneAsync(default); db.ChangeTracker.Clear();
            carrierStatus = "delivered"; await HardeningShipmentDueAsync(db, id);
            Assert.True(await worker.ProcessOneAsync(default)); db.ChangeTracker.Clear();
            Assert.Equal("DELIVERED", (await db.Set<ReturnShipment>().AsNoTracking().SingleAsync(s => s.Id == id)).Status);
            Assert.Equal(1, await db.Set<ReturnShipment>().CountAsync(s => s.RefundId == data.RefundId));
        });
    }

    [Fact]
    public async Task HardeningRejectedCaseDoesNotCreateAQueuedExternalReturnWaybill()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var data = await ReturnShipmentV2CaseAsync(db, f, "HARDEN-CLOSED-QUEUE");
            await f.Cases.CreateReturnShipmentAsync(f.Owner.Id, f.Shop.Id, data.RefundId, default);
            await f.Cases.AdminDecisionAsync(f.Admin.Id, data.RefundId,
                new("REJECT", "Admin đã bác yêu cầu trước khi shop gửi vận đơn", []), default);
            db.ChangeTracker.Clear(); var calls = 0;
            using var http = new HttpClient(new ReturnShipmentV2Handler(_ =>
            {
                calls++; return ReturnShipmentV2Response(new { order_code = "SHOULD-NOT-BE-CREATED" });
            }));
            await new ReturnShipmentService(f.Repo, new GhnQuoteClient(http, f.Config), f.Ledger).ProcessOneAsync(default);
            Assert.Equal(0, calls);
            Assert.Equal("REJECTED", (await db.Refunds.AsNoTracking().SingleAsync(r => r.Id == data.RefundId)).Status);
        });
    }

    [Fact]
    public async Task HardeningFinancialApprovalPreservesSelectedRestockDecision()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var data = await ReturnShipmentV2CaseAsync(db, f, "HARDEN-RESTOCK");
            var refund = await db.Refunds.SingleAsync(r => r.Id == data.RefundId);
            refund.ReturnReceivedAt = DateTimeOffset.UtcNow; refund.ReturnStage = "INSPECTING";
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            await f.Refunds.SetRefundStatusAsync(f.Admin.Id, data.RefundId,
                new("APPROVED", "", true, "Admin xác nhận nhập lại kho sản phẩm đã nhận"), default);
            db.ChangeTracker.Clear();
            Assert.True((await db.Refunds.AsNoTracking().SingleAsync(r => r.Id == data.RefundId)).RestockReturnedItems);
        });
    }

    private static async Task HardeningShipmentDueAsync(ApplicationDbContext db, Guid id)
    {
        await db.Set<ReturnShipment>().Where(s => s.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.NextAttemptAt, DateTimeOffset.UtcNow.AddSeconds(-1)));
        db.ChangeTracker.Clear();
    }
}
