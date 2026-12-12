using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Common;

public static class MarketplaceLedger
{
    public static Task<int> CoordinateAsync(ICommerceStore store,Guid storeId,CancellationToken ct)
    {
        if (!store.HasTransaction) throw new InvalidOperationException("Ledger changes require a serializable transaction.");
        return store.Set<Store>().Where(s => s.Id == storeId).ExecuteUpdateAsync(s => s.SetProperty(x => x.Name,x => x.Name),ct);
    }
    public static Task<decimal> NetAsync(ICommerceStore store,Guid storeId,CancellationToken ct)
        => store.Set<ShopLedgerEntry>().Where(x => x.StoreId == storeId).SumAsync(x => x.Amount,ct);
    public static Task<decimal> ReturnHoldAsync(ICommerceStore store,Guid storeId,CancellationToken ct)
        => store.Set<ShopLedgerEntry>().Where(x => x.StoreId == storeId && (x.Type == "RETURN_HOLD" || x.Type == "RETURN_RELEASE")).SumAsync(x => -x.Amount,ct);
    public static async Task ReleaseReturnAsync(ICommerceStore store,Guid refundId,Guid actor,CancellationToken ct)
    {
        var holds = await store.Set<ShopLedgerEntry>().AsNoTracking().Where(e => e.SourceId == refundId && e.Type == "RETURN_HOLD").OrderBy(e => e.StoreId).ToArrayAsync(ct);
        foreach (var hold in holds)
        {
            if (await store.Set<ShopLedgerEntry>().AnyAsync(e => e.Reference == "return-release:"+hold.Id,ct)) continue;
            await CoordinateAsync(store,hold.StoreId,ct);
            Post(store,hold.StoreId,"RETURN_RELEASE",-hold.Amount,"return-release:"+hold.Id,"Kết thúc khoản tạm giữ yêu cầu trả hàng; quyết định tài chính được ghi riêng.",hold.OrderId,actor:actor,sourceId:refundId);
        }
    }
    public static void Post(ICommerceStore store,Guid storeId,string type,decimal amount,string reference,string reason,Guid? orderId = null,decimal cash = 0,Guid? actor = null,Guid? sourceId = null,decimal offset = 0)
    {
        if (!store.HasTransaction) throw new InvalidOperationException("Ledger changes require a serializable transaction.");
        if (amount == 0 && cash == 0 && offset == 0) return;
        store.Set<ShopLedgerEntry>().Add(new ShopLedgerEntry { StoreId = storeId,Type = type,Amount = amount,Reference = reference,Reason = reason,OrderId = orderId,CashAmount = cash,ActorAccountId = actor,SourceId = sourceId,OffsetAmount = offset });
    }
    public static IQueryable<Guid> ReceivedOrderIds(ICommerceStore store) =>
        from payment in store.Set<Payment>()
        where payment.Amount == 0 && (payment.Status == "PAID" || payment.Status == "PARTIALLY_REFUNDED") || payment.Amount > 0 && (
            store.Set<PlatformReceipt>().Where(r => r.PaymentId == payment.Id).Sum(r => (decimal?)r.Amount) >= payment.Amount
            || payment.PaymentMethod == "WALLET" && store.Set<UserWalletTransaction>().Where(t => t.ReferenceType == "Order" && t.ReferenceId == payment.OrderId && t.Type == "ORDER_DEBIT")
                .Sum(t => (decimal?)(-t.Amount)) == payment.Amount)
        select payment.OrderId;
    public static IQueryable<Guid> AfterSalesDisputedOrderIds(ICommerceStore store) =>
        (from refund in store.Set<Refund>() join payment in store.Set<Payment>() on refund.PaymentId equals payment.Id
         where refund.OnlineBankReceiptId == null && (refund.Status == "PENDING" || refund.Status == "APPROVED") select payment.OrderId)
        .Concat(store.Set<OrderComplaint>().Where(c => c.Status != "RESOLVED" && c.Status != "REJECTED").Select(c => c.OrderId))
        .Concat(from claim in store.Set<CarrierCompensation>() join shipment in store.Set<Shipment>() on claim.ShipmentId equals shipment.Id
                where claim.Status=="OPEN" select shipment.OrderId);
    public static IQueryable<Guid> DisputedOrderIds(ICommerceStore store) => AfterSalesDisputedOrderIds(store)
        .Concat(from fee in ShippingChargeRules.Fees(store) join shipment in store.Set<Shipment>() on fee.Charge.ShipmentId equals shipment.Id
                where fee.At!=null&&fee.UnassignedCost>0 select shipment.OrderId);
}
