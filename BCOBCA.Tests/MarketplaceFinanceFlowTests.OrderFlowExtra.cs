using BCOBCA.BLL.Common;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OrderFlowPayOsPlacesZeroAmountChildWithItsPaidSibling(bool zeroAmountRoot)
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var rootId = await OrderFlowQrAsync(db,f,false);
            var other = await f.Add("FLOW-QR-ZERO-SIBLING",0,"PAYOS",paid:false,earnings:false);
            var freeId = zeroAmountRoot ? rootId : other.Order.Id;
            foreach(var order in await db.Orders.ToArrayAsync())
            {
                order.CheckoutGroupId = rootId;order.Status = "AWAITING_PAYMENT";order.PaymentStatus = "UNPAID";
                order.CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-5);order.DeliveredAt = null;order.CompletedAt = null;order.ProtectionExpiresAt = null;
                if(order.Id == freeId) { order.Subtotal = 0;order.TotalAmount = 0;order.DiscountAmount = 0;order.ShippingFee = 0;order.ShippingDiscountAmount = 0; }
            }
            foreach(var payment in await db.Payments.ToArrayAsync())
            {
                payment.ProviderReference = "12345";payment.Status = "PENDING";payment.PaidAt = null;
                if(payment.OrderId == freeId)payment.Amount = 0;
            }
            foreach(var shipment in await db.Shipments.ToArrayAsync())
            { shipment.Status = "PENDING";shipment.TrackingCode = "";shipment.DeliveredAt = null; }
            foreach(var item in await db.Set<OrderItem>().Where(i => i.OrderId == freeId).ToArrayAsync())
            { item.UnitPrice = 0;item.TotalPrice = 0;item.DiscountAmount = 0;item.PlatformVoucherSubsidy = 0; }
            foreach(var seller in await db.Set<SellerOrder>().ToArrayAsync())
            {
                seller.Status = "AWAITING_PAYMENT";
                if(seller.OrderId == freeId) { seller.Subtotal = 0;seller.TotalAmount = 0;seller.DiscountAmount = 0;seller.PlatformVoucherSubsidy = 0; }
            }
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var at = DateTimeOffset.UtcNow.AddMinutes(-1);
            using var http = new HttpClient(new OrderFlowMoneyHandler(_ => OrderFlowFundsResponse("PAID",("FLOW-ZERO-CHILD-PAID",100000,at))));
            var payos = OrderFlowPayOs(f,http);
            await payos.RefreshAsync(f.Buyer.Id,rootId,default);db.ChangeTracker.Clear();

            Assert.All(await db.Payments.AsNoTracking().ToArrayAsync(),payment => { Assert.Equal("PAID",payment.Status);Assert.NotNull(payment.PaidAt); });
            Assert.All(await db.Orders.AsNoTracking().ToArrayAsync(),order => { Assert.Equal("PENDING",order.Status);Assert.Equal("PAID",order.PaymentStatus); });
            Assert.All(await db.Set<SellerOrder>().AsNoTracking().ToArrayAsync(),seller => Assert.Equal("PENDING",seller.Status));
            Assert.Equal(1,await db.PaymentTransactions.CountAsync(t => t.Provider == "PAYOS" && t.Status == "SUCCESS"));
            Assert.Equal(100000m,await db.PaymentTransactions.Where(t => t.Provider == "PAYOS" && t.Status == "SUCCESS").SumAsync(t => t.Amount));
            Assert.Equal(100000m,await db.Set<PlatformReceipt>().SumAsync(r => r.Amount));
            Assert.Equal(1,await db.Set<OnlineBankReceipt>().CountAsync());Assert.False(await db.Refunds.AnyAsync());
            var reopened = await payos.ReadAsync(f.Buyer.Id,rootId,default);Assert.Equal("PAID",reopened.Status);Assert.False(reopened.CanPay);
            await payos.RefreshAsync(f.Buyer.Id,other.Order.Id,default);db.ChangeTracker.Clear();
            Assert.Equal(1,await db.PaymentTransactions.CountAsync(t => t.Provider == "PAYOS" && t.Status == "SUCCESS"));
            Assert.All(await db.Orders.AsNoTracking().ToArrayAsync(),order => Assert.Equal("PENDING",order.Status));
        });
    }

    [Fact]
    public async Task OrderFlowManualCarrierRecheckRequiresAdminSchedulesAuditAndRespectsRateLimit()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var data = await f.Add("FLOW-ADMIN-RECHECK",0,"COD",paid:false,earnings:false);
            await OrderFlowPrepareInTransitAsync(db,data.Order.Id,data.Shipment.Id);
            var shipment = await db.Shipments.SingleAsync(s => s.Id == data.Shipment.Id);
            shipment.NextStatusCheckAt = DateTimeOffset.UtcNow.AddHours(1);shipment.LastStatusCheckedAt = DateTimeOffset.UtcNow.AddMinutes(-2);
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            using var http = new HttpClient(new OrderFlowCarrierHandler(_ => throw new InvalidOperationException("Scheduling must not call a physical carrier.")));
            var service = new GhnFulfillmentService(f.Repo,new GhnQuoteClient(http,f.Config),TestOrders.Create(f.Repo,f.Config,f.Finance),f.Ledger);
            var buyer = await Assert.ThrowsAsync<BusinessException>(() => service.RequestStatusCheckAsync(f.BuyerAccount.Id,data.Shipment.Id,default));Assert.Equal(403,buyer.StatusCode);db.ChangeTracker.Clear();
            var shop = await Assert.ThrowsAsync<BusinessException>(() => service.RequestStatusCheckAsync(f.Owner.Id,data.Shipment.Id,default));Assert.Equal(403,shop.StatusCode);db.ChangeTracker.Clear();
            Assert.False(await db.Set<AuditLog>().AnyAsync(a => a.Action == "REQUEST_GHN_RECHECK"));
            Assert.True(await db.Shipments.Where(s => s.Id == data.Shipment.Id).Select(s => s.NextStatusCheckAt).SingleAsync() > DateTimeOffset.UtcNow.AddMinutes(30));

            await service.RequestStatusCheckAsync(f.Admin.Id,data.Shipment.Id,default);db.ChangeTracker.Clear();
            var scheduled = await db.Shipments.AsNoTracking().SingleAsync(s => s.Id == data.Shipment.Id);
            Assert.InRange(scheduled.NextStatusCheckAt!.Value,DateTimeOffset.UtcNow.AddMinutes(-1),DateTimeOffset.UtcNow);
            var audit = Assert.Single(await db.Set<AuditLog>().Where(a => a.Action == "REQUEST_GHN_RECHECK").AsNoTracking().ToArrayAsync());
            Assert.Equal(f.Admin.Id,audit.AccountId);Assert.Equal("Shipment",audit.EntityType);Assert.Equal(data.Shipment.Id,audit.EntityId);
            await db.Shipments.Where(s => s.Id == data.Shipment.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.LastStatusCheckedAt,DateTimeOffset.UtcNow).SetProperty(x => x.NextStatusCheckAt,DateTimeOffset.UtcNow.AddHours(1)));
            db.ChangeTracker.Clear();
            var limited = await Assert.ThrowsAsync<BusinessException>(() => service.RequestStatusCheckAsync(f.Admin.Id,data.Shipment.Id,default));Assert.Equal(429,limited.StatusCode);db.ChangeTracker.Clear();
            Assert.Equal(1,await db.Set<AuditLog>().CountAsync(a => a.Action == "REQUEST_GHN_RECHECK"));
            Assert.True(await db.Shipments.Where(s => s.Id == data.Shipment.Id).Select(s => s.NextStatusCheckAt).SingleAsync() > DateTimeOffset.UtcNow.AddMinutes(30));
            var unknown = await Assert.ThrowsAsync<BusinessException>(() => service.RequestStatusCheckAsync(f.Admin.Id,Guid.NewGuid(),default));Assert.Equal(404,unknown.StatusCode);
        });
    }

    [Fact]
    public async Task OrderFlowUnallocatedBankSourceIsVisibleOnlyToAdminAndRefundDetailStaysPrivateFromShop()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var orderId = await OrderFlowQrAsync(db,f,true);var at = DateTimeOffset.UtcNow.AddMinutes(-1);
            using var http = new HttpClient(new OrderFlowMoneyHandler(_ => OrderFlowFundsResponse("EXPIRED",("FLOW-PRIVATE-BANK-REF",30000,at))));
            await OrderFlowPayOs(f,http).RefreshAsync(f.Buyer.Id,orderId,default);db.ChangeTracker.Clear();
            var refund = Assert.Single(await db.Refunds.AsNoTracking().ToArrayAsync());
            var buyer = await f.Cases.DetailAsync(f.BuyerAccount.Id,refund.Id,null,false,default);
            Assert.Equal(30000m,buyer.Amount);Assert.Equal("UNALLOCATED_PAYMENT",buyer.Mode);Assert.Null(buyer.BankReceipt);
            var shop = await Assert.ThrowsAsync<BusinessException>(() => f.Cases.DetailAsync(f.Owner.Id,refund.Id,f.Shop.Id,false,default));Assert.Equal(404,shop.StatusCode);db.ChangeTracker.Clear();
            var forgedAdmin = await Assert.ThrowsAsync<BusinessException>(() => f.Cases.DetailAsync(f.BuyerAccount.Id,refund.Id,null,true,default));Assert.Equal(403,forgedAdmin.StatusCode);db.ChangeTracker.Clear();
            var admin = await f.Cases.DetailAsync(f.Admin.Id,refund.Id,null,true,default);
            Assert.NotNull(admin.BankReceipt);Assert.Equal("PAYOS",admin.BankReceipt.Provider);Assert.Equal("FLOW-PRIVATE-BANK-REF",admin.BankReceipt.BankReference);Assert.Equal(30000m,admin.BankReceipt.Amount);
            Assert.InRange((admin.BankReceipt.BankOccurredAt-at).TotalMilliseconds,-1,1);
            Assert.Equal(refund.Id,admin.Id);Assert.Equal("PENDING",admin.Status);
        });
    }
}
