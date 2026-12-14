using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace BCOBCA.BLL.Services;

public sealed partial class ReturnShipmentService
{
    public async Task<bool> ProcessOneAsync(CancellationToken ct)
    {
        Guid id;int attempt,shop;string payload,reference,tracking;bool cancel,reconcileOnly;
        await using (var tx = await store.BeginTransactionAsync(ct))
        {
            var now = DateTimeOffset.UtcNow;
            var s = await store.Set<ReturnShipment>().Where(s => s.Status != "DELIVERED" && s.Status != "CANCELLED" && s.Status != "FAILED" && (s.NextAttemptAt == null || s.NextAttemptAt <= now)).OrderBy(s => s.NextAttemptAt).ThenBy(s => s.Id).FirstOrDefaultAsync(ct);
            if (s == null) return false;
            var refund = await store.Set<Refund>().SingleAsync(r => r.Id == s.RefundId,ct);
            if (ReturnWorkflow.Closed(refund) && s.TrackingCode == "" && s.CreationAttempts == 0 && s.Status != "RECONCILE_REQUIRED")
            { s.Status = "CANCELLED";s.NextAttemptAt = null;await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return true; }
            if (refund.ReturnStage == "ESCALATED" && s.TrackingCode == "" && s.CreationAttempts == 0 && s.Status == "PENDING")
            { s.NextAttemptAt = now.AddMinutes(2);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return true; }
            cancel = ReturnWorkflow.Closed(refund) || refund.ReturnStage == "CANCEL_PENDING" || s.Status == "CANCEL_REQUESTED";
            reconcileOnly = s.Status == "RECONCILE_REQUIRED";
            id = s.Id;shop = s.GhnShopId;payload = s.RequestJson;reference = s.ClientReference;tracking = s.TrackingCode;
            s.CreationAttempts++;attempt = s.CreationAttempts;s.NextAttemptAt = now.AddMinutes(2);
            await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        }
        GhnOrderState? state;string code;bool cancelled = false,cancelBlocked = false;
        try
        {
            state = tracking != "" ? await client.ShipmentStateAsync(shop,tracking,ct) : attempt > 1 || cancel || reconcileOnly ? await client.FindShipmentByClientCodeAsync(shop,reference,ct) : null;
            if (state != null) { GhnLifecycleRules.Label(state.Status);ValidateState(state); }
            if (state == null && (cancel || reconcileOnly)) { code = tracking;cancelled = true; }
            else code = state?.OrderCode ?? await client.CreateShipmentAsync(shop,payload,ct);
            if (cancel && state != null)
            {
                if (state.Status == "cancel") cancelled = true;
                else if (GhnLifecycleRules.HasPickedUp(state.Status) || GhnLifecycleRules.IsTerminal(state.Status)) cancelBlocked = true;
                else { await client.CancelAsync(shop,code,ct);state = await client.ShipmentStateAsync(shop,code,ct);ValidateState(state);cancelled = state.Status == "cancel"; }
            }
        }
        catch (BusinessException)
        {
            await using var retry = await store.BeginTransactionAsync(ct);
            var failed = await store.Set<ReturnShipment>().SingleAsync(s => s.Id == id,ct);await store.ReloadAsync(failed,ct);
            if (failed.CreationAttempts == attempt && !ReturnWorkflow.TerminalShipment(failed.Status))
            { failed.FailureReason = "Chưa xác minh được kết quả GHN; hệ thống sẽ đối chiếu trước khi thử lại.";failed.NextAttemptAt = DateTimeOffset.UtcNow.AddMinutes(5);await store.SaveChangesAsync(ct); }
            await retry.CommitAsync(ct);return true;
        }
        await using (var tx = await store.BeginTransactionAsync(ct))
        {
            var s = await store.Set<ReturnShipment>().SingleAsync(s => s.Id == id,ct);await store.ReloadAsync(s,ct);
            if (s.CreationAttempts != attempt || ReturnWorkflow.TerminalShipment(s.Status)) return true;
            if (s.TrackingCode != "" && s.TrackingCode != code) throw new BusinessException("Mã vận đơn hoàn không khớp.",409);
            if (state?.UpdatedAt != null && s.ProviderUpdatedAt > state.UpdatedAt) return true;
            var refund = await store.Set<Refund>().SingleAsync(r => r.Id == s.RefundId,ct);await store.ReloadAsync(refund,ct);
            var order = await (from p in store.Set<Payment>() join o in store.Set<Order>() on p.OrderId equals o.Id where p.Id == refund.PaymentId select o).SingleAsync(ct);
            var oldStatus = s.Status;var first = s.TrackingCode == "" && code != "";
            var freshCancel = cancel || s.Status == "CANCEL_REQUESTED" || refund.ReturnStage == "CANCEL_PENDING" || ReturnWorkflow.Closed(refund);
            s.TrackingCode = code;s.ProviderUpdatedAt = state?.UpdatedAt;s.NextAttemptAt = DateTimeOffset.UtcNow.AddMinutes(2);s.FailureReason = "";
            if (code != "") { refund.ReturnCarrier = "GHN";refund.ReturnTrackingCode = code; }
            if (cancelled)
            {
                s.Status = "CANCELLED";s.NextAttemptAt = null;
                if (refund.ReturnStage == "CANCEL_PENDING")
                {
                    await store.SaveChangesAsync(ct);
                    var decision = await store.Set<AfterSalesEvent>().Where(e => e.RefundId == refund.Id && e.Action == "ADMIN_REJECT_PENDING").OrderByDescending(e => e.CreatedAt).FirstOrDefaultAsync(ct);
                    if (decision?.ActorAccountId is { } actor)
                    {
                        await ReturnWorkflow.RejectAsync(store,refund,actor,decision.Reason,ct);
                        store.Set<AfterSalesEvent>().Add(new() { ActorAccountId = actor,OrderId = order.Id,RefundId = refund.Id,Action = "ADMIN_REJECT",Reason = decision.Reason });
                        await UserNotifications.AddAsync(store,order.UserId,"AFTER_SALES","Đã xác minh hủy vận đơn và bác yêu cầu hoàn",decision.Reason,"Order",order.Id,ct);
                    }
                    else { refund.ReturnStage = "ESCALATED";await NotifyAdmins(order,"Cần đối chiếu quyết định bác hồ sơ sau khi hủy vận đơn.",ct); }
                }
                else if (reconcileOnly && refund.Status == "PENDING") { refund.ReturnStage = "ESCALATED";refund.StageDueAt = null; }
            }
            else if (state?.Status == "delivered")
            {
                s.Status = "DELIVERED";s.DeliveredAt = state.UpdatedAt ?? DateTimeOffset.UtcNow;s.NextAttemptAt = null;refund.ReturnReceivedAt ??= s.DeliveredAt;
                if (refund.ReturnStage == "CANCEL_PENDING") { refund.ReturnStage = "ESCALATED";refund.StageDueAt = null;await NotifyAdmins(order,"Hàng đã giao hoàn trong khi yêu cầu hủy; cần admin xem xét.",ct); }
                else if (ReturnWorkflow.CarrierCanAdvance(refund)) { refund.ReturnStage = "RECEIVED";refund.StageDueAt = await ReturnWorkflow.NextDeadlineAsync(store,ct); }
            }
            else if (state?.Status is "cancel" or "returned" or "lost" or "damage" or "scrap")
            {
                s.Status = state.Status == "cancel" ? "CANCELLED" : "FAILED";s.NextAttemptAt = null;
                if (refund.Status == "PENDING") { refund.ReturnStage = "ESCALATED";refund.StageDueAt = null;await NotifyAdmins(order,"Vận đơn hoàn gặp sự cố: " + state.Status,ct); }
            }
            else if (state?.Status == "exception")
            {
                s.Status = "RECONCILE_REQUIRED";s.NextAttemptAt = DateTimeOffset.UtcNow.AddMinutes(5);s.FailureReason = "GHN báo sự cố cần đối soát; chưa cho phép tạo vận đơn thay thế.";
                if (refund.Status == "PENDING") { refund.ReturnStage = "ESCALATED";refund.StageDueAt = null; }
                if (oldStatus != s.Status) await NotifyAdmins(order,s.FailureReason,ct);
            }
            else if (freshCancel && !cancelBlocked) { s.Status = "CANCEL_REQUESTED";s.NextAttemptAt = cancel ? DateTimeOffset.UtcNow.AddMinutes(2) : DateTimeOffset.UtcNow; }
            else
            {
                s.Status = state?.Status ?? "ready_to_pick";
                if (cancelBlocked && refund.ReturnStage == "CANCEL_PENDING")
                { refund.ReturnStage = "ESCALATED";refund.StageDueAt = null;s.FailureReason = "GHN đã lấy hàng hoặc vận đơn không thể hủy; cần admin xử lý.";await NotifyAdmins(order,s.FailureReason,ct); }
                else if (ReturnWorkflow.CarrierCanAdvance(refund))
                {
                    var wasInTransit=refund.ReturnStage=="IN_TRANSIT";
                    refund.ReturnStage = s.Status is "ready_to_pick" or "picking" ? "WAITING_PICKUP" : "IN_TRANSIT";
                    if(refund.ReturnStage=="IN_TRANSIT")
                    {
                        var maximum=s.CreatedAt.AddHours(Math.Clamp(config?.GetValue<int?>("Returns:InTransitMaxHours")??168,1,2160));
                        var progress=DateTimeOffset.UtcNow.AddHours(Math.Clamp(config?.GetValue<int?>("Returns:NoProgressHours")??72,1,720));
                        if(!wasInTransit||refund.StageDueAt==null||oldStatus!=s.Status)refund.StageDueAt=progress<maximum?progress:maximum;
                    }
                }
            }
            if (first || oldStatus != s.Status)
            {
                store.Set<AfterSalesEvent>().Add(new() { OrderId = order.Id,RefundId = refund.Id,Action = "RETURN_SHIPMENT_" + s.Status,Reason = "GHN · " + code + " · Lần " + s.AttemptNumber + " · " + s.Status });
                await UserNotifications.AddAsync(store,order.UserId,"AFTER_SALES","Cập nhật vận đơn hoàn hàng",s.Status + " · " + code,"Order",order.Id,ct);
            }
            await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        }
        return true;
    }

    private static void ValidateState(GhnOrderState state)
    { _ = GhnLifecycleRules.Label(state.Status);if (state.CodAmount != 0 || state.UpdatedAt > DateTimeOffset.UtcNow.AddMinutes(5)) throw new BusinessException("Kết quả vận đơn hoàn GHN không hợp lệ.",409); }
    private async Task NotifyAdmins(Order order,string reason,CancellationToken ct)
    {
        foreach (var actor in await store.Set<Account>().Where(a => a.Status == 1 && (a.Role == "Admin" || a.Role == "SuperAdmin")).Select(a => a.Id).ToArrayAsync(ct))
            await UserNotifications.AddAccountAsync(store,actor,"AFTER_SALES","Cần xử lý hoàn hàng " + order.OrderCode,reason,"Order",order.Id,ct);
    }
}
