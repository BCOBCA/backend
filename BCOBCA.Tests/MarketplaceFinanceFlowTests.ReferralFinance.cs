using BCOBCA.BLL.Common;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task ReferralShippingExpenseIsCappedAcrossExistingInvoiceMovementsAndNotAddedAgain()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var day = CommerceRules.VietnamDate(DateTimeOffset.UtcNow); var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime();
            var vouchers = await ReferralFinanceVouchers(db, f, start.AddDays(-2), start);
            var voucher = await db.Vouchers.SingleAsync(v => v.Id == vouchers[0].Id); voucher.DiscountType = "SHIPPING"; voucher.DiscountValue = 10000; await db.SaveChangesAsync();
            var data = await f.Add("REFERRAL-SHIPPING", 0);
            var order = await db.Orders.SingleAsync(o => o.Id == data.Order.Id); order.ShippingFee = 15000; order.ShippingDiscountAmount = 10000;
            db.Add(new OrderVoucherApplication { OrderId = data.Order.Id, VoucherId = voucher.Id, DiscountAmount = 10000 });
            var at = DateTimeOffset.UtcNow.AddSeconds(-3);
            db.AddRange(new ShippingCharge { ShipmentId = data.Shipment.Id, StoreId = f.Shop.Id, Reference = "invoice:referral-one", Payer = "PLATFORM", EstimatedAmount = 7000, ActualAmount = 7000, ActualConfirmedAt = at, CreatedAt = at },
                new ShippingCharge { ShipmentId = data.Shipment.Id, StoreId = f.Shop.Id, Reference = "invoice:referral-two", Payer = "PLATFORM", EstimatedAmount = 5000, ActualAmount = 5000, ActualConfirmedAt = at.AddSeconds(1), CreatedAt = at.AddSeconds(1) });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var report = await f.Reports.ReferralRewardsAsync(f.Admin.Id, new(day.AddDays(-3), day), default);
            Assert.Equal(10000, report.Totals.NetExpense); Assert.Equal(10000, report.Totals.UsedSubsidy);
            Assert.Equal(12000, (await f.Reports.InsightsAsync(f.Admin.Id, new(day.AddDays(-3), day), default)).Performance.ShippingCost);
        });
    }
    private static async Task<Voucher[]> ReferralFinanceVouchers(ApplicationDbContext db, Fixture f, DateTimeOffset issuedAt, DateTimeOffset todayStart)
    {
        var template = new Voucher { Code = "FINANCE-REWARD-TEMPLATE", DiscountType = "FIXED", DiscountValue = 20000, PerUserLimit = 1, Status = "ACTIVE", StartsAt = issuedAt, ExpiresAt = todayStart.AddDays(30), CreatedAt = issuedAt };
        var period = new ReferralPeriod { Month = "2026-01", StartsAt = issuedAt.AddMonths(-1), EndsAt = issuedAt, Status = "CLOSED", ClosedAt = issuedAt, CreatedAt = issuedAt.AddMonths(-1) };
        var result = new ReferralResult { PeriodId = period.Id, UserId = f.Buyer.Id, Position = 1, SuccessfulReferrals = 1, AchievedAt = issuedAt, CreatedAt = issuedAt };
        var grant = new ReferralRewardGrant { PeriodId = period.Id, UserId = f.Buyer.Id, ResultId = result.Id, VoucherTemplateId = template.Id, Type = "RANK", Status = "ISSUED", IssuedAt = issuedAt, CreatedAt = issuedAt };
        var vouchers = new[] { (Code: "RF-FINANCE-USED", Face: 20000m, Expiry: todayStart.AddDays(30)), (Code: "RF-FINANCE-EXPIRED", Face: 5000m, Expiry: todayStart), (Code: "RF-FINANCE-AVAILABLE", Face: 7000m, Expiry: todayStart.AddDays(30)) }
            .Select((v, index) => new Voucher { Code = v.Code, DiscountType = "FIXED", DiscountValue = v.Face, PerUserLimit = 1, UsageLimit = 1, Status = "ACTIVE",
                RewardOwnerUserId = f.Buyer.Id, ReferralRewardGrantId = grant.Id, RewardUnitIndex = index, RewardTemplateId = template.Id,
                StartsAt = issuedAt, ExpiresAt = v.Expiry, CreatedAt = issuedAt }).ToArray();
        db.AddRange(template, period, result, grant); db.AddRange(vouchers); await db.SaveChangesAsync(); return vouchers;
    }
    private static async Task ReferralFinanceFunding(ApplicationDbContext db, Guid orderId, Voucher voucher, decimal subsidy, decimal applicationAmount)
    {
        var item = await db.OrderItems.SingleAsync(i => i.OrderId == orderId); item.PlatformVoucherSubsidy = subsidy;
        var seller = await db.SellerOrders.SingleAsync(s => s.OrderId == orderId); seller.PlatformVoucherSubsidy = subsidy;
        var settlement = await db.SellerSettlements.SingleAsync(s => s.SellerOrderId == seller.Id); settlement.PlatformVoucherSubsidy = subsidy;
        settlement.GrossAmount = seller.TotalAmount + subsidy; settlement.FeeAmount = decimal.Round(settlement.GrossAmount * .05m, 2); settlement.NetAmount = settlement.GrossAmount - settlement.FeeAmount;
        db.Add(new OrderVoucherApplication { OrderId = orderId, VoucherId = voucher.Id, DiscountAmount = applicationAmount }); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
    }

    [Fact]
    public async Task ReferralFinanceSeparatesFaceValuesFromActualFundedExpenseAndExistingRefundReversals()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var day = CommerceRules.VietnamDate(DateTimeOffset.UtcNow); var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime();
            var vouchers = await ReferralFinanceVouchers(db, f, start.AddDays(-2), start);
            var referred = await f.Add("REFERRAL-FINANCE", 0); await ReferralFinanceFunding(db, referred.Order.Id, vouchers[0], 10000, 10000);
            var normal = new Voucher { Code = "NORMAL-PLATFORM", DiscountType = "FIXED", DiscountValue = 6000, Status = "ACTIVE", StartsAt = start.AddDays(-2), ExpiresAt = start.AddDays(30) };
            var shop = new Voucher { Code = "SHOP-FUNDED", StoreId = f.Shop.Id, DiscountType = "FIXED", DiscountValue = 9000, Status = "ACTIVE", StartsAt = start.AddDays(-2), ExpiresAt = start.AddDays(30) };
            db.AddRange(normal, shop); await db.SaveChangesAsync();
            var normalOrder = await f.Add("NORMAL-FINANCE", 0); await ReferralFinanceFunding(db, normalOrder.Order.Id, normal, 6000, 6000);
            var shopOrder = await f.Add("SHOP-FINANCE", 0); await ReferralFinanceFunding(db, shopOrder.Order.Id, shop, 0, 9000);
            // VoucherUsage is operational usage metadata, not the authoritative funding posting.
            db.Add(new VoucherUsage { VoucherId = vouchers[0].Id, UserId = f.Buyer.Id, OrderId = referred.Order.Id, DiscountAmount = 999999, Status = "APPLIED", CreatedAt = DateTimeOffset.UtcNow });
            var refund = new Refund { PaymentId = referred.Payment.Id, Amount = 20000, IdempotencyKey = "REFERRAL-FINANCE-REFUND", Status = "COMPLETED", CreatedAt = DateTimeOffset.UtcNow, CompletedAt = DateTimeOffset.UtcNow };
            db.AddRange(refund, new SettlementRefundAllocation { RefundId = refund.Id, SettlementId = referred.Settlement!.Id, GrossAmount = 20000, FeeAmount = 1000, NetAmount = 19000, PlatformVoucherSubsidy = 2000 });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var report = await f.Reports.ReferralRewardsAsync(f.Admin.Id, new(day.AddDays(-3), day), default);
            Assert.Equal(32000, report.Totals.IssuedFaceValue); Assert.Equal(3, report.Totals.IssuedCount);
            Assert.Equal(10000, report.Totals.UsedSubsidy); Assert.Equal(2000, report.Totals.RefundedSubsidy); Assert.Equal(8000, report.Totals.NetExpense);
            Assert.Equal(5000, report.Totals.ExpiredUnusedFaceValue); Assert.Equal(7000, report.Totals.OutstandingFaceValue);
            Assert.Empty(report.Warnings); Assert.Equal(0, report.Totals.UnallocatedExpense);
            Assert.All(report.Rows.Items.Where(r => r.OrderId != null), row => Assert.Equal(referred.Order.Id, row.OrderId));
            Assert.Contains(report.Rows.Items, row => row.Type == "REFUND_REVERSAL" && row.SourceReference.StartsWith("voucher-reversal:"));
            var generic = await f.Reports.InsightsAsync(f.Admin.Id, new(day.AddDays(-3), day), default);
            Assert.Equal(14000, generic.Performance.VoucherCost); // 8k referral + 6k ordinary platform, counted once.
            var historical = await f.Reports.ReferralRewardsAsync(f.Admin.Id, new(day.AddDays(-3), day.AddDays(-1)), default);
            Assert.Equal(32000, historical.Totals.IssuedFaceValue); Assert.Equal(0, historical.Totals.NetExpense);
            Assert.Contains(historical.Warnings, warning => warning.Contains("trạng thái voucher hiện có"));
            var page = await f.Reports.ReferralRewardsAsync(f.Admin.Id, new(day.AddDays(-3), day, PageSize: 1, Search: "REFERRAL-FINANCE", Status: "USED_SUBSIDY"), default);
            Assert.Single(page.Rows.Items); Assert.Equal(1, page.Rows.TotalItems); Assert.Equal(8000, page.Totals.NetExpense);
            Assert.Equal(403, (await Assert.ThrowsAsync<BusinessException>(() => f.Reports.ReferralRewardsAsync(f.Owner.Id, new(day.AddDays(-3), day), default))).StatusCode);
            Assert.Equal(400, (await Assert.ThrowsAsync<BusinessException>(() => f.Reports.ReferralRewardsAsync(f.Admin.Id, new(day.AddDays(-3), day, Status: "UNKNOWN"), default))).StatusCode);
            Assert.Equal(422, (await Assert.ThrowsAsync<BusinessException>(() => f.Reports.ReferralRewardsAsync(f.Admin.Id, new(day, day.AddDays(1)), default))).StatusCode);
            var heldVoucher = await db.Vouchers.SingleAsync(v => v.Id == vouchers[2].Id); heldVoucher.Status = "REFERRAL_HOLD"; heldVoucher.DisabledAt = null; await db.SaveChangesAsync();
            var held = await f.Reports.ReferralRewardsAsync(f.Admin.Id, new(day.AddDays(-3), day), default);
            Assert.Equal(0, held.Totals.OutstandingFaceValue); Assert.Equal(7000, held.Totals.HeldUnusedFaceValue);
            heldVoucher.Status = "REVOKED"; await db.SaveChangesAsync();
            var revoked = await f.Reports.ReferralRewardsAsync(f.Admin.Id, new(day.AddDays(-3), day), default);
            Assert.Equal(0, revoked.Totals.OutstandingFaceValue); Assert.Equal(0, revoked.Totals.HeldUnusedFaceValue); Assert.Equal(32000, revoked.Totals.IssuedFaceValue);
        });
    }

    [Fact]
    public async Task ReferralFinanceDoesNotInventFundingForAmbiguousLegacyVoucherApplications()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var day = CommerceRules.VietnamDate(DateTimeOffset.UtcNow); var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime();
            var vouchers = await ReferralFinanceVouchers(db, f, start.AddDays(-2), start);
            var order = await f.Add("AMBIGUOUS-REFERRAL", 0); await ReferralFinanceFunding(db, order.Order.Id, vouchers[0], 10000, 10000);
            var normal = new Voucher { Code = "AMBIGUOUS-NORMAL", DiscountType = "FIXED", DiscountValue = 2000, Status = "ACTIVE", StartsAt = start.AddDays(-2), ExpiresAt = start.AddDays(30) };
            db.AddRange(normal, new OrderVoucherApplication { OrderId = order.Order.Id, VoucherId = normal.Id, DiscountAmount = 2000 }); await db.SaveChangesAsync();
            var report = await f.Reports.ReferralRewardsAsync(f.Admin.Id, new(day.AddDays(-3), day), default);
            Assert.Equal(0, report.Totals.NetExpense); Assert.Equal(10000, report.Totals.UnallocatedExpense); Assert.Single(report.Warnings);
        });
    }
}
