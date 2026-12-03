using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class AdminFinanceService
{
    // The attention badge and its drill-down describe orders, not settlement rows.
    // Keep historical unresolved orders even when no seller/settlement was created.
    private IQueryable<Order> FinancialReviewOrders(DateTimeOffset at)=>store.Set<Order>().Where(o=>o.CreatedAt<at
        &&(o.FinanceReviewRequired||PlatformFeeRules.ProvisionalFundingOrderIds(store).Contains(o.Id)
            ||o.DeliveredAt!=null&&o.DeliveredAt<at&&o.PlatformFeeRateSnapshot==null));

    private IQueryable<FinanceRecordDto> FinancialReviewRecords(DateTimeOffset at)
    {
        var provisional=PlatformFeeRules.ProvisionalFundingOrderIds(store);
        var names=store.Set<Store>().IgnoreQueryFilters();
        return from order in FinancialReviewOrders(at)
               let shop=store.Set<OrderItem>().Where(i=>i.OrderId==order.Id).OrderBy(i=>i.Id).Select(i=>i.StoreId).FirstOrDefault()
               let cause=store.Set<AuditLog>().Where(a=>a.EntityType=="Order"&&a.EntityId==order.Id&&a.Action.StartsWith("FINANCE_REVIEW_"))
                   .OrderByDescending(a=>a.CreatedAt).ThenBy(a=>a.Id).Select(a=>a.Action).FirstOrDefault()
               select new FinanceRecordDto{
                   Id=order.Id,OrderId=order.Id,Type="FINANCE_REVIEW_ORDER",Code=order.OrderCode,StoreId=shop,
                   StoreName=names.Where(s=>s.Id==shop).Select(s=>s.Name).FirstOrDefault()??"Chưa xác định cửa hàng",
                   Amount=order.TotalAmount,Status="FINANCE_REVIEW",Reference=order.OrderCode,CreatedAt=order.CreatedAt,
                   PaymentMethod=store.Set<Payment>().Where(p=>p.OrderId==order.Id).Select(p=>p.PaymentMethod).FirstOrDefault()??"",
                   Reason=(order.DeliveredAt!=null&&order.DeliveredAt<at&&order.PlatformFeeRateSnapshot==null||cause=="FINANCE_REVIEW_MISSING_FEE"
                       ?"Thiếu tỷ lệ phí sàn gốc; cần đối chiếu dữ liệu lúc đặt đơn."
                       :provisional.Contains(order.Id)?"Chưa xác định đủ nguồn tài trợ voucher gốc của đơn."
                       :cause=="FINANCE_REVIEW_COD_COLLECTION"?"Chưa đủ bằng chứng GHN đã thu đủ tiền COD."
                       :cause=="FINANCE_REVIEW_PAYMENT_EVIDENCE"?"Chưa đủ bằng chứng khách đã thanh toán."
                       :cause=="FINANCE_REVIEW_INCOMPLETE_ACCRUAL"?"Dữ liệu tích lũy hoặc quyết toán của đơn chưa đầy đủ."
                       :"Đơn đang được đánh dấu cần đối chiếu dữ liệu tài chính gốc.")
                       +" Số tiền hiển thị là tổng tiền đơn, không phải khoản thu hoặc chi mới."
               };
    }
}
