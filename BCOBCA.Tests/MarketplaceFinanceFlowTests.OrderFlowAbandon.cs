using BCOBCA.BLL.Common;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task OrderFlowAbandonBeforeExpiryReservesKnownPartialMoneyWithoutAnotherProviderRefresh()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var orderId = await OrderFlowQrAsync(db,f,false);
            var variant = await db.ProductVariants.SingleAsync();variant.ReservedQuantity = 1;
            db.Add(new InventoryReservation { OrderId = orderId,VariantId = variant.Id,Quantity = 1,Status = "HELD",ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(10) });
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            var at = DateTimeOffset.UtcNow.AddMinutes(-1);var providerCalls = 0;
            using var http = new HttpClient(new OrderFlowMoneyHandler(_ =>
            {
                if(++providerCalls > 1)throw new InvalidOperationException("Abandon must resolve known bank facts without a future provider refresh.");
                return OrderFlowFundsResponse("PENDING",("FLOW-ABANDON-KNOWN-PARTIAL",30000,at));
            }));
            var payos = OrderFlowPayOs(f,http);
            var partial = await payos.RefreshAsync(f.Buyer.Id,orderId,default);db.ChangeTracker.Clear();
            Assert.Equal(30000m,partial.AmountReceived);Assert.Equal("PENDING",partial.Status);
            Assert.False(await db.Refunds.AnyAsync());
            var bank = Assert.Single(await db.Set<OnlineBankReceipt>().AsNoTracking().ToArrayAsync());

            var orders = TestOrders.Create(f.Repo,f.Config,f.Finance);
            await orders.AbandonPayOsCheckoutAsync(f.Buyer.Id,orderId,default);db.ChangeTracker.Clear();
            await orders.AbandonPayOsCheckoutAsync(f.Buyer.Id,orderId,default);db.ChangeTracker.Clear();

            var refund = Assert.Single(await db.Refunds.AsNoTracking().ToArrayAsync());
            Assert.Equal("UNALLOCATED_PAYMENT",refund.Mode);Assert.Equal("PENDING",refund.Status);
            Assert.Equal(30000m,refund.Amount);Assert.Equal(bank.Id,refund.OnlineBankReceiptId);Assert.Equal(bank.PaymentId,refund.PaymentId);
            Assert.Equal("CANCELLED",await db.Orders.Where(o => o.Id == orderId).Select(o => o.Status).SingleAsync());
            Assert.Equal("PENDING",await db.Payments.Select(p => p.Status).SingleAsync());
            Assert.Null(await db.Payments.Select(p => p.PaidAt).SingleAsync());
            Assert.Equal(20,await db.ProductVariants.Select(v => v.StockQuantity).SingleAsync());
            Assert.Equal(0,await db.ProductVariants.Select(v => v.ReservedQuantity).SingleAsync());
            Assert.Equal("RELEASED",await db.Set<InventoryReservation>().Where(r => r.OrderId == orderId).Select(r => r.Status).SingleAsync());
            Assert.False(await db.Set<InventoryMovement>().AnyAsync());Assert.False(await db.PaymentTransactions.AnyAsync());
            Assert.False(await db.Set<UserWalletTransaction>().AnyAsync());Assert.False(await db.Set<PlatformReceipt>().AnyAsync());
            Assert.Equal(1,await db.Set<AfterSalesEvent>().CountAsync(e => e.RefundId == refund.Id && e.Action == "UNALLOCATED_PAYMENT_REVIEW"));
            var reopened = await payos.ReadAsync(f.Buyer.Id,orderId,default);
            Assert.Equal(30000m,reopened.AmountReceived);Assert.False(reopened.CanPay);
            Assert.Equal(1,providerCalls);
        });
    }

    [Fact]
    public async Task OrderFlowExcessRefundCannotBeRejectedOrConvertedAndDoesNotConsumeOriginalRefundCapacity()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var orderId = await OrderFlowQrAsync(db,f,false);var at = DateTimeOffset.UtcNow.AddMinutes(-1);
            using var http = new HttpClient(new OrderFlowMoneyHandler(_ => OrderFlowFundsResponse("PAID",("FLOW-EXCESS-PROTECTED",120000,at))));
            await OrderFlowPayOs(f,http).RefreshAsync(f.Buyer.Id,orderId,default);db.ChangeTracker.Clear();
            var refund = Assert.Single(await db.Refunds.AsNoTracking().ToArrayAsync());
            Assert.Equal(20000m,refund.Amount);Assert.Equal("UNALLOCATED_PAYMENT",refund.Mode);Assert.NotNull(refund.OnlineBankReceiptId);

            var reject = await Assert.ThrowsAsync<BusinessException>(() => f.Refunds.SetRefundStatusAsync(f.Admin.Id,refund.Id,new("REJECTED","",false,"Không được xóa nghĩa vụ tiền đã nhận của khách"),default));
            Assert.Equal(409,reject.StatusCode);db.ChangeTracker.Clear();
            var convert = await Assert.ThrowsAsync<BusinessException>(() => f.Cases.AdminDecisionAsync(f.Admin.Id,refund.Id,new("ACCEPT_RETURN","Không chuyển hồ sơ tiền thừa thành yêu cầu gửi trả hàng",[]),default));
            Assert.Equal(409,convert.StatusCode);db.ChangeTracker.Clear();
            var unchanged = await db.Refunds.AsNoTracking().SingleAsync(r => r.Id == refund.Id);
            Assert.Equal("PENDING",unchanged.Status);Assert.Equal("UNALLOCATED_PAYMENT",unchanged.Mode);Assert.Equal(refund.OnlineBankReceiptId,unchanged.OnlineBankReceiptId);

            await f.Refunds.SetRefundStatusAsync(f.Admin.Id,refund.Id,new("APPROVED","",false,"Đã đối chiếu phần chuyển dư ngoài tiền thanh toán đơn"),default);db.ChangeTracker.Clear();
            await f.Refunds.CompleteWalletAsync(f.Admin.Id,refund.Id,new("Xác nhận hoàn hai mươi nghìn chuyển dư vào ví"),default);db.ChangeTracker.Clear();
            await using(var tx = await f.Repo.BeginTransactionAsync(default))
            {
                var payment = await db.Payments.SingleAsync();var order = await db.Orders.SingleAsync(o => o.Id == orderId);
                var remaining = await RefundMoneyRules.RemainingOriginalAsync(f.Repo,payment,order,default);
                Assert.Equal(100000m,remaining.Amount);Assert.Equal(0m,remaining.Shipping);
                await tx.CommitAsync();
            }
            db.ChangeTracker.Clear();
            Assert.Equal("PAID",await db.Payments.Select(p => p.Status).SingleAsync());
            Assert.Equal("PENDING",await db.Orders.Where(o => o.Id == orderId).Select(o => o.Status).SingleAsync());
            Assert.Equal(20000m,await db.Set<UserWallet>().Select(w => w.AvailableBalance).SingleAsync());
            Assert.Equal(100000m,await db.Set<PlatformReceipt>().SumAsync(r => r.Amount));
            Assert.Equal(120000m,await db.Set<OnlineBankReceipt>().SumAsync(r => r.Amount));
            Assert.Equal(1,await db.Set<UserWalletTransaction>().CountAsync(t => t.ReferenceId == refund.Id && t.Type == "REFUND_CREDIT"));
            Assert.False(await db.Set<InventoryMovement>().AnyAsync());
        });
    }
}
