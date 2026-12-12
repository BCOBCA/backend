using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class MarketplaceLedgerService
{
    private const string ConclusionAction="SHIPPING_CASE_CONCLUDED";
    private sealed record ShippingSource(Guid OrderId,string CaseType,Guid CaseId,Guid? RefundId,ShippingConclusionInput Conclusion,string Reason,string? ProviderReasonCode=null,DateTimeOffset? ProviderAt=null);
    private sealed class ShippingSourceRow
    {
        public Guid Id{get;init;} public Guid OrderId{get;init;} public string CaseType{get;init;}="";
        public Guid CaseId{get;init;} public Guid? RefundId{get;init;} public string Details{get;init;}="";
        public DateTimeOffset At{get;init;}
    }
    private IQueryable<ShippingSourceRow> ShippingSources()=>
        (from a in store.Set<AuditLog>() join c in store.Set<OrderComplaint>() on a.EntityId equals c.Id
         where a.Action==ConclusionAction&&a.EntityType=="ShippingConclusion:COMPLAINT"&&c.Status=="RESOLVED"
            &&!store.Set<AuditLog>().Any(n=>n.Action==ConclusionAction&&n.EntityType==a.EntityType&&n.EntityId==a.EntityId&&n.CreatedAt>a.CreatedAt)
         select new ShippingSourceRow{Id=a.Id,OrderId=c.OrderId,CaseType="COMPLAINT",CaseId=c.Id,RefundId=c.RefundId,Details=a.Details??"",At=a.CreatedAt})
        .Concat(from a in store.Set<AuditLog>() join r in store.Set<Refund>() on a.EntityId equals r.Id join p in store.Set<Payment>() on r.PaymentId equals p.Id
         where a.Action==ConclusionAction&&a.EntityType=="ShippingConclusion:REFUND"&&r.Status!="REJECTED"
            &&(r.Status=="APPROVED"||r.Status=="COMPLETED"||r.ReturnStage=="WAITING_SHOP_CONFIRM"||r.ReturnStage=="WAITING_RETURN"||r.ReturnStage=="RETURN_CREATING"||r.ReturnStage=="WAITING_PICKUP"||r.ReturnStage=="IN_TRANSIT"||r.ReturnStage=="RECEIVED"||r.ReturnStage=="INSPECTING")
            &&!store.Set<AuditLog>().Any(n=>n.Action==ConclusionAction&&n.EntityType==a.EntityType&&n.EntityId==a.EntityId&&n.CreatedAt>a.CreatedAt)
         select new ShippingSourceRow{Id=a.Id,OrderId=p.OrderId,CaseType="REFUND",CaseId=r.Id,RefundId=r.Id,Details=a.Details??"",At=a.CreatedAt})
        .Concat(from a in store.Set<AuditLog>() join s in store.Set<Shipment>() on a.EntityId equals s.Id
         where a.Action=="GHN_FAILURE_REASON_VERIFIED"&&a.EntityType=="Shipment"&&(s.Status=="returned"||s.Status=="lost"||s.Status=="damage"||s.Status=="scrap"||s.Status=="cancel"||s.Status=="CANCELLED")
            &&store.Set<Order>().Any(o=>o.Id==s.OrderId&&o.DeliveredAt==null)
            &&!store.Set<AuditLog>().Any(n=>n.Action==a.Action&&n.EntityId==a.EntityId&&n.CreatedAt>a.CreatedAt)
         select new ShippingSourceRow{Id=a.Id,OrderId=s.OrderId,CaseType="GHN",CaseId=s.Id,RefundId=null,Details=a.Details??"",At=a.CreatedAt});

    private static ShippingSource ReadShippingSource(ShippingSourceRow row)
    {
        ShippingSource? source;
        try{source=JsonSerializer.Deserialize<ShippingSource>(row.Details);}
        catch(JsonException){throw new BusinessException("Kết luận phí chưa có dữ liệu có cấu trúc hợp lệ.",409);}
        if(source==null||source.Conclusion==null||source.OrderId!=row.OrderId||source.CaseType!=row.CaseType||source.CaseId!=row.CaseId
            ||source.RefundId!=row.RefundId||!ShippingOutcomeRules.CaseCause(source.Conclusion.Cause))
            throw new BusinessException("Kết luận phí không khớp hồ sơ gốc.",409);
        return source;
    }

    public async Task<ShippingConclusionDto?> ShippingConclusionAsync(Guid actor,string caseType,Guid caseId,CancellationToken ct)
    {
        await RequireAdminAsync(actor,ct);
        if(caseType is not("COMPLAINT" or "REFUND"))throw new BusinessException("Loại hồ sơ không hợp lệ.");
        var row=await ShippingSources().Where(a=>a.CaseType==caseType&&a.CaseId==caseId).SingleOrDefaultAsync(ct);
        if(row==null)return null;var source=ReadShippingSource(row);
        return new(row.Id,source.Conclusion.Cause,source.Conclusion.EvidenceReference,row.At);
    }

    public async Task RecordShippingConclusionAsync(Guid actor,string caseType,Guid caseId,ShippingConclusionInput input,CancellationToken ct)
    {
        if(caseType is not("COMPLAINT" or "REFUND")||!ShippingOutcomeRules.CaseCause(input.Cause))throw new BusinessException("Kết luận trách nhiệm phí không hợp lệ.");
        Reference(input.EvidenceReference);input=input with{EvidenceReference=input.EvidenceReference.Trim()};
        await using var tx=store.HasTransaction?null:await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);
        Guid orderId;Guid? refundId;DateTimeOffset caseAt;string reason;
        if(caseType=="COMPLAINT")
        {
            var c=await store.Set<OrderComplaint>().FromSqlInterpolated($"SELECT *, xmin FROM \"OrderComplaints\" WHERE \"Id\"={caseId} FOR UPDATE").AsNoTracking().SingleOrDefaultAsync(ct)
                ??throw new BusinessException("Không tìm thấy hồ sơ khiếu nại.",404);
            if(c.Status!="RESOLVED")throw new BusinessException("Cần kết luận hồ sơ khiếu nại trước khi phân bổ phí.",409);
            orderId=c.OrderId;refundId=c.RefundId;caseAt=c.CreatedAt;reason=c.Resolution;
        }
        else
        {
            var r=await store.Set<Refund>().FromSqlInterpolated($"SELECT *, xmin FROM \"Refunds\" WHERE \"Id\"={caseId} FOR UPDATE").AsNoTracking().SingleOrDefaultAsync(ct)
                ??throw new BusinessException("Không tìm thấy hồ sơ trả hàng.",404);
            if(r.Status is "REJECTED"||r.Status is not("APPROVED" or "COMPLETED")&&r.ReturnStage is not("WAITING_SHOP_CONFIRM" or "WAITING_RETURN" or "RETURN_CREATING" or "WAITING_PICKUP" or "IN_TRANSIT" or "RECEIVED" or "INSPECTING"))
                throw new BusinessException("Cần hồ sơ trả hàng đã được chấp nhận hoặc kết luận.",409);
            orderId=await store.Set<Payment>().Where(p=>p.Id==r.PaymentId).Select(p=>p.OrderId).SingleAsync(ct);refundId=r.Id;caseAt=r.CreatedAt;reason=r.Reason;
        }
        var order=await store.Set<Order>().AsNoTracking().SingleAsync(o=>o.Id==orderId,ct);
        if(input.Cause=="SUCCESS"&&(order.DeliveredAt==null||order.Status is not("DELIVERED" or "COMPLETED")))throw new BusinessException("Cần đơn đã giao thành công để giữ phân bổ theo voucher.",409);
        if(input.Cause is "CUSTOMER_REFUSAL" or "CUSTOMER_UNREACHABLE" or "CUSTOMER_CHANGE_IN_TRANSIT")
        {
            if(order.DeliveredAt!=null||!await store.Set<Shipment>().AnyAsync(s=>s.OrderId==orderId&&s.Carrier=="GHN"
                &&(s.Status=="returned"||s.Status=="return"||s.Status=="returning"||s.Status=="delivery_fail"||s.Status=="cancel"||s.Status=="CANCELLED"),ct))
                throw new BusinessException("Cần kết quả giao thất bại trước khi khách nhận hàng để kết luận nguyên nhân này.",409);
        }
        if(input.Cause=="CUSTOMER_CHANGE_AFTER_DELIVERY")
        {
            var policy=input.CustomerPolicy??throw new BusinessException("Cần chính sách đã công bố và bằng chứng thông báo trước cho khách.");
            Reference(policy.Version);Reference(policy.PublicationReference);Reference(policy.DisclosureReference);
            var refund=refundId==null?null:await store.Set<Refund>().AsNoTracking().SingleAsync(r=>r.Id==refundId,ct);
            if(order.DeliveredAt==null||refund==null||refund.Mode!="RETURN_REFUND"||policy.PublishedAt==default||policy.DisclosedAt==default||policy.PublishedAt>order.CreatedAt
                ||policy.DisclosedAt>caseAt||policy.DisclosedAt>refund.CreatedAt||policy.DisclosedAt<policy.PublishedAt)
                throw new BusinessException("Chính sách hoàn hàng phải được công bố trước đơn hàng và thông báo trước yêu cầu trả hàng.",409);
        }
        var source=new ShippingSource(orderId,caseType,caseId,refundId,input,reason);
        var old=await ShippingSources().Where(a=>a.CaseType==caseType&&a.CaseId==caseId).SingleOrDefaultAsync(ct);
        if(old!=null)
        {
            var previous=ReadShippingSource(old);
            if(previous.Conclusion==input){if(tx!=null)await tx.CommitAsync(ct);return;}
            if(!ShippingOutcomeRules.Interim(previous.Conclusion.Cause))throw new BusinessException("Hồ sơ đã có kết luận trách nhiệm. Cần đối soát thay đổi qua nghiệp vụ điều chỉnh có lịch sử.",409);
        }
        var at=DateTimeOffset.UtcNow;if(old!=null&&at<=old.At)at=old.At.AddTicks(10);
        store.Set<AuditLog>().Add(new(){AccountId=actor,EntityType="ShippingConclusion:"+caseType,EntityId=caseId,Action=ConclusionAction,CreatedAt=at,Details=JsonSerializer.Serialize(source)});
        store.Set<AfterSalesEvent>().Add(new(){ActorAccountId=actor,OrderId=orderId,ComplaintId=caseType=="COMPLAINT"?caseId:null,RefundId=refundId,
            Action="SHIPPING_CONCLUSION",Reason="Kết luận trách nhiệm vận chuyển: "+input.Cause+". Hệ thống tự phân bổ các phí thực tế theo chứng từ "+input.EvidenceReference+"; chưa thực hiện hoàn tiền."});
        await store.SaveChangesAsync(ct);if(tx!=null)await tx.CommitAsync(ct);
    }
}
