using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class AdminFinanceService
{
    private async Task<FinanceRecordDto[]> EnrichPaymentRecordsAsync(FinanceRecordDto[] rows,DateTimeOffset at,CancellationToken ct)
    {
        var ids=rows.Where(r=>r.Type is "ONLINE_CAPTURE" or "WALLET_PAYMENT" or "COD_COLLECTION" or "REFUND_COMPLETED").Select(r=>r.OrderId).Distinct().ToArray();
        if(ids.Length==0)return rows;
        var metadata=await store.Set<Order>().AsNoTracking().Where(o=>ids.Contains(o.Id)).Select(o=>new {
            o.Id,CustomerName=store.Set<User>().Where(u=>u.Id==o.UserId).Select(u=>u.FullName).FirstOrDefault()??o.RecipientName,
            StoreName=store.Set<OrderItem>().Where(i=>i.OrderId==o.Id).Select(i=>i.StoreId).Distinct().Count()>1?"Nhiều cửa hàng":
                (from item in store.Set<OrderItem>() join shop in store.Set<Store>().IgnoreQueryFilters() on item.StoreId equals shop.Id where item.OrderId==o.Id select shop.Name).FirstOrDefault()??"Cửa hàng cũ",
            PaymentAmount=store.Set<Payment>().Where(p=>p.OrderId==o.Id).Select(p=>p.Amount).FirstOrDefault(),
            Refunded=(from refund in store.Set<Refund>() join payment in store.Set<Payment>() on refund.PaymentId equals payment.Id
                      where payment.OrderId==o.Id&&refund.Status=="COMPLETED"&&refund.CompletedAt<at select (decimal?)(refund.Amount-refund.ShippingDeductionAmount)).Sum()??0m
        }).ToDictionaryAsync(m=>m.Id,ct);
        return rows.Select(r=>r.OrderId is {} id&&metadata.TryGetValue(id,out var m)
            ? r with {CustomerName=m.CustomerName,StoreName=m.StoreName,RefundedAmount=m.Refunded,PaymentStatus=m.Refunded>0?(m.Refunded>=m.PaymentAmount?"REFUNDED":"PARTIALLY_REFUNDED"):"PAID"}:r).ToArray();
    }
}
