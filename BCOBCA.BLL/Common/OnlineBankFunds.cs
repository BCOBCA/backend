using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Common;

public static class OnlineBankFunds
{
    public static async Task ReserveUnallocatedAsync(ICommerceStore store,Guid checkoutId,Guid userId,Guid rootOrderId,CancellationToken ct)
    {
        if(!store.HasTransaction)throw new InvalidOperationException("Online money reservations require a transaction.");
        foreach(var source in await store.Set<OnlineBankReceipt>().Where(r=>r.CheckoutGroupId==checkoutId&&r.UserId==userId).ToArrayAsync(ct))
        {
            var allocated=await store.Set<PlatformReceipt>().Where(r=>r.OnlineBankReceiptId==source.Id).SumAsync(r=>r.Amount,ct);
            var reserved=await store.Set<Refund>().Where(r=>r.OnlineBankReceiptId==source.Id&&r.Status!="REJECTED").SumAsync(r=>r.Amount,ct);
            var amount=source.Amount-allocated-reserved;if(amount<=0)continue;
            var refund=new Refund{PaymentId=source.PaymentId,OnlineBankReceiptId=source.Id,Amount=amount,Mode="UNALLOCATED_PAYMENT",Destination="USER_WALLET",Status="PENDING",ReturnStage="ESCALATED",Reason="Tiền ngân hàng chưa phân bổ sau khi kết thúc phiên hoặc phần thanh toán dư; chờ admin xác minh hoàn vào ví.",IdempotencyKey="unallocated:"+source.Id,RequestHash="unallocated:"+source.Id};
            store.Set<Refund>().Add(refund);
            store.Set<AfterSalesEvent>().Add(new(){OrderId=rootOrderId,RefundId=refund.Id,Action="UNALLOCATED_PAYMENT_REVIEW",Reason=refund.Reason});
            await UserNotifications.AddAsync(store,userId,"PAYMENT_REVIEW","Đã ghi nhận tiền cần xử lý",$"Đã nhận {amount:N0}đ chưa phân bổ; hồ sơ hoàn tiền đã được chuyển admin.","Refund",refund.Id,ct);
            foreach(var admin in await store.Set<Account>().Where(a=>a.Status==1&&(a.Role=="Admin"||a.Role=="SuperAdmin")).Select(a=>a.Id).ToArrayAsync(ct))await UserNotifications.AddAccountAsync(store,admin,"PAYMENT_REVIEW","Cần đối soát tiền PayOS",refund.Reason,"Refund",refund.Id,ct);
            await store.SaveChangesAsync(ct);
        }
    }
}
