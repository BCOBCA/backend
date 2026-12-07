using BCOBCA.BLL.Common;
using BCOBCA.BLL.Interfaces;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task PaidCancellationRequiresCarrierConfirmationAndRefundsUserWalletOnce()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);
            var f = new Fixture(db); await f.Initialize();
            var data = await f.Add("PAID-CANCEL", 0, "PAYOS", earnings: false);
            var order = await db.Orders.SingleAsync(); order.Status = "PENDING"; order.DeliveredAt = null; order.ProtectionExpiresAt = null;
            (await db.Payments.SingleAsync()).ProviderReference = "intent-reference";
            var shipment = await db.Set<Shipment>().SingleAsync(); shipment.Status = "ready_to_pick"; shipment.DeliveredAt = null;
            var variant = await db.Set<ProductVariant>().SingleAsync(); variant.ReservedQuantity = 1;
            db.Add(new InventoryReservation { OrderId = order.Id, VariantId = variant.Id, Quantity = 1, Status = "HELD", CreatedAt = DateTimeOffset.UtcNow, ExpiresAt = DateTimeOffset.UtcNow.AddHours(1) });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var carrier = new CancellationGateway();
            var orders = new OrderService(f.Repo, f.Config, f.Finance, new NoQuote(), carrier);
            await Assert.ThrowsAsync<BusinessException>(() => orders.CancelAsync(Guid.NewGuid(), data.Order.Id, new(OrderCancellationReasons.BuyerChoices[0]), default));
            Assert.Equal(0, carrier.Calls);
            await Assert.ThrowsAsync<BusinessException>(() => orders.CancelAsync(f.Buyer.Id, data.Order.Id, new(OrderCancellationReasons.BuyerChoices[0]), default));
            db.ChangeTracker.Clear();
            Assert.Equal("PENDING", (await db.Orders.SingleAsync()).Status); Assert.Empty(await db.Refunds.ToArrayAsync());
            Assert.Equal(1, (await db.Set<ProductVariant>().SingleAsync()).ReservedQuantity);
            carrier.Confirmed = true;
            await orders.CancelAsync(f.Buyer.Id, data.Order.Id, new(OrderCancellationReasons.BuyerChoices[0]), default); db.ChangeTracker.Clear();
            await orders.CancelAsync(f.Buyer.Id, data.Order.Id, new(OrderCancellationReasons.BuyerChoices[0]), default); db.ChangeTracker.Clear();
            var refund = await db.Refunds.SingleAsync();
            Assert.Equal("COMPLETED", refund.Status); Assert.Equal("USER_WALLET",refund.Destination); Assert.Equal("CANCELLATION", refund.Mode); Assert.Equal(100000, refund.Amount);
            Assert.Equal("REFUNDED", (await db.Payments.SingleAsync()).Status); Assert.Equal("CANCELLED", (await db.Orders.SingleAsync()).Status);
            Assert.Empty(await db.PaymentTransactions.ToArrayAsync()); Assert.Empty(await db.Set<ShopLedgerEntry>().ToArrayAsync());
            Assert.Equal(20, (await db.Set<ProductVariant>().SingleAsync()).StockQuantity); Assert.Equal(0, (await db.Set<ProductVariant>().SingleAsync()).ReservedQuantity);
            Assert.Equal(f.BuyerAccount.Id, (await db.Set<OrderStatusHistory>().SingleAsync()).ChangedByAccountId);
            var gateway = new LogicGateway("PAYOS") { RefundResult = new("SUCCEEDED", "cancel-refund", DateTimeOffset.UtcNow,100000) };
            await Assert.ThrowsAsync<BusinessException>(() => new OnlinePaymentService(f.Repo, f.Finance, [gateway], f.Refunds).RefundAsync(f.Admin.Id, refund.Id, false, default)); db.ChangeTracker.Clear();
            Assert.Equal("CANCELLED", (await db.Orders.SingleAsync()).Status); Assert.Equal("REFUNDED", (await db.Payments.SingleAsync()).Status);
            Assert.Empty(await db.PaymentTransactions.ToArrayAsync()); Assert.Equal(100000,(await db.Set<UserWallet>().SingleAsync()).AvailableBalance); Assert.Single(await db.Set<UserWalletTransaction>().Where(t=>t.Type=="REFUND_CREDIT").ToArrayAsync()); Assert.Empty(await db.Set<SellerSettlement>().ToArrayAsync());
        });
    }

    [Fact]
    public async Task VerifiedLateCaptureAfterCancellationCreatesOneRefundAndNeverRevivesOrder()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var data = await f.Add("LATE-CAPTURE-CANCEL", 0, "MOMO", paid: false, earnings: false);
            var order = await db.Orders.SingleAsync(); order.Status = "CANCELLED"; order.DeliveredAt = null;
            (await db.Payments.SingleAsync()).ProviderReference = "intent-reference"; await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var gateway = new LogicGateway("MOMO") { Event = new(data.Payment.Id, "intent-reference", "late-capture", "late-capture-txn", 100000, "VND", "CAPTURED", DateTimeOffset.UtcNow) };
            var service = new OnlinePaymentService(f.Repo, f.Finance, [gateway], f.Refunds);
            await service.NotifyAsync("MOMO", "verified", new Dictionary<string, string>(), default); db.ChangeTracker.Clear();
            await service.NotifyAsync("MOMO", "verified", new Dictionary<string, string>(), default); db.ChangeTracker.Clear();
            Assert.Equal("CANCELLED", (await db.Orders.SingleAsync()).Status); Assert.Equal("CANCELLATION", (await db.Refunds.SingleAsync()).Mode);
            Assert.Single(await db.PaymentTransactions.ToArrayAsync()); Assert.Empty(await db.Set<ShopLedgerEntry>().ToArrayAsync()); Assert.Equal("REFUNDED",(await db.Payments.SingleAsync()).Status); Assert.Equal("COMPLETED",(await db.Refunds.SingleAsync()).Status); Assert.Equal(100000,(await db.Set<UserWallet>().SingleAsync()).AvailableBalance); Assert.Single(await db.Set<UserWalletTransaction>().ToArrayAsync());
        });
    }

    private sealed class CancellationGateway : IShipmentCancellationService
    {
        public bool Confirmed; public int Calls;
        public Task CancelAsync(int shopId, string trackingCode, CancellationToken ct)
        {
            Calls++; if (!Confirmed) throw new BusinessException("Chưa xác minh được việc hủy vận đơn.", 503);
            Assert.Equal(123, shopId); Assert.Equal("PAID-CANCEL", trackingCode); return Task.CompletedTask;
        }
    }
    private sealed class NoQuote : IShippingQuoteService
    {
        public Task<ShippingQuoteResult> QuoteAsync(UserAddress? address, IReadOnlyList<OrderItem> lines, CancellationToken ct) => throw new InvalidOperationException();
    }
}
