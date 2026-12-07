using BCOBCA.BLL.Common;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task AffiliateWalletHistoryProjectsOwnedLifecycleAndTransfersWithoutDuplicateLedgerRows()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var affiliate = await AddProductAffiliate(db, "HISTORY-OWNER");
            async Task<Guid> Add(string code, string status, int days, string? commissionStatus = null, decimal reversed = 0, decimal recovery = 0)
            {
                var data = await f.Add(code, days, earnings: false);
                var order = await db.Orders.SingleAsync(o => o.Id == data.Order.Id);
                var item = await db.OrderItems.SingleAsync(i => i.Id == data.Item.Id);
                var shipment = await db.Shipments.SingleAsync(s => s.Id == data.Shipment.Id);
                order.Status = status;
                if (status is "PENDING" or "SHIPPING" or "CANCELLED")
                {
                    order.DeliveredAt = null; shipment.DeliveredAt = null; shipment.Status = status;
                }
                item.AffiliateProfileIdSnapshot = affiliate.Profile.Id;
                item.AffiliatePolicyVersion = "PRODUCT_AFFILIATE_V2";
                item.AffiliateCommissionRateSnapshot = .1m; item.AffiliateShopRateSnapshot = .1m; item.AffiliateShopAmountSnapshot = 10000; item.AffiliateBaseSnapshot = 100000;
                item.AffiliateCommissionAmountSnapshot = 10000; item.AffiliateCapturedAt = data.Order.CreatedAt;
                if (commissionStatus != null)
                {
                    var commission = new AffiliateCommission { AffiliateProfileId = affiliate.Profile.Id, OrderItemId = data.Item.Id, CommissionAmount = 10000, ShopCommissionAmount = 10000, ReversedShopAmount = reversed, CommissionRate = .1m, BaseAmount = 100000, Status = commissionStatus, ReversedAmount = reversed, CreatedAt = data.Order.CreatedAt, PolicyVersion = "PRODUCT_AFFILIATE_V2" };
                    db.Add(commission);
                    db.Add(new AffiliateWalletTransaction { WalletId = affiliate.Wallet.Id, ReferenceType = "Commission", ReferenceId = commission.Id, Type = "PENDING_CREDIT", Amount = 10000, BalanceAfter = 10000, CreatedAt = data.Order.CreatedAt });
                    if (commissionStatus is "APPROVED" or "PAID")
                    {
                        commission.ApprovedAt = DateTimeOffset.UtcNow;
                        db.AddRange(new AffiliateWalletTransaction { WalletId = affiliate.Wallet.Id, ReferenceType = "Commission", ReferenceId = commission.Id, Type = "PENDING_DEBIT", Amount = -10000, BalanceAfter = 0 },
                            new AffiliateWalletTransaction { WalletId = affiliate.Wallet.Id, ReferenceType = "Commission", ReferenceId = commission.Id, Type = "CREDIT", Amount = 10000, BalanceAfter = 10000 });
                        if (recovery > 0) db.Add(new AffiliateWalletTransaction { WalletId = affiliate.Wallet.Id, ReferenceType = "Commission", ReferenceId = commission.Id, Type = "RECOVERY_DEBIT", Amount = -recovery, BalanceAfter = 0 });
                    }
                }
                await db.SaveChangesAsync(); return data.Item.Id;
            }
            var awaitingDelivery = await Add("HISTORY-SHIPPING", "SHIPPING", 0);
            var waitingWindow = await Add("HISTORY-WINDOW", "DELIVERED", 1, "PENDING");
            var overdue = await Add("HISTORY-STILL-PENDING", "DELIVERED", 8, "PENDING");
            var credited = await Add("HISTORY-CREDITED", "COMPLETED", 8, "APPROVED");
            var partial = await Add("HISTORY-PARTIAL", "COMPLETED", 8, "PAID", reversed: 5000);
            var recovered = await Add("HISTORY-RECOVERY", "COMPLETED", 8, "APPROVED", recovery: 10000);
            var cancelled = await Add("HISTORY-CANCELLED", "CANCELLED", 0);
            var failed = await Add("HISTORY-REVERSED", "REFUNDED", 1, "REVERSED", reversed: 10000);
            (await db.AffiliateWallets.SingleAsync(w => w.Id == affiliate.Wallet.Id)).AvailableBalance = 50000;
            db.Add(new AffiliateWalletTransaction { WalletId = affiliate.Wallet.Id, Type = "DEBIT", Amount = -500, BalanceAfter = 50000, ReferenceType = "Withdrawal", ReferenceId = Guid.NewGuid() });
            await db.SaveChangesAsync();
            var transfer = await new UserWalletService(f.Repo, f.Config).TransferAffiliateAsync(affiliate.User.Id, "history-transfer", new(2000), default);
            var history = await f.Finance.WalletHistoryAsync(affiliate.User.Id, new(PageSize: 20), default);
            Assert.Equal(9, history.TotalItems); Assert.Equal(9, history.Items.Select(x => x.Id).Distinct().Count());
            foreach (var id in new[] { awaitingDelivery, waitingWindow, overdue }) Assert.Equal("PENDING", Assert.Single(history.Items, x => x.Id == id).Status);
            Assert.Equal("SUCCESS", Assert.Single(history.Items, x => x.Id == credited).Status);
            Assert.Equal(5000, Assert.Single(history.Items, x => x.Id == partial).Amount);
            Assert.Equal(0, Assert.Single(history.Items, x => x.Id == recovered).Amount);
            foreach (var id in new[] { cancelled, failed }) Assert.Equal("FAILED", Assert.Single(history.Items, x => x.Id == id).Status);
            Assert.Equal(-2000, Assert.Single(history.Items, x => x.Id == transfer).Amount);
            Assert.Equal(48000, (await db.AffiliateWallets.SingleAsync()).AvailableBalance);
            foreach (var (kind, count) in new[] { ("pending", 3), ("credited", 3), ("failed", 2), ("transfer", 1) })
            {
                var filtered = await f.Finance.WalletHistoryAsync(affiliate.User.Id, new(PageSize: 1), default, kind: kind);
                Assert.Equal(count, filtered.TotalItems); Assert.Single(filtered.Items);
            }
            var firstPage = await f.Finance.WalletHistoryAsync(affiliate.User.Id, new(PageSize: 2), default);
            var secondPage = await f.Finance.WalletHistoryAsync(affiliate.User.Id, new(Page: 2, PageSize: 2), default);
            Assert.Equal(2, secondPage.Items.Count);
            Assert.Empty(firstPage.Items.Select(x => x.Id).Intersect(secondPage.Items.Select(x => x.Id)));
            Assert.Single((await f.Finance.WalletHistoryAsync(affiliate.User.Id, new(Search: "HISTORY-SHIPPING"), default)).Items);
            var other = await AddProductAffiliate(db, "HISTORY-OTHER");
            Assert.Empty((await f.Finance.WalletHistoryAsync(other.User.Id, new(), default)).Items);
            await Assert.ThrowsAsync<BusinessException>(() => f.Finance.WalletHistoryAsync(affiliate.User.Id, new(), default, kind: "withdrawal"));
            await Assert.ThrowsAsync<BusinessException>(() => f.Finance.WalletHistoryAsync(affiliate.User.Id, new(), default, period: "invalid"));
        });
    }
}
