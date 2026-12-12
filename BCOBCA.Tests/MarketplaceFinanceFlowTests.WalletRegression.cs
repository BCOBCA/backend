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
    private static DateOnly WalletRegressionToday => CommerceRules.VietnamDate(DateTimeOffset.UtcNow);

    private static Task<Guid> IssueWalletRegressionVoucher(Fixture f, string code, string kind = "FIXED", decimal value = 20000)
        => new AdminCatalogService(f.Repo).SaveVoucherAsync(f.Admin.Id, null,
            new VoucherInput(code, code, "Ngân sách kiểm thử hồi quy ví", kind, value, 0, 1,
                DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1), [], UsageLimit: 1), default);

    private static async Task ExpireWalletRegressionVoucher(ApplicationDbContext db, Guid voucherId)
    {
        (await db.Vouchers.SingleAsync(v => v.Id == voucherId)).ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1);
        await db.SaveChangesAsync();
    }

    private static async Task MoveWalletRegressionOrderToSecondShop(ApplicationDbContext db, Fixture f, Guid orderId)
    {
        var shop = new Store { OwnerAccountId = f.Owner.Id, Name = "Shop thứ hai", Slug = "wallet-regression-shop-b", StoreType = 1, Status = 1 };
        var brand = new Brand { OwnerAccountId = f.Owner.Id, Name = "Brand thứ hai", Slug = "wallet-regression-brand-b", Status = 1 };
        var product = new Product { BrandId = brand.Id, StoreId = shop.Id, CategoryId = f.Product.CategoryId, Name = "Hàng shop B", Slug = "wallet-regression-product-b", SKU = "WALLET-REGRESSION-B", BasePrice = 100000, Status = 1 };
        var variant = new ProductVariant { ProductId = product.Id, SKU = "WALLET-REGRESSION-B-V", VariantName = "Mẫu B", Price = 100000, StockQuantity = 20, IsActive = true };
        db.AddRange(shop, brand, product, variant);
        var item = await db.Set<OrderItem>().SingleAsync(i => i.OrderId == orderId);
        item.StoreId = shop.Id; item.BrandId = brand.Id; item.ProductId = product.Id; item.VariantId = variant.Id; item.SKU = variant.SKU;
        var seller = await db.Set<SellerOrder>().SingleAsync(s => s.OrderId == orderId);
        seller.StoreId = shop.Id; seller.BrandId = brand.Id;
        var settlement = await db.Set<SellerSettlement>().SingleOrDefaultAsync(s => s.SellerOrderId == seller.Id);
        if (settlement is not null) { settlement.StoreId = shop.Id; settlement.BrandId = brand.Id; }
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task PlatformWalletSplitCheckoutKeepsPendingVoucherAllocationWhenAnchorOrderIsCancelled()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 1000000);
            var voucherId = await IssueWalletRegressionVoucher(f, "WRSPLITPENDING");
            var first = await f.Add("WR-SPLIT-ANCHOR", 0, "ONLINE", paid: false, earnings: false);
            var second = await f.Add("WR-SPLIT-PENDING", 0, "ONLINE", paid: false, earnings: false);
            await MoveWalletRegressionOrderToSecondShop(db, f, second.Order.Id);
            var anchor = await db.Orders.SingleAsync(o => o.Id == first.Order.Id);
            anchor.CheckoutGroupId = anchor.Id; anchor.Status = "CANCELLED"; anchor.CancelledAt = DateTimeOffset.UtcNow;
            anchor.DeliveredAt = null; anchor.ProtectionExpiresAt = null;
            var pending = await db.Orders.SingleAsync(o => o.Id == second.Order.Id);
            pending.CheckoutGroupId = anchor.Id; pending.Status = "PENDING"; pending.DeliveredAt = null; pending.ProtectionExpiresAt = null;
            pending.DiscountAmount = 20000; pending.TotalAmount = 80000;
            (await db.Payments.SingleAsync(p => p.OrderId == pending.Id)).Amount = 80000;
            var item = await db.Set<OrderItem>().SingleAsync(i => i.OrderId == pending.Id);
            item.DiscountAmount = 20000; item.PlatformVoucherSubsidy = 20000; item.TotalPrice = 80000;
            foreach (var shipment in await db.Shipments.Where(s => s.OrderId == anchor.Id || s.OrderId == pending.Id).ToArrayAsync()) {
                shipment.Status = shipment.OrderId == anchor.Id ? "CANCELLED" : "PENDING";
                shipment.DeliveredAt = null; shipment.TrackingCode = ""; shipment.CreationAttempts = 0;
            }
            // Production checkout stores one usage on the first child, but the monetary
            // allocation may belong only to a different shop's child order.
            db.Add(new VoucherUsage { VoucherId = voucherId, OrderId = anchor.Id, UserId = f.Buyer.Id, DiscountAmount = 20000, Status = "APPLIED", CreatedAt = DateTimeOffset.UtcNow });
            db.Add(new OrderVoucherApplication { VoucherId = voucherId, OrderId = pending.Id, DiscountAmount = 20000 });
            await db.SaveChangesAsync(); await ExpireWalletRegressionVoucher(db, voucherId);

            var overview = await new PlatformWalletService(f.Repo).OverviewAsync(f.Admin.Id, WalletRegressionToday, WalletRegressionToday, default);
            Assert.Equal(20000, overview.Held);
            Assert.Equal(980000, overview.Available);
            Assert.Equal(20000, Assert.Single(overview.Holds, h => h.Kind == "VOUCHER").Amount);
        });
    }

    [Fact]
    public async Task PlatformWalletSplitCheckoutReleasesVoucherWhenBeneficiaryChildRecognizesItsCost()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 1000000);
            var voucherId = await IssueWalletRegressionVoucher(f, "WRSPLITSETTLED");
            var first = await f.Add("WR-SPLIT-PAID-ANCHOR", 0, "ONLINE", earnings: false);
            var second = await f.Add("WR-SPLIT-PAID-B", 0, "ONLINE");
            await MoveWalletRegressionOrderToSecondShop(db, f, second.Order.Id);
            var anchor = await db.Orders.SingleAsync(o => o.Id == first.Order.Id); anchor.CheckoutGroupId = anchor.Id;
            var beneficiary = await db.Orders.SingleAsync(o => o.Id == second.Order.Id);
            beneficiary.CheckoutGroupId = anchor.Id; beneficiary.DiscountAmount = 20000; beneficiary.TotalAmount = 80000;
            (await db.Payments.SingleAsync(p => p.OrderId == beneficiary.Id)).Amount = 80000;
            var item = await db.Set<OrderItem>().SingleAsync(i => i.OrderId == beneficiary.Id);
            item.DiscountAmount = 20000; item.PlatformVoucherSubsidy = 20000; item.TotalPrice = 80000;
            var seller = await db.Set<SellerOrder>().SingleAsync(s => s.OrderId == beneficiary.Id);
            seller.DiscountAmount = 20000; seller.TotalAmount = 80000; seller.PlatformVoucherSubsidy = 20000;
            (await db.Set<SellerSettlement>().SingleAsync(s => s.SellerOrderId == seller.Id)).PlatformVoucherSubsidy = 20000;
            db.Add(new VoucherUsage { VoucherId = voucherId, OrderId = anchor.Id, UserId = f.Buyer.Id, DiscountAmount = 20000, Status = "APPLIED", CreatedAt = DateTimeOffset.UtcNow });
            db.Add(new OrderVoucherApplication { VoucherId = voucherId, OrderId = beneficiary.Id, DiscountAmount = 20000 });
            await db.SaveChangesAsync(); await ExpireWalletRegressionVoucher(db, voucherId);

            var overview = await new PlatformWalletService(f.Repo).OverviewAsync(f.Admin.Id, WalletRegressionToday, WalletRegressionToday, default);
            Assert.Equal(20000, overview.Period.Cost);
            Assert.Equal(0, overview.Held);
            Assert.Equal(980000, overview.Available);
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(20000)]
    public async Task PlatformWalletFinalShippingInvoiceWithZeroPlatformCostReleasesVoucherHold(int actualFee)
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 1000000);
            var voucherId = await IssueWalletRegressionVoucher(f, "WRZEROSHIPPING", "SHIPPING", 10000);
            var data = await f.Add("WR-SHIPPING-FINAL-ZERO", 0, "ONLINE", earnings: false);
            var order = await db.Orders.SingleAsync(o => o.Id == data.Order.Id);
            order.CheckoutGroupId = order.Id; order.ShippingFee = 30000; order.ShippingDiscountAmount = 10000; order.TotalAmount = 120000;
            (await db.Payments.SingleAsync(p => p.OrderId == order.Id)).Amount = 120000;
            db.Add(new VoucherUsage { VoucherId = voucherId, OrderId = order.Id, UserId = f.Buyer.Id, DiscountAmount = 10000, Status = "APPLIED", CreatedAt = DateTimeOffset.UtcNow });
            db.Add(new OrderVoucherApplication { VoucherId = voucherId, OrderId = order.Id, DiscountAmount = 10000 });
            // An explicit final zero invoice is valid. A 20k invoice is also fully
            // covered by the customer's 20k contribution, so platform cost is zero.
            db.Add(new ShippingCharge { ShipmentId = data.Shipment.Id, StoreId = f.Shop.Id, Payer = "PLATFORM", Kind = "OUTBOUND", EstimatedAmount = 30000,
                ActualAmount = actualFee, ActualConfirmedAt = DateTimeOffset.UtcNow, Reference = "estimate:" + data.Shipment.Id });
            await db.SaveChangesAsync(); await ExpireWalletRegressionVoucher(db, voucherId);

            var overview = await new PlatformWalletService(f.Repo).OverviewAsync(f.Admin.Id, WalletRegressionToday, WalletRegressionToday, default);
            Assert.Equal(0, overview.Period.Cost);
            Assert.Equal(0, overview.Held);
            Assert.Equal(1000000, overview.Available);
        });
    }

    [Fact]
    public async Task PlatformWalletReturnedUnpaidCodOrderDoesNotKeepMerchandiseVoucherExposure()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 1000000);
            var voucherId = await IssueWalletRegressionVoucher(f, "WRRETURNEDCOD");
            var data = await f.Add("WR-RETURNED-UNPAID-COD", 0, "COD", paid: false, earnings: false);
            var order = await db.Orders.SingleAsync(o => o.Id == data.Order.Id);
            order.CheckoutGroupId = order.Id; order.Status = "RETURNED"; order.DeliveredAt = null; order.ProtectionExpiresAt = null;
            order.DiscountAmount = 20000; order.TotalAmount = 80000;
            (await db.Payments.SingleAsync(p => p.OrderId == order.Id)).Amount = 80000;
            var item = await db.Set<OrderItem>().SingleAsync(i => i.OrderId == order.Id);
            item.DiscountAmount = 20000; item.PlatformVoucherSubsidy = 20000; item.TotalPrice = 80000;
            var seller = await db.Set<SellerOrder>().SingleAsync(s => s.OrderId == order.Id); seller.Status = "RETURNED";
            var shipment = await db.Shipments.SingleAsync(s => s.Id == data.Shipment.Id);
            shipment.Status = "returned"; shipment.DeliveredAt = null; shipment.ShippedAt = DateTimeOffset.UtcNow.AddHours(-1); shipment.CollectedCodAmount = 0;
            db.Add(new VoucherUsage { VoucherId = voucherId, OrderId = order.Id, UserId = f.Buyer.Id, DiscountAmount = 20000, Status = "APPLIED", CreatedAt = DateTimeOffset.UtcNow });
            db.Add(new OrderVoucherApplication { VoucherId = voucherId, OrderId = order.Id, DiscountAmount = 20000 });
            await db.SaveChangesAsync(); await ExpireWalletRegressionVoucher(db, voucherId);

            var overview = await new PlatformWalletService(f.Repo).OverviewAsync(f.Admin.Id, WalletRegressionToday, WalletRegressionToday, default);
            Assert.Equal(0, overview.Period.Cost);
            Assert.Equal(0, overview.Held);
            Assert.Equal(1000000, overview.Available);
        });
    }

    [Fact]
    public async Task PlatformWalletCancellationBeforeCarrierCreationKeepsOnlyReusableVoucherBudget()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize(platformCapital: 1000000);
            var voucherId = await IssueWalletRegressionVoucher(f, "WRCANCELQUOTE", "SHIPPING", 10000);
            var data = await f.Add("WR-CANCEL-BEFORE-CARRIER", 0, "COD", paid: false, earnings: false);
            var order = await db.Orders.SingleAsync(o => o.Id == data.Order.Id);
            order.CheckoutGroupId = order.Id; order.Status = "CANCELLED"; order.CancelledAt = DateTimeOffset.UtcNow; order.DeliveredAt = null; order.ProtectionExpiresAt = null;
            order.ShippingFee = 30000; order.ShippingDiscountAmount = 10000; order.TotalAmount = 120000;
            (await db.Payments.SingleAsync(p => p.OrderId == order.Id)).Amount = 120000;
            var shipment = await db.Shipments.SingleAsync(s => s.Id == data.Shipment.Id);
            shipment.Status = "CANCELLED"; shipment.TrackingCode = ""; shipment.CreationAttempts = 0; shipment.DeliveredAt = null; shipment.ShippedAt = null;
            (await db.Set<SellerOrder>().SingleAsync(s => s.OrderId == order.Id)).Status = "CANCELLED";
            db.Add(new VoucherUsage { VoucherId = voucherId, OrderId = order.Id, UserId = f.Buyer.Id, DiscountAmount = 10000, Status = "RELEASED", CreatedAt = DateTimeOffset.UtcNow });
            db.Add(new OrderVoucherApplication { VoucherId = voucherId, OrderId = order.Id, DiscountAmount = 10000 });
            db.Add(new ShippingCharge { ShipmentId = shipment.Id, StoreId = f.Shop.Id, Payer = "PLATFORM", EstimatedAmount = 30000, Reference = "estimate:" + shipment.Id });
            await db.SaveChangesAsync();

            var overview = await new PlatformWalletService(f.Repo).OverviewAsync(f.Admin.Id, WalletRegressionToday, WalletRegressionToday, default);
            // The offer is still active and reusable, so its 10k program budget
            // remains. The cancelled shipment must contribute no additional hold.
            Assert.Equal(10000, overview.Held);
            Assert.Equal(990000, overview.Available);
            Assert.DoesNotContain(overview.Holds, h => h.Kind == "SHIPPING");
            Assert.Equal(10000, Assert.Single(overview.Holds, h => h.Kind == "VOUCHER").Amount);
        });
    }
}
