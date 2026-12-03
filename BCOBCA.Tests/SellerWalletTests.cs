using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace BCOBCA.Tests;

public sealed class SellerWalletTests
{
    [Fact]
    public void SevenDaysIsAnExactExclusiveReturnDeadlineAndInclusiveAvailability()
    {
        var delivered = new DateTimeOffset(2026,11,1,10,30,0,TimeSpan.Zero);
        var deadline = delivered.AddDays(7);
        Assert.True(SellerWalletRules.InReturnWindow(delivered,deadline.AddTicks(-1)));
        Assert.False(SellerWalletRules.IsAvailable(delivered,deadline.AddTicks(-1),false));
        Assert.False(SellerWalletRules.InReturnWindow(delivered,deadline));
        Assert.True(SellerWalletRules.IsAvailable(delivered,deadline,false));
        Assert.False(SellerWalletRules.IsAvailable(delivered,deadline,true));
        Assert.False(SellerWalletRules.InReturnWindow(null,deadline));
        Assert.False(SellerWalletRules.IsAvailable(null,deadline,false));
        Assert.False(SellerWalletRules.InReturnWindow(delivered,delivered.AddSeconds(-1)));
    }

    [Fact]
    public async Task WalletAndReturnsAreScopedIdempotentAndKeepDisputedMoneyHeld()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);
            var owner = new Account { Email = "wallet-owner@example.test",Status = 1 };
            var other = new Account { Email = "wallet-other@example.test",Status = 1 };
            var buyerAccount = new Account { Email = "wallet-buyer@example.test",Status = 1 };
            var buyer = new User { AccountId = buyerAccount.Id,FullName = "Buyer",ReferralCode = "WALLET7" };
            var shop = new Store { OwnerAccountId = owner.Id,Name = "Wallet shop",Slug = "wallet-shop",StoreType = 1,Status = 1 };
            var otherShop = new Store { OwnerAccountId = other.Id,Name = "Other shop",Slug = "wallet-other",StoreType = 1,Status = 1 };
            var brand = new Brand { OwnerAccountId = owner.Id,Name = "Wallet brand",Slug = "wallet-brand",Status = 1 };
            var category = new Category { Name = "Wallet",Slug = "wallet",IsActive = true };
            var product = new Product { BrandId = brand.Id,StoreId = shop.Id,CategoryId = category.Id,Name = "Wallet item",SKU = "WALLET",Slug = "wallet-item",BasePrice = 100000,Status = 1 };
            db.AddRange(owner,other,buyerAccount,buyer,shop,otherShop,brand,category,product);
            // PostgreSQL timestamps retain microseconds rather than 100ns ticks.
            var timestamp = DateTimeOffset.UtcNow;
            var now = timestamp.AddTicks(-(timestamp.Ticks % 10));
            db.Add(new UserMembership { UserId = buyer.Id,TierId = await db.Set<MembershipTier>().Select(t => t.Id).FirstAsync(),MemberCode = "WALLET-MEMBER",JoinedAt = now });
            (Order Order,Payment Payment,SellerSettlement Settlement,Shipment Shipment) Add(string code,int days,Guid shopId,string status = "PENDING")
            {
                var delivered = now.AddDays(-days);
                var order = new Order { UserId = buyer.Id,OrderCode = code,Status = "COMPLETED",PaymentStatus = "PAID",Subtotal = 100000,TotalAmount = 100000,IdempotencyKey = code,CreatedAt = delivered.AddDays(-2),CompletedAt = delivered };
                var payment = new Payment { OrderId = order.Id,PaymentMethod = "COD",Amount = 100000,Currency = "VND",Status = "PAID",PaidAt = delivered,CreatedAt = order.CreatedAt };
                var seller = new SellerOrder { OrderId = order.Id,StoreId = shopId,BrandId = brand.Id,TotalAmount = 100000,Subtotal = 100000,Status = "COMPLETED",CreatedAt = order.CreatedAt };
                var settlement = new SellerSettlement { SellerOrderId = seller.Id,StoreId = shopId,BrandId = brand.Id,GrossAmount = 100000,FeeAmount = 5000,NetAmount = 95000,Status = status,CreatedAt = delivered,PaidAmount = status == "PAID" ? 95000 : 0 };
                var shipment = new Shipment { OrderId = order.Id,Carrier = "GHN",TrackingCode = code,Status = "DELIVERED",DeliveredAt = delivered };
                db.AddRange(order,payment,seller,settlement,shipment,new OrderItem { OrderId = order.Id,StoreId = shopId,BrandId = brand.Id,ProductId = product.Id,ProductName = product.Name,SKU = code,Quantity = 1,UnitPrice = 100000,TotalPrice = 100000 });
                db.Add(new CarrierCodCollection{ShipmentId=shipment.Id,Amount=100000,CollectedAt=delivered});
                return (order,payment,settlement,shipment);
            }
            var mature = Add("WALLET-READY",8,shop.Id);
            var pending = Add("WALLET-WAIT",3,shop.Id);
            var disputed = Add("WALLET-RETURN",9,shop.Id);
            var paid = Add("WALLET-PAID",10,shop.Id,"PAID");
            Add("WALLET-OTHER",10,otherShop.Id);
            var missing = Add("WALLET-MISSING",3,shop.Id); missing.Order.CompletedAt = null;missing.Shipment.DeliveredAt = null;
            // A repeat provider callback has a newer timestamp; the first verified event must win.
            mature.Shipment.DeliveredAt = now.AddDays(-1);
            db.Add(new ShipmentEvent { ShipmentId = mature.Shipment.Id,Type = "switch_status",Status = "delivered",OccurredAt = now.AddDays(-8) });
            var activeReturn = new Refund { PaymentId = disputed.Payment.Id,Amount = 100000,Reason = "Trả hàng",Status = "PENDING",IdempotencyKey = "wallet-active",RequestHash = "active",CreatedAt = now.AddDays(-5) };
            var paidRefund = new Refund { PaymentId = paid.Payment.Id,Amount = 100000,Reason = "Legacy paid refund",Status = "COMPLETED",IdempotencyKey = "wallet-paid-refund",RequestHash = "paid",CreatedAt = now.AddDays(-4) };
            db.AddRange(activeReturn,paidRefund,new SellerSettlementAdjustment { SellerSettlementId = paid.Settlement.Id,RefundId = paidRefund.Id,Amount = 20000,RemainingAmount = 20000,Status = "OPEN",CreatedAt = now.AddDays(-3) });
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var repo = new CommerceStore(db);var service = new SellerWalletService(repo);
            var wallet = await service.WalletAsync(owner.Id,shop.Id,new(PageSize: 10),default);
            Assert.Equal(0,wallet.Summary.AvailableBalance);Assert.Equal(380000,wallet.Summary.PendingBalance);Assert.Equal(0,wallet.Summary.OffsetAmount);Assert.Equal(20000,wallet.Summary.DebtBalance);
            Assert.Equal(5,wallet.Entries.TotalItems);
            Assert.Equal("RETURN_HOLD",Assert.Single(wallet.Entries.Items,r => r.OrderId == disputed.Order.Id).Status);
            Assert.Equal(now.AddDays(-8),Assert.Single(wallet.Entries.Items,r => r.OrderId == mature.Order.Id).DeliveredAt);
            Assert.Equal(wallet.Summary.AvailableBalance,(await service.WalletAsync(owner.Id,shop.Id,new(),default)).Summary.AvailableBalance);
            Assert.Equal(6,await db.Set<SellerSettlement>().CountAsync());
            await Assert.ThrowsAsync<BusinessException>(() => service.WalletAsync(other.Id,shop.Id,new(),default));
            Assert.True((await service.BuyerReturnWindowAsync(buyer.Id,pending.Order.Id,default)).CanRequestReturn);
            Assert.False((await service.BuyerReturnWindowAsync(buyer.Id,mature.Order.Id,default)).CanRequestReturn);
            await Assert.ThrowsAsync<BusinessException>(() => service.BuyerReturnWindowAsync(Guid.NewGuid(),pending.Order.Id,default));
            var returns = await service.ReturnsAsync(owner.Id,shop.Id,disputed.Order.Id,new(),default);
            Assert.Equal(activeReturn.Id,Assert.Single(returns.Items).Id);
            Assert.Empty((await service.ReturnsAsync(other.Id,otherShop.Id,null,new(),default)).Items);
            var refunds = new RefundSettlementService(repo);
            await Assert.ThrowsAsync<BusinessException>(() => refunds.RequestRefundAsync(buyer.Id,mature.Order.Id,"expired-wallet",new("Đã quá hạn"),default));
            var requestId = await refunds.RequestRefundAsync(buyer.Id,pending.Order.Id,"wallet-new-return",new("Trả hàng trong 7 ngày"),default);
            Assert.Equal(requestId,await refunds.RequestRefundAsync(buyer.Id,pending.Order.Id,"wallet-new-return",new("Trả hàng trong 7 ngày"),default));
            Assert.Equal("RETURN_HOLD",Assert.Single((await service.WalletAsync(owner.Id,shop.Id,new(),default)).Entries.Items,r => r.OrderId == pending.Order.Id).Status);
            // A rejected return releases mature funds; an approved return must still hold them.
            var admin = new Account { Email = "wallet-admin@example.test",Status = 1,Role = "Admin" };
            db.Add(admin);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await refunds.SetRefundStatusAsync(admin.Id,activeReturn.Id,new("REJECTED"),default);
            Assert.Equal(0,(await service.WalletAsync(owner.Id,shop.Id,new(),default)).Summary.AvailableBalance); // No platform receipt or credit has been posted.
            await Assert.ThrowsAsync<BusinessException>(() => refunds.PaySettlementAsync(admin.Id,pending.Settlement.Id,new("too-early"),default));
            db.ChangeTracker.Clear();
            await refunds.SetRefundStatusAsync(admin.Id,requestId,new("APPROVED"),default);
            Assert.Equal("RETURN_HOLD",Assert.Single((await service.WalletAsync(owner.Id,shop.Id,new(),default)).Entries.Items,r => r.OrderId == pending.Order.Id).Status);
            await refunds.SetRefundStatusAsync(admin.Id,requestId,new("COMPLETED","wallet-refund-confirmed"),default);
            Assert.Equal("CANCELLED",Assert.Single((await service.WalletAsync(owner.Id,shop.Id,new(),default)).Entries.Items,r => r.OrderId == pending.Order.Id).Status);
            db.ChangeTracker.Clear();
            var race = Add("WALLET-RACE",3,shop.Id);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await using var staleDb = new ApplicationDbContext(options);
            await using var payoutSnapshot = await staleDb.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            _ = await staleDb.Set<SellerSettlement>().AsNoTracking().SingleAsync(s => s.Id == race.Settlement.Id);
            await refunds.RequestRefundAsync(buyer.Id,race.Order.Id,"wallet-race",new("Yêu cầu trước hạn"),default);
            var conflict = await Assert.ThrowsAnyAsync<Exception>(() => staleDb.Set<SellerSettlement>()
                .Where(s => s.Id == race.Settlement.Id).ExecuteUpdateAsync(update => update.SetProperty(s => s.Status,"PAID")));
            Assert.True(DatabaseConflicts.IsConcurrency(conflict));
            Assert.Equal("PENDING",await db.Set<SellerSettlement>().Where(s => s.Id == race.Settlement.Id).Select(s => s.Status).SingleAsync());
            await payoutSnapshot.RollbackAsync();
            // Direct per-order payouts are disabled; new withdrawal races are covered in MarketplaceFinanceFlowTests.
            var payoutFirst = Add("WALLET-PAYOUT-FIRST",8,shop.Id);await db.SaveChangesAsync();db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<BusinessException>(() => refunds.PaySettlementAsync(admin.Id,payoutFirst.Settlement.Id,new("wallet-payout-confirmed"),default));
            Assert.Equal(0,await db.Set<SellerSettlement>().Where(s => s.Id == payoutFirst.Settlement.Id).Select(s => s.PaidAmount).SingleAsync());
        });
    }
}
