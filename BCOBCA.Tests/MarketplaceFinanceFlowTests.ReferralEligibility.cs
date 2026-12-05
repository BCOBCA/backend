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
    public async Task ManagementEligibilityIsFilteredAndPagedInSqlAndTimelineUsesRecordedEvents()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var service = new ReferralService(f.Repo, f.Config); var owner = await AddProductAffiliate(db, "DERIVED-OWNER");
            var clock = DateTimeOffset.UtcNow;
            var now = clock.AddTicks(-(clock.Ticks % 10)); // PostgreSQL stores microseconds.
            var rows = new Dictionary<string, (User User, AffiliateReferral Referral, Order? Order)>();
            async Task Add(string name, string? orderStatus, string referralStatus = "PENDING", string paymentStatus = "PAID", DateTimeOffset? delivered = null)
            {
                var member = await AddProductAffiliate(db, "DERIVED-" + name); member.User.FullName = name;
                var referral = new AffiliateReferral { ReferrerUserId = owner.User.Id, ReferredUserId = member.User.Id, ReferralCode = owner.User.ReferralCode, Status = referralStatus, CreatedAt = now };
                Order? order = orderStatus == null ? null : new() { UserId = member.User.Id, OrderCode = "DERIVED-" + name, IdempotencyKey = "DERIVED-" + name, Status = orderStatus, PaymentStatus = paymentStatus, CreatedAt = now.AddDays(-10), TotalAmount = 100, Subtotal = 100, DeliveredAt = delivered };
                db.Add(referral); if (order != null) db.Add(order); await db.SaveChangesAsync(); rows[name] = (member.User, referral, order);
            }
            await Add("NO_ORDER", null);
            await Add("PROCESSING", "PENDING"); await Add("PROCESSING_2", "CONFIRMED");
            await Add("SHIPPING", "SHIPPING");
            await Add("PROTECTION", "DELIVERED", delivered: now.AddDays(-2));
            await Add("CANCELLED_OR_RETURNED", "CANCELLED");
            await Add("FULL_REFUND", "COMPLETED", paymentStatus: "REFUNDED");
            await Add("PENDING", "DELIVERED", delivered: now.AddDays(-9));
            await Add("QUALIFIED", "CANCELLED", "QUALIFIED"); await Add("INVALID", null, "INVALID"); await Add("HELD", null, "HELD");
            foreach (var status in new[] { "NO_ORDER", "SHIPPING", "PROTECTION", "PENDING", "QUALIFIED", "INVALID", "HELD" })
            {
                var page = await service.ManagementInvitedAsync(f.Admin.Id, owner.User.Id, new(Status: status, PageSize: 1), default);
                Assert.Equal(1, page.TotalItems); Assert.Single(page.Items); Assert.Equal(status, page.Items[0].EligibilityStatus); Assert.Equal(rows[status].Referral.Id, page.Items[0].Id);
            }
            var processing = await service.ManagementInvitedAsync(f.Admin.Id, owner.User.Id, new(Status: "PROCESSING", Page: 2, PageSize: 1), default);
            Assert.Equal(2, processing.TotalItems); Assert.Equal(2, processing.TotalPages); Assert.Single(processing.Items);
            var cancelled = await service.ManagementInvitedAsync(f.Admin.Id, owner.User.Id, new(Status: "CANCELLED_OR_RETURNED"), default); Assert.Equal(2, cancelled.TotalItems);
            Assert.DoesNotContain(cancelled.Items, r => r.ReferralStatus == "QUALIFIED");
            var row = rows["PROTECTION"]; var order = row.Order!;
            var shipment = new Shipment { OrderId = order.Id, Carrier = "GHN", TrackingCode = "DERIVED-DELIVERY", Status = "delivered", ShippedAt = now.AddDays(-3), DeliveredAt = now.AddDays(-2) };
            var payment = new Payment { OrderId = order.Id, PaymentMethod = "ONLINE", Amount = 100, Currency = "VND", Status = "PAID", CreatedAt = now.AddDays(-10) };
            var refund = new Refund { PaymentId = payment.Id, Amount = 10, Status = "PENDING", Mode = "REFUND_ONLY", Reason = "Recorded refund", CreatedAt = now.AddHours(-3), IdempotencyKey = "DERIVED-REFUND" };
            var complaint = new OrderComplaint { OrderId = order.Id, UserId = row.User.Id, Subject = "Recorded complaint", Status = "OPEN", CreatedAt = now.AddHours(-2) };
            db.AddRange(shipment, payment, refund, complaint,
                new OrderStatusHistory { OrderId = order.Id, OldStatus = "SHIPPING", NewStatus = "DELIVERED", CreatedAt = now.AddDays(-2), Note = "Recorded history" },
                new ShipmentEvent { ShipmentId = shipment.Id, Type = "WEBHOOK", Status = "delivered", OccurredAt = now.AddDays(-2) },
                new AfterSalesEvent { OrderId = order.Id, RefundId = refund.Id, ComplaintId = complaint.Id, Action = "COMPLAINT_OPENED", Reason = "Recorded case", CreatedAt = now.AddHours(-2) });
            await db.SaveChangesAsync();
            var blocked = await service.ManagementInvitedAsync(f.Admin.Id, owner.User.Id, new(Status: "PENDING"), default); Assert.Equal(2, blocked.TotalItems);
            var detail = await service.ManagementReferralAsync(f.Admin.Id, row.Referral.Id, default);
            Assert.Equal(order.DeliveredAt, detail.FirstOrder!.DeliveredAt); Assert.Equal(order.DeliveredAt!.Value.AddDays(7), detail.FirstOrder.ProtectionEndsAt);
            Assert.Null(detail.FirstOrder.CompletedAt); Assert.DoesNotContain(detail.Timeline, t => t.Type == "ORDER_COMPLETED");
            foreach (var type in new[] { "ORDER_DELIVERED", "PROTECTION_DEADLINE", "ORDER_STATUS", "SHIPPED", "SHIPMENT_DELIVERED", "SHIPMENT_EVENT", "REFUND_REQUESTED", "COMPLAINT_OPENED", "AFTER_SALES" }) Assert.Contains(detail.Timeline, t => t.Type == type);
            Assert.Contains(detail.Warnings, w => w.Contains("khiếu nại"));
            refund.Status = "COMPLETED"; refund.Amount = 100; refund.CompletedAt = now; await db.SaveChangesAsync();
            var returned = await service.ManagementInvitedAsync(f.Admin.Id, owner.User.Id, new(Status: "CANCELLED_OR_RETURNED"), default); Assert.Equal(3, returned.TotalItems);
            var admin = await db.Accounts.SingleAsync(a => a.Id == f.Admin.Id); admin.Role = "SuperAdmin";
            row.Referral.RegistrationDeviceId = "shared-installation"; row.Referral.RegistrationIpAddress = "192.0.2.55";
            owner.User.RegistrationDeviceId = "shared-installation"; owner.User.RegistrationIpAddress = "192.0.2.55";
            row.User.ReferredByUserId = rows["INVALID"].User.Id;
            await db.SaveChangesAsync();
            detail = await service.ManagementReferralAsync(f.Admin.Id, row.Referral.Id, default);
            Assert.Contains(detail.Warnings, w => w.Contains("cùng thiết bị")); Assert.Contains(detail.Warnings, w => w.Contains("cùng IP")); Assert.Contains(detail.Warnings, w => w.Contains("không nhất quán"));
            Assert.Contains(detail.Warnings, w => w.Contains("hoàn tiền")); Assert.Contains(detail.Timeline, t => t.Type == "REFUND_COMPLETED");
            var qualifiedRow = rows["QUALIFIED"]; var actual = new Order { UserId = qualifiedRow.User.Id, OrderCode = "ACTUAL-QUALIFYING-ORDER", IdempotencyKey = "ACTUAL-QUALIFYING-ORDER", Status = "COMPLETED", PaymentStatus = "PAID", CreatedAt = now.AddDays(-5), CompletedAt = now.AddDays(-1), TotalAmount = 100 };
            db.Add(actual); qualifiedRow.Referral.QualifiedOrderId = actual.Id; qualifiedRow.Referral.QualifiedAt = now.AddDays(-1); qualifiedRow.Referral.ReferrerUserId = qualifiedRow.User.Id;
            db.Add(new Order { UserId = qualifiedRow.User.Id, OrderCode = "REPEATED-CANCELLED-ORDER", IdempotencyKey = "REPEATED-CANCELLED-ORDER", Status = "CANCELLED", CreatedAt = now.AddDays(-3) }); await db.SaveChangesAsync();
            var canonical = await service.ManagementReferralAsync(f.Admin.Id, qualifiedRow.Referral.Id, default);
            Assert.Equal("QUALIFIED", canonical.Referral.EligibilityStatus); Assert.Equal("CANCELLED", canonical.FirstOrder!.Status);
            Assert.Contains(canonical.Timeline, t => t.Type == "QUALIFIED_ORDER" && t.Description == actual.OrderCode);
            Assert.Contains(canonical.Warnings, w => w.Contains("tự giới thiệu")); Assert.Contains(canonical.Warnings, w => w.Contains("nhiều đơn hàng hủy"));
        });
    }
}
