using System.Net;
using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed partial class MarketplaceFinanceFlowTests
{
    [Fact]
    public async Task OrderFlowRefundedPartialReceiptCannotBeReusedWhenProviderLaterReportsFullPayment()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var orderId = await OrderFlowQrAsync(db,f,true);
            var at = DateTimeOffset.UtcNow.AddMinutes(-2);var secondTransfer = false;
            using var http = new HttpClient(new OrderFlowMoneyHandler(_ => secondTransfer
                ? OrderFlowFundsResponse("PAID",("FLOW-GUARD-FIRST",30000,at),("FLOW-GUARD-SECOND",70000,at.AddMinutes(1)))
                : OrderFlowFundsResponse("EXPIRED",("FLOW-GUARD-FIRST",30000,at))));
            var payos = OrderFlowPayOs(f,http);
            await payos.RefreshAsync(f.Buyer.Id,orderId,default);db.ChangeTracker.Clear();
            var firstRefund = Assert.Single(await db.Refunds.AsNoTracking().ToArrayAsync());
            await f.Refunds.SetRefundStatusAsync(f.Admin.Id,firstRefund.Id,new("APPROVED","",false,"Đã xác minh khoản chuyển thiếu sau khi phiên QR hết hạn"),default);db.ChangeTracker.Clear();
            await f.Refunds.CompleteWalletAsync(f.Admin.Id,firstRefund.Id,new("Hoàn vào ví khoản ba mươi nghìn chưa phân bổ"),default);db.ChangeTracker.Clear();

            secondTransfer = true;
            await payos.RefreshAsync(f.Buyer.Id,orderId,default);db.ChangeTracker.Clear();
            await payos.RefreshAsync(f.Buyer.Id,orderId,default);db.ChangeTracker.Clear();

            Assert.Equal("CANCELLED",await db.Orders.Where(o => o.Id == orderId).Select(o => o.Status).SingleAsync());
            Assert.Equal("PENDING",await db.Payments.Select(p => p.Status).SingleAsync());
            Assert.Null(await db.Payments.Select(p => p.PaidAt).SingleAsync());
            Assert.False(await db.PaymentTransactions.AnyAsync());
            Assert.False(await db.Set<PlatformReceipt>().AnyAsync());
            Assert.False(await db.OrderStatusHistories.AnyAsync(h => h.OrderId == orderId && h.NewStatus == "PENDING"));
            Assert.Equal(30000m,await db.Set<UserWallet>().Select(w => w.AvailableBalance).SingleAsync());
            Assert.Equal(1,await db.Set<UserWalletTransaction>().CountAsync(t => t.ReferenceId == firstRefund.Id && t.Type == "REFUND_CREDIT"));
            Assert.Equal(2,await db.Set<OnlineBankReceipt>().CountAsync());
            var refunds = await db.Refunds.AsNoTracking().ToArrayAsync();
            Assert.Equal(2,refunds.Length);
            Assert.Equal("COMPLETED",Assert.Single(refunds,r => r.Id == firstRefund.Id).Status);
            var pending = Assert.Single(refunds,r => r.Id != firstRefund.Id);
            Assert.Equal("PENDING",pending.Status);Assert.Equal("UNALLOCATED_PAYMENT",pending.Mode);Assert.Equal(70000m,pending.Amount);
            Assert.Equal(await db.Set<OnlineBankReceipt>().Where(r => r.BankReference == "FLOW-GUARD-SECOND").Select(r => r.Id).SingleAsync(),pending.OnlineBankReceiptId);
            Assert.Equal(100000m,(await payos.ReadAsync(f.Buyer.Id,orderId,default)).AmountReceived);
            Assert.False(await db.Set<InventoryMovement>().AnyAsync());
        });
    }

    [Fact]
    public async Task OrderFlowOverpaymentAllocatesOnlyOrderTotalAndReportsAllBankCashOnce()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var orderId = await OrderFlowQrAsync(db,f,false);
            var at = DateTimeOffset.UtcNow.AddMinutes(-1);
            using var http = new HttpClient(new OrderFlowMoneyHandler(_ => OrderFlowFundsResponse("PAID",("FLOW-GUARD-EXCESS",120000,at))));
            var payos = OrderFlowPayOs(f,http);
            await payos.RefreshAsync(f.Buyer.Id,orderId,default);db.ChangeTracker.Clear();
            await payos.RefreshAsync(f.Buyer.Id,orderId,default);db.ChangeTracker.Clear();

            Assert.Equal("PENDING",await db.Orders.Where(o => o.Id == orderId).Select(o => o.Status).SingleAsync());
            Assert.Equal("PAID",await db.Payments.Select(p => p.Status).SingleAsync());
            Assert.Equal(100000m,await db.PaymentTransactions.Where(t => t.Status == "SUCCESS").SumAsync(t => t.Amount));
            var source = Assert.Single(await db.Set<OnlineBankReceipt>().AsNoTracking().ToArrayAsync());Assert.Equal(120000m,source.Amount);
            Assert.Equal(100000m,await db.Set<PlatformReceipt>().Where(r => r.OnlineBankReceiptId == source.Id).SumAsync(r => r.Amount));
            var refund = Assert.Single(await db.Refunds.AsNoTracking().ToArrayAsync());
            Assert.Equal("UNALLOCATED_PAYMENT",refund.Mode);Assert.Equal("PENDING",refund.Status);Assert.Equal(20000m,refund.Amount);Assert.Equal(source.Id,refund.OnlineBankReceiptId);
            var from = CommerceRules.VietnamDate(at).AddDays(-1);var to = CommerceRules.VietnamDate(DateTimeOffset.UtcNow);
            var cash = await f.Reports.CashSummaryAsync(f.Admin.Id,new(from,to),default);
            Assert.Equal(120000m,cash.Incoming);Assert.Equal(0m,cash.Outgoing);Assert.Equal(1,cash.Count);
            await f.Refunds.SetRefundStatusAsync(f.Admin.Id,refund.Id,new("APPROVED","",false,"Đã đối chiếu đúng phần tiền chuyển dư"),default);db.ChangeTracker.Clear();
            await f.Refunds.CompleteWalletAsync(f.Admin.Id,refund.Id,new("Hoàn phần chuyển dư vào ví, giữ nguyên thanh toán đơn"),default);db.ChangeTracker.Clear();

            Assert.Equal(20000m,await db.Set<UserWallet>().Select(w => w.AvailableBalance).SingleAsync());
            Assert.Equal("PAID",await db.Payments.Select(p => p.Status).SingleAsync());
            Assert.Equal("PENDING",await db.Orders.Where(o => o.Id == orderId).Select(o => o.Status).SingleAsync());
            Assert.False(await db.Set<InventoryMovement>().AnyAsync());
            cash = await f.Reports.CashSummaryAsync(f.Admin.Id,new(from,to),default);
            Assert.Equal(120000m,cash.Incoming);Assert.Equal(0m,cash.Outgoing);Assert.Equal(1,cash.Count);
        });
    }

    [Fact]
    public async Task OrderFlowChangedBankReferenceAmountRejectsWholeRefreshWithoutPersistingNewReceipt()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var orderId = await OrderFlowQrAsync(db,f,false);
            var at = DateTimeOffset.UtcNow.AddMinutes(-2);var changed = false;
            using var http = new HttpClient(new OrderFlowMoneyHandler(_ => changed
                ? OrderFlowFundsResponse("PENDING",("FLOW-GUARD-NEW-BEFORE-ERROR",5000,at.AddMinutes(1)),("FLOW-GUARD-IMMUTABLE",35000,at))
                : OrderFlowFundsResponse("PENDING",("FLOW-GUARD-IMMUTABLE",30000,at))));
            var payos = OrderFlowPayOs(f,http);
            await payos.RefreshAsync(f.Buyer.Id,orderId,default);db.ChangeTracker.Clear();
            changed = true;
            var failure = await Assert.ThrowsAsync<BusinessException>(() => payos.RefreshAsync(f.Buyer.Id,orderId,default));
            Assert.Equal(409,failure.StatusCode);db.ChangeTracker.Clear();

            var source = Assert.Single(await db.Set<OnlineBankReceipt>().AsNoTracking().ToArrayAsync());
            Assert.Equal("FLOW-GUARD-IMMUTABLE",source.BankReference);Assert.Equal(30000m,source.Amount);
            Assert.False(await db.Set<OnlineBankReceipt>().AnyAsync(r => r.BankReference == "FLOW-GUARD-NEW-BEFORE-ERROR"));
            Assert.Equal(30000m,(await payos.ReadAsync(f.Buyer.Id,orderId,default)).AmountReceived);
            Assert.Equal("AWAITING_PAYMENT",await db.Orders.Where(o => o.Id == orderId).Select(o => o.Status).SingleAsync());
            Assert.Equal("PENDING",await db.Payments.Select(p => p.Status).SingleAsync());
            Assert.False(await db.Refunds.AnyAsync());Assert.False(await db.PaymentTransactions.AnyAsync());
            Assert.False(await db.Set<PlatformReceipt>().AnyAsync());
        });
    }

    [Fact]
    public async Task OrderFlowConcurrentUnallocatedRefundCompletionCreditsOnlyOneWalletEntry()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options);var f = new Fixture(db);await f.Initialize();
            var orderId = await OrderFlowQrAsync(db,f,true);var at = DateTimeOffset.UtcNow.AddMinutes(-1);
            using var http = new HttpClient(new OrderFlowMoneyHandler(_ => OrderFlowFundsResponse("EXPIRED",("FLOW-GUARD-CONCURRENT",30000,at))));
            await OrderFlowPayOs(f,http).RefreshAsync(f.Buyer.Id,orderId,default);db.ChangeTracker.Clear();
            var refund = Assert.Single(await db.Refunds.AsNoTracking().ToArrayAsync());
            await f.Refunds.SetRefundStatusAsync(f.Admin.Id,refund.Id,new("APPROVED","",false,"Đã xác minh khoản cần hoàn vào ví"),default);db.ChangeTracker.Clear();
            async Task<bool> Complete()
            {
                await using var other = new ApplicationDbContext(options);var scope = new Fixture(other);
                try { await scope.Refunds.CompleteWalletAsync(f.Admin.Id,refund.Id,new("Xác nhận hoàn tiền chưa phân bổ vào ví"),default);return true; }
                catch(Exception e) when(DatabaseConflicts.IsConcurrency(e)) { return false; }
            }
            var results = await Task.WhenAll(Complete(),Complete());Assert.Contains(true,results);db.ChangeTracker.Clear();
            await f.Refunds.CompleteWalletAsync(f.Admin.Id,refund.Id,new("Xác nhận hoàn tiền chưa phân bổ vào ví"),default);db.ChangeTracker.Clear();

            Assert.Equal("COMPLETED",await db.Refunds.Where(r => r.Id == refund.Id).Select(r => r.Status).SingleAsync());
            Assert.Equal(30000m,await db.Set<UserWallet>().Select(w => w.AvailableBalance).SingleAsync());
            Assert.Equal(1,await db.Set<UserWalletTransaction>().CountAsync(t => t.ReferenceId == refund.Id && t.Type == "REFUND_CREDIT"));
            Assert.Equal("PENDING",await db.Payments.Select(p => p.Status).SingleAsync());
            Assert.Equal("CANCELLED",await db.Orders.Where(o => o.Id == orderId).Select(o => o.Status).SingleAsync());
            Assert.False(await db.Set<InventoryMovement>().AnyAsync());Assert.False(await db.Set<PlatformReceipt>().AnyAsync());
        });
    }

    private static HttpResponseMessage OrderFlowFundsResponse(string status,params (string Reference,int Amount,DateTimeOffset At)[] transfers)
    {
        var received = transfers.Sum(t => t.Amount);
        return new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(new
        {
            code = "00",data = new
            {
                id = "flow-link",orderCode = 12345,amount = 100000,amountPaid = received,
                amountRemaining = Math.Max(0,100000-received),status,
                transactions = transfers.Select(t => new { reference = t.Reference,amount = t.Amount,transactionDateTime = t.At.ToString("O") }).ToArray()
            }
        })) };
    }
}
