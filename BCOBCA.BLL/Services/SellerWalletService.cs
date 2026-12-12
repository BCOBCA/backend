using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed class SellerWalletService(ICommerceStore store) : ISellerWalletService
{
    private async Task OwnsStore(Guid accountId, Guid storeId, CancellationToken ct)
    {
        if (!await store.Set<Account>().AnyAsync(a => a.Id == accountId && a.Status == 1, ct)
            || !await store.Set<Store>().AnyAsync(s => s.Id == storeId && s.OwnerAccountId == accountId && s.StoreType == 1 && s.DeletedAt == null, ct))
            throw new BusinessException("Không tìm thấy cửa hàng thuộc tài khoản của bạn.", 404);
    }
    private IQueryable<Order> OwnedOrders(Guid storeId) => store.Set<Order>().AsNoTracking()
        .Where(o => store.Set<OrderItem>().Any(i => i.OrderId == o.Id && i.StoreId == storeId)
            && !store.Set<OrderItem>().Any(i => i.OrderId == o.Id && (i.StoreId == null || i.StoreId != storeId)));
    private static void Paging(CatalogQuery q)
    {
        if (q.Page is < 1 or > 100000 || q.PageSize is < 1 or > 50) throw new BusinessException("Phân trang không hợp lệ.");
    }

    public async Task<SellerWalletDto> WalletAsync(Guid accountId, Guid storeId, CatalogQuery query, CancellationToken ct)
    {
        Paging(query);
        if (query.Status is not (null or "ALL" or "PENDING" or "WAITING_FUNDS" or "FINANCE_REVIEW" or "AVAILABLE" or "RETURN_HOLD" or "PAID" or "CANCELLED")) throw new BusinessException("Trạng thái ví không hợp lệ.");
        await using var tx = await store.BeginTransactionAsync(ct);
        await OwnsStore(accountId, storeId, ct);
        var now = DateTimeOffset.UtcNow;
        var deliveries = SellerWalletRules.DeliveryRecords(store).GroupBy(s => s.OrderId).Select(g => new { OrderId = g.Key, At = g.Max(s => s.DeliveredAt) });
        var disputedOrders = MarketplaceLedger.DisputedOrderIds(store);
        var eligiblePayments=CarrierCollectionRules.EarnedPayments(store);
        var provisionalFunding=PlatformFeeRules.ProvisionalFundingOrderIds(store);
        var source = from settlement in store.Set<SellerSettlement>().AsNoTracking()
                     join seller in store.Set<SellerOrder>() on settlement.SellerOrderId equals seller.Id
                     join order in store.Set<Order>() on seller.OrderId equals order.Id
                     join delivery in deliveries on order.Id equals delivery.OrderId into deliveryGroup
                     from delivery in deliveryGroup.DefaultIfEmpty()
                     where settlement.StoreId == storeId && seller.StoreId == storeId
                     let deliveredAt = delivery.At ?? order.DeliveredAt ?? order.CompletedAt
                     let activeReturn = disputedOrders.Contains(order.Id)
                     let verifiedPayment=eligiblePayments.Any(e=>e.Payment.OrderId==order.Id)
                     let earning = settlement.Status == "PENDING" && (order.Status == "DELIVERED" || order.Status == "COMPLETED") && (order.PaymentStatus == "PAID" || order.PaymentStatus == "PARTIALLY_REFUNDED")
                         &&verifiedPayment
                     select new { settlement.Id, OrderId = order.Id, order.OrderCode, settlement.GrossAmount, settlement.FeeAmount, NetAmount = settlement.NetAmount-settlement.RefundedNet,
                         DeliveredAt = deliveredAt, ActiveReturn = activeReturn, settlement.CreatedAt, Earning = earning,PendingEarning = earning && settlement.SettledAt == null&&!provisionalFunding.Contains(order.Id),
                         Status = settlement.Status == "PAID" ? "PAID" : !verifiedPayment&&(order.PaymentStatus=="PAID"||order.PaymentStatus=="PARTIALLY_REFUNDED") ? "FINANCE_REVIEW" : !earning ? "CANCELLED" : order.FinanceReviewRequired||provisionalFunding.Contains(order.Id) ? "FINANCE_REVIEW" : activeReturn ? "RETURN_HOLD" : settlement.SettledAt != null ? "AVAILABLE" : "PENDING" };
        var available = await MarketplaceLedger.NetAsync(store,storeId,ct);
        var pending = await source.Where(s => s.PendingEarning).SumAsync(s => (decimal?)s.NetAmount, ct) ?? 0;
        var debt = await (from adjustment in store.Set<SellerSettlementAdjustment>().AsNoTracking()
                          join original in store.Set<SellerSettlement>() on adjustment.SellerSettlementId equals original.Id
                          where original.StoreId == storeId && adjustment.RemainingAmount > 0 select (decimal?)adjustment.RemainingAmount).SumAsync(ct) ?? 0;
        var reserved = await store.Set<ShopWithdrawal>().Where(w => w.StoreId == storeId && (w.Status == "PENDING" || w.Status == "APPROVED")).SumAsync(w => w.Amount,ct);
        var paid = await store.Set<ShopWithdrawal>().Where(w => w.StoreId == storeId && w.Status == "PAID").SumAsync(w => w.ActualCashAmount??w.Amount,ct);
        var creditedHolds = await MarketplaceLedger.ReturnHoldAsync(store,storeId,ct);
        var held = (await source.Where(s => s.PendingEarning && s.Status == "RETURN_HOLD").SumAsync(s => (decimal?)s.NetAmount,ct) ?? 0)+creditedHolds;
        // Retain the legacy waiting-funds field as zero for existing API clients.
        var summary = new SellerWalletSummary(Math.Max(0, available - debt), pending, Math.Max(0, debt - available-creditedHolds-reserved), Math.Min(Math.Max(0,available), debt), now,7,reserved,held,paid,0,Math.Min(reserved,Math.Max(0,debt-available)));
        if (query.Status is not null and not "ALL") source = source.Where(s => s.Status == query.Status);
        var count = await source.CountAsync(ct);
        var page = Math.Min(query.Page, Math.Max(1, (int)Math.Ceiling(count / (double)query.PageSize)));
        var items = await source.OrderByDescending(s => s.CreatedAt).ThenBy(s => s.Id).Skip((page - 1) * query.PageSize).Take(query.PageSize)
            .Select(s => new SellerWalletRow(s.Id, s.OrderId, s.OrderCode, s.GrossAmount, s.FeeAmount, s.NetAmount, s.Status, s.DeliveredAt,
                s.DeliveredAt == null ? null : s.DeliveredAt.Value.AddDays(SellerWalletRules.HoldDays), s.ActiveReturn, s.CreatedAt)).ToArrayAsync(ct);
        await tx.CommitAsync(ct);
        return new(summary, new(items, page, query.PageSize, count));
    }

    private async Task<ReturnWindowDto> Window(Order order, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var delivered = await SellerWalletRules.DeliveredAtAsync(store, order.Id, order.DeliveredAt ?? order.CompletedAt, ct);
        var exists = await (from refund in store.Set<Refund>() join payment in store.Set<Payment>() on refund.PaymentId equals payment.Id
                            where payment.OrderId == order.Id && (refund.Status == "PENDING" || refund.Status == "APPROVED") select refund.Id).AnyAsync(ct);
        var any = await (from refund in store.Set<Refund>() join payment in store.Set<Payment>() on refund.PaymentId equals payment.Id where payment.OrderId == order.Id select refund.Id).AnyAsync(ct);
        var remaining = await store.Set<OrderItem>().AnyAsync(i => i.OrderId == order.Id && (i.TotalPrice > 0 || i.PlatformVoucherSubsidy > 0) && i.Quantity >
            ((from l in store.Set<RefundLine>() join r in store.Set<Refund>() on l.RefundId equals r.Id where l.OrderItemId == i.Id && r.Status != "REJECTED" select (int?)l.Quantity).Sum() ?? 0),ct);
        return new(order.Id, delivered, SellerWalletRules.Deadline(delivered), order.Status is "DELIVERED" or "COMPLETED" && order.PaymentStatus is "PAID" or "PARTIALLY_REFUNDED"
            && !exists && remaining && SellerWalletRules.InReturnWindow(delivered, now), any, now);
    }
    public async Task<ReturnWindowDto> BuyerReturnWindowAsync(Guid userId, Guid orderId, CancellationToken ct)
    {
        var order = await store.Set<Order>().AsNoTracking().SingleOrDefaultAsync(o => o.Id == orderId && o.UserId == userId, ct)
            ?? throw new BusinessException("Không tìm thấy đơn hàng.", 404);
        return await Window(order, ct);
    }
    public async Task<ReturnWindowDto> SellerReturnWindowAsync(Guid accountId, Guid storeId, Guid orderId, CancellationToken ct)
    {
        await OwnsStore(accountId, storeId, ct);
        var order = await OwnedOrders(storeId).SingleOrDefaultAsync(o => o.Id == orderId, ct) ?? throw new BusinessException("Không tìm thấy đơn hàng của cửa hàng.", 404);
        return await Window(order, ct);
    }
    public async Task<PageResult<SellerReturnDto>> ReturnsAsync(Guid accountId, Guid storeId, Guid? orderId, CatalogQuery query, CancellationToken ct)
    {
        Paging(query);
        if (query.Status is not (null or "ALL" or "PENDING" or "APPROVED" or "REJECTED" or "COMPLETED")) throw new BusinessException("Trạng thái trả hàng không hợp lệ.");
        await OwnsStore(accountId, storeId, ct);
        var deliveries = SellerWalletRules.DeliveryRecords(store).GroupBy(s => s.OrderId).Select(g => new { OrderId = g.Key, At = g.Max(s => s.DeliveredAt) });
        var source = from refund in store.Set<Refund>().AsNoTracking()
                     join payment in store.Set<Payment>() on refund.PaymentId equals payment.Id
                     join order in OwnedOrders(storeId) on payment.OrderId equals order.Id
                     join delivery in deliveries on order.Id equals delivery.OrderId into deliveryGroup
                     from delivery in deliveryGroup.DefaultIfEmpty()
                     let delivered = delivery.At ?? order.DeliveredAt ?? order.CompletedAt
                     where refund.OnlineBankReceiptId == null && (orderId == null || order.Id == orderId)
                     select new { refund.Id, OrderId = order.Id, order.OrderCode, refund.Amount, refund.Reason, refund.Status, refund.CreatedAt,
                         DeliveredAt = delivered, refund.CompletedAt };
        if (query.Status is not null and not "ALL") source = source.Where(r => r.Status == query.Status);
        var count = await source.CountAsync(ct);
        var page = Math.Min(query.Page, Math.Max(1, (int)Math.Ceiling(count / (double)query.PageSize)));
        var items = await source.OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id).Skip((page - 1) * query.PageSize).Take(query.PageSize)
            .Select(r => new SellerReturnDto(r.Id, r.OrderId, r.OrderCode, r.Amount, r.Reason, r.Status, r.CreatedAt, r.DeliveredAt,
                r.DeliveredAt == null ? null : r.DeliveredAt.Value.AddDays(SellerWalletRules.HoldDays), r.CompletedAt)).ToArrayAsync(ct);
        return new(items, page, query.PageSize, count);
    }
}
