using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Theory]
    [InlineData("recover")]
    [InlineData("legacy")]
    [InlineData("expired-no-holds")]
    [InlineData("paid")]
    [InlineData("foreign")]
    [InlineData("real-used")]
    public async Task PayOsOrphanedVoucherReturnsBeforeNewCheckoutWithoutReleasingPaidUsage(string scenario)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db); await f.Initialize();
            var a = await f.Add("VOUCHER-QR-A", 0, "PAYOS", paid: false, earnings: false);
            var b = await f.Add("VOUCHER-QR-B", 0, "PAYOS", paid: false, earnings: false);
            var now = DateTimeOffset.UtcNow;
            foreach (var row in await db.Orders.ToArrayAsync()) {
                row.Status = scenario is "legacy" or "paid" ? "PENDING" : "AWAITING_PAYMENT";
                row.PaymentStatus = scenario == "paid" ? "PAID" : "UNPAID";
                row.CheckoutGroupId = a.Order.Id; row.CreatedAt = now.AddMinutes(scenario == "expired-no-holds" ? -16 : -1);
                row.DeliveredAt = null; row.ProtectionExpiresAt = null;
            }
            foreach (var row in await db.Payments.ToArrayAsync()) {
                row.Status = scenario == "paid" ? "PAID" : "PENDING"; row.PaidAt = scenario == "paid" ? now : null;
            }
            foreach (var row in await db.Shipments.ToArrayAsync()) { row.Status = "PENDING"; row.TrackingCode = ""; row.DeliveredAt = null; }
            var voucher = new Voucher { Code = "RETURN-QR", DiscountType = "FIXED", DiscountValue = 10000, PerUserLimit = 1, UsageLimit = 1, Status = "ACTIVE", StartsAt = now.AddDays(-1), ExpiresAt = now.AddDays(1) };
            var owned = new UserVoucher { UserId = f.Buyer.Id, VoucherId = voucher.Id, Status = "USED", ClaimedAt = now.AddDays(-1), UsedAt = now };
            db.AddRange(voucher, owned,
                new VoucherUsage { UserId = f.Buyer.Id, VoucherId = voucher.Id, OrderId = a.Order.Id, Status = "APPLIED", DiscountAmount = 10000, CreatedAt = now },
                new OrderVoucherApplication { OrderId = a.Order.Id, VoucherId = voucher.Id, DiscountAmount = 5000 },
                new OrderVoucherApplication { OrderId = b.Order.Id, VoucherId = voucher.Id, DiscountAmount = 5000 });
            if (scenario == "real-used") {
                var paid = await f.Add("VOUCHER-REAL-PAID", 0, "COD", paid: true, earnings: false);
                db.Add(new VoucherUsage { UserId = f.Buyer.Id, VoucherId = voucher.Id, OrderId = paid.Order.Id, Status = "APPLIED", DiscountAmount = 10000, CreatedAt = now.AddDays(-1) });
            }
            var cart = new Cart { UserId = f.Buyer.Id, CreatedAt = now, UpdatedAt = now };
            var address = new UserAddress { UserId = f.Buyer.Id, RecipientName = "Buyer", Phone = "0901234567", ProvinceCode = "79", WardCode = "001", AddressLine = "Local only" };
            db.AddRange(cart, address, new CartItem { CartId = cart.Id, ProductId = f.Product.Id, VariantId = f.Variant.Id, Quantity = 2, IsSelected = true, CreatedAt = now });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var orders = TestOrders.Create(f.Repo, f.Config, f.Finance);
            if (scenario == "expired-no-holds") Assert.Equal(1, await orders.ExpireOneReservationAsync(default));
            else await orders.RecoverPayOsDraftsAsync(scenario == "foreign" ? Guid.NewGuid() : f.Buyer.Id, default);
            db.ChangeTracker.Clear();
            var protectedUsage = scenario is "paid" or "foreign" or "real-used";
            Assert.Equal(protectedUsage ? "USED" : "AVAILABLE", (await db.Set<UserVoucher>().SingleAsync()).Status);
            if (scenario is "paid" or "foreign") {
                Assert.Equal(1, await db.Set<VoucherUsage>().CountAsync(u => u.Status == "APPLIED"));
                Assert.DoesNotContain(await db.Orders.ToArrayAsync(), o => o.Status == "CANCELLED"); return;
            }
            Assert.All(await db.Orders.Where(o => o.CheckoutGroupId == a.Order.Id).ToArrayAsync(), o => Assert.Equal("CANCELLED", o.Status));
            Assert.Equal(scenario == "real-used" ? 1 : 0, await db.Set<VoucherUsage>().CountAsync(u => u.Status == "APPLIED"));
            await orders.RecoverPayOsDraftsAsync(f.Buyer.Id, default); db.ChangeTracker.Clear();
            if (scenario == "real-used") return;
            var preview = await orders.PreviewAsync(f.Buyer.Id, new(VoucherCodes: [], AutoSelectVouchers: true, AddressId: address.Id), default);
            Assert.Contains(voucher.Code, preview.AppliedVoucherCodes!);
            var placed = await orders.CheckoutAsync(f.Buyer.Id, "retry-voucher-qr", new(address.Id, "COD", VoucherCodes: [voucher.Code]), default);
            Assert.Equal(10000, placed.DiscountAmount);
            Assert.Equal(1, await db.Set<VoucherUsage>().CountAsync(u => u.Status == "APPLIED"));
            Assert.Equal("USED", (await db.Set<UserVoucher>().SingleAsync()).Status);
        });
    }
}
