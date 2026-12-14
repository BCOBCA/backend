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
    [InlineData(false, 10000)]
    [InlineData(false, 4000)]
    [InlineData(true, 10000)]
    public async Task CommerceRecoveryRefundReclaimsTransferredAffiliateMoneyBeforeCreatingDebt(bool legacy, decimal remaining)
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var affiliate = await WaitingAffiliateAsync(db, f);
            var data = await f.Add("COMMERCE-RECOVERY", 3, earnings: false);
            var profile = await db.AffiliateProfiles.SingleAsync();
            (await db.AffiliateWallets.SingleAsync()).AvailableBalance = 10000;
            db.Add(new AffiliateCommission { AffiliateProfileId = profile.Id, OrderItemId = data.Item.Id, CommissionAmount = 10000,
                BaseAmount = 100000, CommissionRate = .1m, Status = "APPROVED", ApprovedAt = DateTimeOffset.UtcNow, CreatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            await new UserWalletService(f.Repo, f.Config).TransferAffiliateAsync(affiliate.Id, "recovery-transfer", new(10000), default);
            if (remaining < 10000)
            {
                await using var tx = await f.Repo.BeginTransactionAsync(default);
                var wallet = await UserWalletLedger.GetOrCreateAsync(f.Repo, affiliate.Id, default);
                UserWalletLedger.Debit(f.Repo, wallet, 10000 - remaining, "ORDER_DEBIT", "Test", Guid.NewGuid());
                await f.Repo.SaveChangesAsync(); await tx.CommitAsync();
            }
            Guid id;
            if (legacy)
            {
                var refund = new Refund { PaymentId = data.Payment.Id, Amount = 100000, Destination = "USER_WALLET", Mode = "LEGACY_FULL",
                    Status = "APPROVED", Reason = "Hoàn toàn bộ đơn kiểm thử", IdempotencyKey = "legacy-recovery", CreatedAt = DateTimeOffset.UtcNow };
                db.Add(refund); await db.SaveChangesAsync(); id = refund.Id;
            }
            else
            {
                id = await f.Cases.RequestAsync(f.Buyer.Id, data.Order.Id, "recovery-refund", new("Hoàn sản phẩm giao sai", "REFUND_ONLY", [], [f.ReturnProof()]), default);
                await f.Cases.DecideAsync(f.Owner.Id, f.Shop.Id, id, new("ACCEPT", "Xác nhận hoàn tiền khách", []), default);
            }
            await f.Refunds.SetRefundStatusAsync(f.Admin.Id, id, new("COMPLETED", "", false, "Hoàn tiền về ví khách hàng"), default);
            db.ChangeTracker.Clear();
            await f.Refunds.SetRefundStatusAsync(f.Admin.Id, id, new("COMPLETED", "", false, "Lặp lại xác nhận hoàn tiền"), default);
            db.ChangeTracker.Clear();
            Assert.Equal(0, await db.Set<UserWallet>().Where(w => w.UserId == affiliate.Id).Select(w => w.AvailableBalance).SingleAsync());
            Assert.Equal(10000 - remaining, await db.AffiliateWallets.Select(w => w.DebtBalance).SingleAsync());
            Assert.Equal(-remaining, Assert.Single(await db.Set<UserWalletTransaction>().Where(t => t.Type == "AFFILIATE_RECOVERY_DEBIT").ToArrayAsync()).Amount);
            Assert.Equal(100000, await db.Set<UserWallet>().Where(w => w.UserId == f.Buyer.Id).Select(w => w.AvailableBalance).SingleAsync());
            var service = new UserWalletService(f.Repo, f.Config);
            Assert.Empty((await service.TransactionsAsync(affiliate.Id, new(), default, transactionType: "refund")).Items);
            Assert.Equal(-remaining, Assert.Single((await service.TransactionsAsync(affiliate.Id, new(), default, transactionType: "recovery")).Items).Amount);
            Assert.Single((await service.HistoryAsync(affiliate.Id, new(), default, direction: "out")).Items, e => e.Type == "AFFILIATE_RECOVERY_DEBIT");
        });
    }

    [Fact]
    public async Task CommerceRecoveryPointsExcludeRefundedPayOsOverpayment()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var data = await f.Add("COMMERCE-POINTS", 3, "PAYOS", earnings: false, quantity: 10);
            await using (var tx = await f.Repo.BeginTransactionAsync(default))
            {
                await f.Finance.AccrueOrderAsync(data.Order.Id, default); await tx.CommitAsync();
            }
            var receipt = new OnlineBankReceipt { PaymentId = data.Payment.Id, UserId = f.Buyer.Id, CheckoutGroupId = data.Order.Id,
                BankReference = "commerce-overpayment", Amount = 20000, BankOccurredAt = DateTimeOffset.UtcNow, PostedAt = DateTimeOffset.UtcNow };
            db.Add(receipt); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            await using (var tx = await f.Repo.BeginTransactionAsync(default))
            {
                await OnlineBankFunds.ReserveUnallocatedAsync(f.Repo, data.Order.Id, f.Buyer.Id, data.Order.Id, default); await tx.CommitAsync();
            }
            var excessId = await db.Refunds.Where(r => r.Mode == "UNALLOCATED_PAYMENT").Select(r => r.Id).SingleAsync();
            await f.Refunds.SetRefundStatusAsync(f.Admin.Id, excessId, new("APPROVED", Reason: "Đã xác minh tiền chuyển dư"), default);
            await f.Refunds.SetRefundStatusAsync(f.Admin.Id, excessId, new("COMPLETED", Reason: "Hoàn tiền dư về ví khách hàng"), default);
            var id = await f.Cases.RequestAsync(f.Buyer.Id, data.Order.Id, "points-return", new("Trả một sản phẩm giao sai", "REFUND_ONLY", [new(data.Item.Id, 1)], [f.ReturnProof()]), default);
            await f.Cases.DecideAsync(f.Owner.Id, f.Shop.Id, id, new("ACCEPT", "Đồng ý hoàn một sản phẩm", []), default);
            await f.Refunds.SetRefundStatusAsync(f.Admin.Id, id, new("COMPLETED", Reason: "Hoàn tiền sản phẩm về ví"), default);
            db.ChangeTracker.Clear();
            Assert.Equal(1, await db.Refunds.Where(r => r.Id == id).Select(r => r.ReversedPoints).SingleAsync());
            Assert.Equal(9, await db.UserMemberships.Where(m => m.UserId == f.Buyer.Id).Select(m => m.LifetimeEarnedPoints).SingleAsync());
            Assert.Equal(90000, await db.UserMemberships.Where(m => m.UserId == f.Buyer.Id).Select(m => m.TotalQualifiedSpend).SingleAsync());
            var rest = await f.Cases.RequestAsync(f.Buyer.Id, data.Order.Id, "points-return-rest", new("Trả phần hàng còn lại", "REFUND_ONLY", [new(data.Item.Id, 9)], [f.ReturnProof()]), default);
            await f.Cases.DecideAsync(f.Owner.Id, f.Shop.Id, rest, new("ACCEPT", "Đồng ý hoàn phần hàng còn lại", []), default);
            await f.Refunds.SetRefundStatusAsync(f.Admin.Id, rest, new("COMPLETED", Reason: "Hoàn phần hàng còn lại về ví"), default);
            Assert.Equal(10, await db.Refunds.SumAsync(r => r.ReversedPoints));
            Assert.Equal(0, await db.UserMemberships.Where(m => m.UserId == f.Buyer.Id).Select(m => m.LifetimeEarnedPoints).SingleAsync());
        });
    }

    [Fact]
    public async Task CommerceRecoveryWalletCheckoutCannotSpendAffiliateDebtReserve()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var profile = new AffiliateProfile { UserId = f.Buyer.Id, AffiliateCode = "DEBT-CHECKOUT", Status = "ACTIVE" };
            var address = new UserAddress { UserId = f.Buyer.Id, RecipientName = "Buyer", Phone = "0901234567", ProvinceCode = "79", WardCode = "001", AddressLine = "Test address" };
            var cart = new Cart { UserId = f.Buyer.Id, CreatedAt = DateTimeOffset.UtcNow };
            db.AddRange(profile, address, cart, new AffiliateWallet { AffiliateProfileId = profile.Id, DebtBalance = 100000 },
                new UserWallet { UserId = f.Buyer.Id, AvailableBalance = 150000 },
                new CartItem { CartId = cart.Id, ProductId = f.Product.Id, VariantId = f.Variant.Id, Quantity = 1, IsSelected = true, CreatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var orders = TestOrders.Create(f.Repo, f.Config, f.Finance);
            await Assert.ThrowsAsync<BusinessException>(() => orders.CheckoutAsync(f.Buyer.Id, "debt-checkout-denied", new(address.Id, "WALLET"), default));
            db.ChangeTracker.Clear(); Assert.Empty(await db.Orders.ToArrayAsync());
            (await db.AffiliateWallets.SingleAsync()).DebtBalance = 49000; await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            await orders.CheckoutAsync(f.Buyer.Id, "debt-checkout-allowed", new(address.Id, "WALLET"), default);
            Assert.Equal(50000, await db.Set<UserWallet>().Select(w => w.AvailableBalance).SingleAsync());
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CommerceRecoveryWithdrawalCanUseOnlyFundsAboveAffiliateDebt(bool debtIncreasesAfterHold)
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var affiliate = await WaitingAffiliateAsync(db, f);
            (await db.AffiliateWallets.SingleAsync()).DebtBalance = 100000;
            db.Add(new UserWallet { UserId = affiliate.Id, AvailableBalance = 150000 });
            var settings = await db.Set<WithdrawalConfiguration>().SingleAsync(); settings.FeeAmount = 0; settings.MinimumAmount = 1; settings.MaximumAmount = 1000000;
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var service = new UserWalletService(f.Repo, f.Config);
            await Assert.ThrowsAsync<BusinessException>(() => service.WithdrawAsync(affiliate.Id, "debt-withdraw-denied", new(50001, "VCB", "123456789", "AFFILIATE TEST"), default));
            db.ChangeTracker.Clear();
            var id = await service.WithdrawAsync(affiliate.Id, "debt-withdraw-allowed", new(50000, "VCB", "123456789", "AFFILIATE TEST"), default);
            if (debtIncreasesAfterHold)
            {
                (await db.AffiliateWallets.SingleAsync()).DebtBalance = 100001;
                await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            }
            await f.Finance.SetWithdrawalStatusAsync(f.Admin.Id, id, new("APPROVED"), default);
            await f.Finance.SaveWithdrawalProofAsync(f.Admin.Id, id, new("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jp1sAAAAASUVORK5CYII=", "image/png"), default);
            if (debtIncreasesAfterHold)
            {
                await Assert.ThrowsAsync<BusinessException>(() => f.Finance.SetWithdrawalStatusAsync(f.Admin.Id, id, new("PAID", "COMMERCE-DEBT-PAYOUT"), default));
                db.ChangeTracker.Clear();
                Assert.Equal(100000, await db.Set<UserWallet>().Select(w => w.AvailableBalance).SingleAsync());
                Assert.Equal("APPROVED", await db.AffiliateWithdrawals.Where(w => w.Id == id).Select(w => w.Status).SingleAsync());
                return;
            }
            await f.Finance.SetWithdrawalStatusAsync(f.Admin.Id, id, new("PAID", "COMMERCE-DEBT-PAYOUT"), default);
            Assert.Equal(100000, await db.Set<UserWallet>().Select(w => w.AvailableBalance).SingleAsync());
            Assert.Equal("PAID", await db.AffiliateWithdrawals.Where(w => w.Id == id).Select(w => w.Status).SingleAsync());
        });
    }
}
