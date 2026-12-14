using System.Net;
using System.Text.Json;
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
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task CommerceShippingAuditDeliveredFeeChangesPreserveInvoiceHistoryAndAdminLiability(bool polling, bool adminDecision)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var data = await f.Add("AUDIT-FEE-UPDATE", 1, "MOMO", earnings: false);
            var order = await db.Orders.SingleAsync();order.ShippingFee = 30000;order.TotalAmount = 130000;
            (await db.Payments.SingleAsync()).Amount = 130000;
            var charge = new ShippingCharge { ShipmentId = data.Shipment.Id, StoreId = f.Shop.Id, EstimatedAmount = 30000, Reference = "estimate:" + data.Shipment.Id };
            db.Add(charge);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var amount = 30000;
            using var http = new HttpClient(new ReturnShipmentV2Handler(request => ReturnShipmentV2Response(
                request.RequestUri!.AbsolutePath.EndsWith("/soc", StringComparison.Ordinal)
                    ? new { order_code = "AUDIT-FEE-UPDATE", detail = new { main_service = amount, total = amount } }
                    : (object)new { order_code = "AUDIT-FEE-UPDATE", shop_id = 123, status = "delivered", cod_amount = 0, updated_date = data.Order.DeliveredAt })));
            var service = new GhnFulfillmentService(f.Repo, new GhnQuoteClient(http, f.Config), TestOrders.Create(f.Repo, f.Config, f.Finance), f.Ledger);
            Assert.True(await service.SyncOneDeliveredFeeAsync(default));db.ChangeTracker.Clear();
            var original = await db.Set<ShippingChargeEvent>().SingleAsync(e => e.Kind == "INVOICE");
            if (adminDecision) {
                await f.Ledger.DecideShippingLiabilityAsync(f.Admin.Id, charge.Id,
                    new ShippingLiabilityInput(Guid.NewGuid(), "UNDETERMINED", "admin-review", "Chờ xác minh trách nhiệm phí vận chuyển", PreviousEventId: original.Id), default);
                db.ChangeTracker.Clear();
            }
            amount = 40000;
            if (polling) {
                await db.Shipments.Where(s => s.Id == data.Shipment.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.NextAttemptAt, DateTimeOffset.UtcNow.AddMinutes(-1)));
                db.ChangeTracker.Clear();Assert.True(await service.SyncOneDeliveredFeeAsync(default));
            } else await service.CallbackAsync(new(123, "AUDIT-FEE-UPDATE", "AUDIT-FEE-UPDATE", "update_fee", "delivered", DateTimeOffset.UtcNow), default);
            db.ChangeTracker.Clear();
            await service.CallbackAsync(new(123, "AUDIT-FEE-UPDATE", "AUDIT-FEE-UPDATE", "update_fee", "delivered", DateTimeOffset.UtcNow), default);db.ChangeTracker.Clear();
            var fee = await ShippingChargeRules.Fees(f.Repo).SingleAsync();
            Assert.Equal(40000, fee.Amount);Assert.Equal(adminDecision ? 40000 : 10000, fee.UnassignedCost);
            var invoices = await db.Set<ShippingChargeEvent>().Where(e => e.Kind == "INVOICE").ToArrayAsync();
            Assert.Equal(2, invoices.Length);Assert.Contains(invoices, e => e.Id == original.Id && e.Amount == 30000 && e.OccurredAt == original.OccurredAt);
            Assert.Contains(invoices, e => e.Id != original.Id && e.Amount == 10000 && CommerceRules.VietnamDate(e.OccurredAt) == CommerceRules.VietnamDate(DateTimeOffset.UtcNow));
            amount = 25000;
            await service.CallbackAsync(new(123, "AUDIT-FEE-UPDATE", "AUDIT-FEE-UPDATE", "update_fee", "delivered", DateTimeOffset.UtcNow), default);db.ChangeTracker.Clear();
            Assert.Equal(25000, (await ShippingChargeRules.Fees(f.Repo).SingleAsync()).Amount);
            Assert.Equal(25000, await db.Set<ShippingChargeEvent>().Where(e => e.Kind == "INVOICE").SumAsync(e => e.Amount));
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CommerceShippingAuditPendingContributionStillRechecksInvoiceAndAllocatesImmediatelyWhenCleared(bool disputed)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var data = await f.Add("AUDIT-FEE-PENDING", 1, "MOMO", paid: disputed, earnings: false);
            var order = await db.Orders.SingleAsync();order.ShippingFee = 30000;order.TotalAmount = 130000;
            (await db.Payments.SingleAsync()).Amount = 130000;
            db.Add(new ShippingCharge { ShipmentId = data.Shipment.Id, StoreId = f.Shop.Id, EstimatedAmount = 30000, Reference = "estimate:" + data.Shipment.Id });
            if (disputed) db.Add(new Refund { PaymentId = data.Payment.Id, Amount = 10000, Mode = "REFUND_ONLY", Status = "PENDING", Reason = "Đang xác minh hậu mãi", IdempotencyKey = "audit-fee-pending" });
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var amount = 30000;
            using var http = new HttpClient(new ReturnShipmentV2Handler(request => ReturnShipmentV2Response(
                request.RequestUri!.AbsolutePath.EndsWith("/soc", StringComparison.Ordinal)
                    ? new { order_code = "AUDIT-FEE-PENDING", detail = new { main_service = amount, total = amount } }
                    : (object)new { order_code = "AUDIT-FEE-PENDING", shop_id = 123, status = "delivered", cod_amount = 0, updated_date = data.Order.DeliveredAt })));
            var service = new GhnFulfillmentService(f.Repo, new GhnQuoteClient(http, f.Config), TestOrders.Create(f.Repo, f.Config, f.Finance), f.Ledger);
            Assert.True(await service.SyncOneDeliveredFeeAsync(default));db.ChangeTracker.Clear();
            Assert.Equal(30000, (await ShippingChargeRules.Fees(f.Repo).SingleAsync()).UnassignedCost);
            Assert.True(await db.Shipments.Where(s => s.Id == data.Shipment.Id).Select(s => s.NextAttemptAt > DateTimeOffset.UtcNow).SingleAsync());
            amount = 40000; // No update_fee callback: the worker must still discover this invoice change.
            await db.Shipments.Where(s => s.Id == data.Shipment.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.NextAttemptAt, DateTimeOffset.UtcNow.AddMinutes(-1)));
            db.ChangeTracker.Clear();Assert.True(await service.SyncOneDeliveredFeeAsync(default));db.ChangeTracker.Clear();
            Assert.Equal(40000, (await ShippingChargeRules.Fees(f.Repo).SingleAsync()).Amount);
            Assert.Equal(40000, (await ShippingChargeRules.Fees(f.Repo).SingleAsync()).UnassignedCost);
            if (disputed) {
                var refund = await db.Refunds.SingleAsync();refund.Status = "REJECTED";refund.ClosedAt = DateTimeOffset.UtcNow;
            } else {
                var payment = await db.Payments.SingleAsync();payment.Status = "PAID";payment.PaidAt = DateTimeOffset.UtcNow;
                (await db.Orders.SingleAsync()).PaymentStatus = "PAID";
            }
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Assert.True(await service.SyncOneDeliveredFeeAsync(default));db.ChangeTracker.Clear();
            var fee = await ShippingChargeRules.Fees(f.Repo).SingleAsync();
            Assert.Equal(30000, fee.CustomerCost);Assert.Equal(10000, fee.UnassignedCost);
            Assert.False(await service.SyncOneDeliveredFeeAsync(default));
            Assert.Equal(2, await db.Set<ShippingChargeEvent>().CountAsync(e => e.Kind == "INVOICE"));
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CommerceShippingAuditFeeCorrectionLeavesClosedInvoiceMonthUntouched(bool carrierOnly)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var data = await f.Add("AUDIT-FEE-CLOSED", 40, "MOMO", earnings: false);
            var order = await db.Orders.SingleAsync();order.ShippingFee = 30000;order.TotalAmount = 130000;
            (await db.Payments.SingleAsync()).Amount = 130000;
            db.Add(new ShippingCharge { ShipmentId = data.Shipment.Id, StoreId = f.Shop.Id, EstimatedAmount = 30000, Reference = "estimate:" + data.Shipment.Id });
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var amount = 30000;
            using var http = new HttpClient(new ReturnShipmentV2Handler(request => ReturnShipmentV2Response(
                request.RequestUri!.AbsolutePath.EndsWith("/soc", StringComparison.Ordinal)
                    ? new { order_code = "AUDIT-FEE-CLOSED", detail = new { main_service = amount, total = amount } }
                    : (object)new { order_code = "AUDIT-FEE-CLOSED", shop_id = 123, status = "delivered", cod_amount = 0, updated_date = data.Order.DeliveredAt })));
            var service = new GhnFulfillmentService(f.Repo, new GhnQuoteClient(http, f.Config), TestOrders.Create(f.Repo, f.Config, f.Finance), f.Ledger);
            Assert.True(await service.SyncOneDeliveredFeeAsync(default));db.ChangeTracker.Clear();
            var original = await db.Set<ShippingChargeEvent>().SingleAsync(e => e.Kind == "INVOICE");
            var oldDate = CommerceRules.VietnamDate(original.OccurredAt);var month = new DateOnly(oldDate.Year, oldDate.Month, 1);
            if (carrierOnly) db.Add(new CarrierMonthlyClosing { Month = month, ClosedByAccountId = f.Admin.Id });
            else db.Add(new ClosedFinancePeriod { Month = month, ClosedByAccountId = f.Admin.Id, Reference = "AUDIT-CLOSED-FEE", Reason = "Đã chốt kỳ hóa đơn gốc" });
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            amount = 40000;
            await service.CallbackAsync(new(123, "AUDIT-FEE-CLOSED", "AUDIT-FEE-CLOSED", "update_fee", "delivered", DateTimeOffset.UtcNow), default);db.ChangeTracker.Clear();
            var invoices = await db.Set<ShippingChargeEvent>().Where(e => e.Kind == "INVOICE").ToArrayAsync();
            var correction = Assert.Single(invoices, e => e.Id != original.Id);
            Assert.Equal(10000, correction.Amount);
            Assert.Equal(CommerceRules.VietnamDate(DateTimeOffset.UtcNow), CommerceRules.VietnamDate(correction.OccurredAt));
            Assert.Contains(invoices, e => e.Id == original.Id && e.Amount == 30000 && e.OccurredAt == original.OccurredAt);
            var end = new DateTimeOffset(month.AddMonths(1).ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime();
            Assert.Equal(30000, await ShippingChargeRules.Movements(f.Repo).Where(e => e.At < end).SumAsync(e => e.Amount));
            Assert.Equal(40000, (await ShippingChargeRules.Fees(f.Repo).SingleAsync()).Amount);
        });
    }

    [Fact]
    public async Task CommerceShippingAuditManualInvoiceMismatchAlertsOnceWithoutOverwritingAdminEvidence()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var data = await f.Add("AUDIT-FEE-MANUAL", 1, "MOMO", earnings: false);
            var charge = new ShippingCharge { ShipmentId = data.Shipment.Id, StoreId = f.Shop.Id, EstimatedAmount = 30000, Reference = "estimate:" + data.Shipment.Id };
            db.Add(charge);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var amount = 30000;
            using var http = new HttpClient(new ReturnShipmentV2Handler(request => ReturnShipmentV2Response(
                request.RequestUri!.AbsolutePath.EndsWith("/soc", StringComparison.Ordinal)
                    ? new { order_code = "AUDIT-FEE-MANUAL", detail = new { main_service = amount, total = amount } }
                    : (object)new { order_code = "AUDIT-FEE-MANUAL", shop_id = 123, status = "delivered", cod_amount = 0, updated_date = data.Order.DeliveredAt })));
            var service = new GhnFulfillmentService(f.Repo, new GhnQuoteClient(http, f.Config), TestOrders.Create(f.Repo, f.Config, f.Finance), f.Ledger);
            Assert.True(await service.SyncOneDeliveredFeeAsync(default));db.ChangeTracker.Clear();
            var original = await db.Set<ShippingChargeEvent>().SingleAsync(e => e.Kind == "INVOICE");
            await f.Ledger.AdjustShippingInvoiceAsync(f.Admin.Id, charge.Id,
                new(Guid.NewGuid(), 35000, DateTimeOffset.UtcNow, "AUDIT-MANUAL-INVOICE", "AUDIT-MANUAL-PROOF", "Đã xác minh chứng từ hóa đơn bổ sung", original.Id), default);
            db.ChangeTracker.Clear();amount = 40000;
            var callback = new GhnCallback(123, "AUDIT-FEE-MANUAL", "AUDIT-FEE-MANUAL", "update_fee", "delivered", DateTimeOffset.UtcNow);
            await service.CallbackAsync(callback, default);db.ChangeTracker.Clear();
            await service.CallbackAsync(callback, default);db.ChangeTracker.Clear();
            Assert.Equal(35000, (await ShippingChargeRules.Fees(f.Repo).SingleAsync()).Amount);
            Assert.Equal(2, await db.Set<ShippingChargeEvent>().CountAsync(e => e.Kind == "INVOICE"));
            Assert.Single(await db.Set<AuditLog>().Where(a => a.EntityId == charge.Id && a.Action == "GHN_MANUAL_INVOICE_MISMATCH").ToArrayAsync());
            Assert.Single(await db.Set<Notification>().Where(n => n.Type == "SHIPPING_FEE_REVIEW").ToArrayAsync());
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CommerceShippingAuditStalledReturnEscalatesWithoutRefundOrStockMovement(bool legacyWithoutDeadline)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var data = await ReturnShipmentV2CaseAsync(db, f, "AUDIT-RETURN-STALLED");
            var id = await f.Cases.CreateReturnShipmentAsync(f.Owner.Id, f.Shop.Id, data.RefundId, default);
            var shipment = await db.Set<ReturnShipment>().SingleAsync(s => s.Id == id);
            shipment.TrackingCode = "AUDIT-RETURN-WAYBILL";shipment.Status = "transporting";shipment.CreatedAt = DateTimeOffset.UtcNow.AddDays(-10);
            var refund = await db.Refunds.SingleAsync(r => r.Id == data.RefundId);
            refund.ReturnStage = "IN_TRANSIT";refund.StageDueAt = legacyWithoutDeadline ? null : DateTimeOffset.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var stock = await db.ProductVariants.Select(v => v.StockQuantity).SingleAsync();
            if (!legacyWithoutDeadline) {
                using var http = new HttpClient(new ReturnShipmentV2Handler(_ => ReturnShipmentV2Response(new {
                    order_code = "AUDIT-RETURN-WAYBILL", shop_id = 123, status = "transporting", cod_amount = 0, updated_date = DateTimeOffset.UtcNow
                })));
                Assert.True(await new ReturnShipmentService(f.Repo, new GhnQuoteClient(http, f.Config), f.Ledger).ProcessOneAsync(default));db.ChangeTracker.Clear();
                Assert.True((await db.Refunds.SingleAsync(r => r.Id == data.RefundId)).StageDueAt <= DateTimeOffset.UtcNow);
            }
            Assert.True(await f.Cases.EscalateOneAsync(default));db.ChangeTracker.Clear();
            Assert.False(await f.Cases.EscalateOneAsync(default));
            refund = await db.Refunds.SingleAsync(r => r.Id == data.RefundId);
            Assert.Equal("ESCALATED", refund.ReturnStage);Assert.Equal("PENDING", refund.Status);
            Assert.Equal(stock, await db.ProductVariants.Select(v => v.StockQuantity).SingleAsync());
            Assert.Empty(await db.Set<UserWalletTransaction>().ToArrayAsync());
            Assert.Single(await db.Set<AfterSalesEvent>().Where(e => e.RefundId == refund.Id && e.Action == "AUTO_ESCALATED").ToArrayAsync());
        });
    }
}
