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
    [Fact]
    public async Task PlatformWalletCreditsOnlySettledFeesAndUsesTheReportingProjection()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            await f.Add("WALLET-FEE-ONLY", 8, "ONLINE");
            var wallet = new PlatformWalletService(f.Repo); var today = CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            var before = await wallet.OverviewAsync(f.Admin.Id, today.AddDays(-10), today, default);
            Assert.Equal(0, before.Total); Assert.Equal(5000, before.PendingIncome);
            db.ChangeTracker.Clear(); Assert.True(await f.Ledger.SettleOneAsync(default)); db.ChangeTracker.Clear();
            var after = await wallet.OverviewAsync(f.Admin.Id, today.AddDays(-10), today, default);
            Assert.Equal(5000, after.Total); Assert.Equal(0, after.PendingIncome);
            var reporting = await f.Reports.InsightsAsync(f.Admin.Id, new(today.AddDays(-10), today), default);
            Assert.Equal(reporting.Performance.RevenueNet, after.Period.Income);
            Assert.Equal(reporting.Performance.TotalRecordedCost, after.Period.Cost);
        });
    }

    [Fact]
    public async Task ShippingQuoteReservesOnlyThePartNotAlreadyCoveredByVoucherBudget()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var wallet = new PlatformWalletService(f.Repo); var today = CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            var funding = await wallet.CreateRequestAsync(f.Admin.Id, new(Guid.NewGuid(), "TOPUP", 1000000, "Ngân sách vận chuyển"), default);
            await wallet.ConfirmAsync(f.Admin.Id, funding.Id, "SHIPPING-FUNDING", default);
            var voucherId = await new AdminCatalogService(f.Repo).SaveVoucherAsync(f.Admin.Id, null,
                new("SHIPWALLET", "Freeship", "Sàn hỗ trợ vận chuyển", "SHIPPING", 10000, 0, 1, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1), [], UsageLimit: 1), default);
            var data = await f.Add("SHIP-WALLET-QUOTE", 0, "ONLINE", paid: false);
            db.Add(new VoucherUsage { VoucherId = voucherId, OrderId = data.Order.Id, UserId = f.Buyer.Id, DiscountAmount = 10000, Status = "APPLIED", CreatedAt = DateTimeOffset.UtcNow });
            db.Add(new OrderVoucherApplication { VoucherId = voucherId, OrderId = data.Order.Id, DiscountAmount = 10000 });
            var charge = new ShippingCharge { ShipmentId = data.Shipment.Id, StoreId = f.Shop.Id, Payer = "PLATFORM", EstimatedAmount = 30000, Reference = "estimate:QUOTE-30000" };
            db.Add(charge);
            await db.SaveChangesAsync();
            var overview = await wallet.OverviewAsync(f.Admin.Id, today, today, default);
            Assert.Equal(30000, overview.Held); Assert.Equal(970000, overview.Available);
            Assert.Equal(10000, overview.Holds.Where(h => h.Kind == "VOUCHER").Sum(h => h.Amount));
            Assert.Equal(20000, overview.Holds.Where(h => h.Kind == "SHIPPING").Sum(h => h.Amount));
            // Legacy separately recorded fees are already costs even without ActualAmount.
            charge.Reference = "LEGACY-RECORDED"; await db.SaveChangesAsync();
            var recorded = await wallet.OverviewAsync(f.Admin.Id, today, today, default);
            Assert.Equal(0, recorded.Held); Assert.Equal(970000, recorded.Available); Assert.Equal(30000, recorded.Period.Cost);
        });
    }

    [Fact]
    public async Task PlatformVoucherExpiryKeepsPendingOrderFundsThenCancellationReleasesThem()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var wallet = new PlatformWalletService(f.Repo); var today = CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            var funding = await wallet.CreateRequestAsync(f.Admin.Id, new(Guid.NewGuid(), "TOPUP", 3000000, "Ngân sách"), default);
            await wallet.ConfirmAsync(f.Admin.Id, funding.Id, "TEST-FUNDING", default);
            var catalog = new AdminCatalogService(f.Repo);
            var id = await catalog.SaveVoucherAsync(f.Admin.Id, null, new("WALLETPENDING", "Voucher", "Đơn chờ", "FIXED", 20000, 0, 1, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1), [], UsageLimit: 100), default);
            var data = await f.Add("WALLET-PENDING-ORDER", 0, "ONLINE", paid: false);
            var order = await db.Orders.SingleAsync(o => o.Id == data.Order.Id); order.Status = "PENDING";
            db.Add(new VoucherUsage { VoucherId = id, OrderId = order.Id, UserId = f.Buyer.Id, DiscountAmount = 15000, Status = "APPLIED", CreatedAt = DateTimeOffset.UtcNow });
            (await db.Vouchers.SingleAsync(v => v.Id == id)).ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1); await db.SaveChangesAsync();
            var pending = await wallet.OverviewAsync(f.Admin.Id, today, today, default);
            Assert.Equal(15000, pending.Held); Assert.Equal(2985000, pending.Available);
            order.Status = "CANCELLED"; await db.SaveChangesAsync();
            var released = await wallet.OverviewAsync(f.Admin.Id, today, today, default);
            Assert.Equal(0, released.Held); Assert.Equal(3000000, released.Available);
        });
    }
}
