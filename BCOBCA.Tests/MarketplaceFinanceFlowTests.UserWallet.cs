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
    public async Task UserWalletReceivesApprovedAfterSalesRefundWithoutInventingBankCashOut()
    {
        await SellerVerificationTests.WithDatabase(async options =>
        {
            await using var db = new ApplicationDbContext(options); var f = new Fixture(db); await f.Initialize();
            var order = await f.Add("USER-WALLET-REFUND", 3);
            var wallet = new UserWalletService(f.Repo, f.Config); await wallet.GetAsync(f.Buyer.Id, default);
            var id = await f.Cases.RequestAsync(f.Buyer.Id, order.Order.Id, "wallet-refund", new("Sản phẩm không đúng mô tả", "REFUND_ONLY", [], [f.ReturnProof()]), default);
            await f.Cases.DecideAsync(f.Owner.Id, f.Shop.Id, id, new("ACCEPT", "Đồng ý hoàn tiền", []), default);
            await Assert.ThrowsAsync<BusinessException>(() => f.Refunds.SetRefundStatusAsync(f.Owner.Id, id, new("COMPLETED", "", false, "Không đủ quyền xác nhận"), default));
            await Assert.ThrowsAsync<BusinessException>(() => f.Refunds.SetRefundStatusAsync(f.Admin.Id, id, new("COMPLETED", "BANK-CANNOT-PAY-AGAIN", false, "Không chi ngân hàng thêm"), default));
            await f.Refunds.SetRefundStatusAsync(f.Admin.Id, id, new("COMPLETED", "", false, "Hoàn tiền về ví người dùng"), default);
            await f.Refunds.SetRefundStatusAsync(f.Admin.Id, id, new("COMPLETED", "", false, "Hoàn tiền về ví người dùng"), default);
            Assert.Equal(100000, (await wallet.GetAsync(f.Buyer.Id, default)).AvailableBalance);
            Assert.Single(await db.Set<UserWalletTransaction>().Where(t => t.ReferenceId == id && t.Type == "REFUND_CREDIT").ToArrayAsync());
            Assert.Empty(await db.Set<PaymentTransaction>().Where(t => t.Amount < 0).ToArrayAsync());
            Assert.Equal("USER_WALLET", (await db.Refunds.SingleAsync(r => r.Id == id)).Destination);
            var history = await wallet.HistoryAsync(f.Buyer.Id, new(Search: order.Order.OrderCode), default, direction: "in");
            var row = Assert.Single(history.Items);
            Assert.Equal("REFUND_CREDIT", row.Type); Assert.Equal(order.Order.OrderCode, row.ReferenceCode); Assert.Equal(100000, row.Amount);
        });
    }
}
