using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class RefundSettlementService
{
    private async Task HandleUnallocatedAsync(Guid actor,Refund refund,RefundStatusRequest input,CancellationToken ct)
    {
        if(refund.OnlineBankReceiptId==null||refund.Destination!="USER_WALLET"||input.RestockReturnedItems||refund.ShippingDeductionAmount!=0||refund.ShippingRefundAmount!=0)throw new BusinessException("Hồ sơ tiền chưa phân bổ không hợp lệ.",409);
        var source=await store.Set<OnlineBankReceipt>().SingleAsync(r=>r.Id==refund.OnlineBankReceiptId,ct);
        await RefundMoneyRules.LockPaymentByIdAsync(store,source.PaymentId,ct);await store.ReloadAsync(refund,ct);
        var order=await (from p in store.Set<Payment>() join o in store.Set<Order>() on p.OrderId equals o.Id where p.Id==source.PaymentId select o).SingleAsync(ct);
        if(refund.PaymentId!=source.PaymentId||order.UserId!=source.UserId||source.CheckoutGroupId!=(order.CheckoutGroupId??order.Id)||refund.Amount<=0)throw new BusinessException("Nguồn tiền không khớp chủ sở hữu hoặc phiên thanh toán.",409);
        var allocated=await store.Set<PlatformReceipt>().Where(r=>r.OnlineBankReceiptId==source.Id).SumAsync(r=>r.Amount,ct);
        var other=await store.Set<Refund>().Where(r=>r.OnlineBankReceiptId==source.Id&&r.Id!=refund.Id&&r.Status!="REJECTED").SumAsync(r=>r.Amount,ct);
        if(refund.Amount>source.Amount-allocated-other)throw new BusinessException("Tiền hoàn vượt phần nguồn ngân hàng chưa phân bổ.",409);
        if(refund.Status==input.Status)return;
        if(input.Status=="APPROVED"&&refund.Status=="PENDING") { refund.Status="APPROVED";refund.ReturnStage="APPROVED_REFUND";refund.StageDueAt=null; }
        else if(input.Status=="COMPLETED"&&refund.Status=="APPROVED")
        {
            var payment=await store.Set<Payment>().SingleAsync(p=>p.Id==refund.PaymentId,ct);
            await UserWalletRefunds.CreditAsync(store,order,payment,refund,ct);
            refund.Status="COMPLETED";refund.ReturnStage="COMPLETED";refund.CompletedAt=DateTimeOffset.UtcNow;refund.ClosedAt=refund.CompletedAt;
            await UserNotifications.AddAsync(store,source.UserId,"REFUND_COMPLETED","Đã hoàn tiền chưa phân bổ",$"{refund.Amount:N0}đ đã được cộng vào ví người dùng.","Refund",refund.Id,ct);
        }
        else throw new BusinessException("Tiền đã nhận của khách cần được đối soát và hoàn; không bác nghĩa vụ hoặc thay đổi thanh toán đơn từ luồng này.",409);
        Audit(actor,"UNALLOCATED_REFUND_"+input.Status,"Refund",refund.Id);
        store.Set<AfterSalesEvent>().Add(new(){ActorAccountId=actor,OrderId=order.Id,RefundId=refund.Id,Action="UNALLOCATED_REFUND_"+input.Status,Reason=input.Reason});
    }
}
