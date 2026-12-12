using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class AfterSalesService
{
    private async Task<string> OwnedEvidenceAsync(Guid actor,string[] values,bool required,CancellationToken ct)
    {
        var json = Evidence(values);
        if (required && values.Length == 0) throw new BusinessException("Cần ít nhất một ảnh hoặc video chứng minh sản phẩm.");
        var distinct = values.Distinct().ToArray();
        var count = await store.Set<AfterSalesAttachment>().CountAsync(a => a.UploaderAccountId == actor && distinct.Contains(a.Url)
            && (a.MediaType == "image/jpeg" || a.MediaType == "image/png" || a.MediaType == "image/webp" || a.MediaType == "video/mp4" || a.MediaType == "video/webm"),ct);
        if (count != distinct.Length) throw new BusinessException("Bằng chứng phải là ảnh/video do chính bạn tải lên.");
        return json;
    }

    public async Task ConfirmReturnAsync(Guid actor,Guid shop,Guid id,string reason,CancellationToken ct)
    {
        Reason(reason); await using var tx = await store.BeginTransactionAsync(ct);
        var (r,o) = await CaseAsync(id,ct); await ShopOrderAsync(actor,shop,o.Id,ct);
        if (r.Status != "PENDING" || r.ReturnStage != "WAITING_SHOP_CONFIRM") throw new BusinessException("Yêu cầu không chờ shop xác nhận hoàn hàng.",409);
        r.ReturnStage = "WAITING_RETURN";
        r.ShopResponseDueAt = DateTimeOffset.UtcNow.AddHours(await store.Set<MarketplaceFinanceConfiguration>().Select(c => c.ShopResponseHours).SingleAsync(ct));
        Event(actor,o.Id,"SHOP_CONFIRM_RETURN",reason,r.Id);
        await NotifyCaseAsync(o,"Shop đã xác nhận hoàn hàng",reason,ct);
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    public async Task<Guid> ShopComplainAsync(Guid actor,Guid shop,Guid refundId,ComplaintInput input,CancellationToken ct)
    {
        Reason(input.Subject); await using var tx = await store.BeginTransactionAsync(ct);
        var (r,o) = await CaseAsync(refundId,ct); await ShopOrderAsync(actor,shop,o.Id,ct);
        if (input.RefundId != refundId || r.Status != "PENDING" || r.ReturnStage != "ESCALATED") throw new BusinessException("Chỉ khiếu nại yêu cầu hoàn hàng đang có bất đồng.",409);
        var evidence = await OwnedEvidenceAsync(actor,input.Evidence,false,ct);
        var existing = await store.Set<OrderComplaint>().SingleOrDefaultAsync(c => c.OrderId == o.Id && c.Status != "RESOLVED" && c.Status != "REJECTED",ct);
        if (existing != null) return existing.Id;
        var complaint = new OrderComplaint { OrderId = o.Id,UserId = o.UserId,RefundId = r.Id,InitiatorAccountId = actor,InitiatorSide = "SHOP",Subject = input.Subject.Trim(),EvidenceJson = evidence };
        store.Set<OrderComplaint>().Add(complaint);
        Event(actor,o.Id,"SHOP_COMPLAINT_OPENED",input.Subject,r.Id,complaint.Id,evidence);
        await NotifyCaseAsync(o,"Shop đề nghị admin xem xét hoàn hàng",input.Subject,ct);
        await NotifyAdminsAsync(o,input.Subject,ct);
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct); return complaint.Id;
    }

    private Task NotifyCaseAsync(Order order,string title,string body,CancellationToken ct)
        => UserNotifications.AddAsync(store,order.UserId,"AFTER_SALES",title,body,"Order",order.Id,ct,body);

    private async Task NotifyAdminsAsync(Order order,string body,CancellationToken ct)
    {
        var admins = await store.Set<Account>().Where(a => a.Status == 1 && (a.Role == "Admin" || a.Role == "SuperAdmin")).Select(a => a.Id).ToArrayAsync(ct);
        foreach (var id in admins) await UserNotifications.AddAccountAsync(store,id,"AFTER_SALES","Khiếu nại đơn " + order.OrderCode,body,"Order",order.Id,ct);
    }
}
