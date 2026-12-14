using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace BCOBCA.BLL.Services;

public sealed partial class AfterSalesService(ICommerceStore store,MarketplaceLedgerService ledger,IConfiguration? config = null)
{
    private static void Reason(string value)
    { if (string.IsNullOrWhiteSpace(value) || value.Trim().Length < 5 || value.Length > 2000) throw new BusinessException("Nội dung cần từ 5 đến 2.000 ký tự."); }
    private static string Evidence(string[] values)
    {
        if (values == null || values.Length > 8 || values.Any(v => string.IsNullOrWhiteSpace(v) || v.Length > 2048 || !Uri.TryCreate(v,UriKind.Absolute,out var u) || u.Scheme is not ("https" or "http"))) throw new BusinessException("Tối đa 8 liên kết ảnh/video minh chứng hợp lệ.");
        return JsonSerializer.Serialize(values);
    }
    private void Event(Guid? actor,Guid order,string action,string reason,Guid? refund = null,Guid? complaint = null,string evidence = "[]")
        => store.Set<AfterSalesEvent>().Add(new AfterSalesEvent { ActorAccountId = actor,OrderId = order,Action = action,Reason = reason,RefundId = refund,ComplaintId = complaint,EvidenceJson = evidence });
    public Task<Guid> RequestAsync(Guid userId,Guid orderId,string key,ReturnCaseInput input,CancellationToken ct)
        => RequestCoreAsync(userId,orderId,key,input,null,ct);
    public async Task<Guid> ExceptionAsync(Guid actor,Guid orderId,string key,ReturnCaseInput input,CancellationToken ct)
    {
        await ledger.RequireAdminAsync(actor,ct);
        var user = await store.Set<Order>().Where(o => o.Id == orderId).Select(o => (Guid?)o.UserId).SingleOrDefaultAsync(ct) ?? throw new BusinessException("Không tìm thấy đơn.",404);
        return await RequestCoreAsync(user,orderId,key,input,actor,ct);
    }
    private async Task<Guid> RequestCoreAsync(Guid userId,Guid orderId,string key,ReturnCaseInput input,Guid? adminActor,CancellationToken ct)
    {
        Reason(input.Reason);var evidence = Evidence(input.Evidence);
        if (input.Mode is not ("RETURN_REFUND" or "REFUND_ONLY") || input.Items == null || input.Items.Length > 100
            || input.Items.Any(i => i == null) || input.Items.Select(i => i.OrderItemId).Distinct().Count() != input.Items.Length || string.IsNullOrWhiteSpace(key) || key.Length > 100) throw new BusinessException("Yêu cầu trả hàng không hợp lệ.");
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(input))));
        await using var tx = store.HasTransaction?null:await store.BeginTransactionAsync(ct);
        if (adminActor != null) await ledger.RequireAdminAsync(adminActor.Value,ct);
        var order = await store.Set<Order>().SingleOrDefaultAsync(o => o.Id == orderId && o.UserId == userId,ct) ?? throw new BusinessException("Không tìm thấy đơn của bạn.",404);
        var buyerActor = await store.Set<User>().Where(u => u.Id == userId).Select(u => u.AccountId).SingleAsync(ct);
        if (adminActor == null) await OwnedEvidenceAsync(buyerActor,input.Evidence,true,ct);
        if (input.ReasonCode is not ("DAMAGED" or "WRONG_ITEM" or "MISSING_ITEM" or "NOT_AS_DESCRIBED" or "DEFECTIVE" or "OTHER")) throw new BusinessException("Lý do hoàn hàng không hợp lệ.");
        var payment = await store.Set<Payment>().SingleAsync(p => p.OrderId == orderId,ct);
        if(payment.PaymentMethod=="COD"&&!await CarrierCollectionRules.EarnedPayments(store).AnyAsync(e=>e.Payment.Id==payment.Id,ct))
            throw new BusinessException("Cần xác minh số tiền COD thực thu trước khi tạo nghĩa vụ hoàn tiền.",409);
        var prior = await store.Set<Refund>().SingleOrDefaultAsync(r => r.PaymentId == payment.Id && r.IdempotencyKey == key,ct);
        if (prior != null) { if (prior.RequestHash != hash) throw new BusinessException("Mã yêu cầu đã dùng cho nội dung khác.",409);return prior.Id; }
        var delivered = await SellerWalletRules.DeliveredAtAsync(store,orderId,order.DeliveredAt ?? order.CompletedAt,ct);
        var preDelivery = adminActor != null && input.Mode == "REFUND_ONLY" && await PreDeliveryIncidents.VerifiedAsync(store,order,ct);
        if (!preDelivery && order.Status is not ("DELIVERED" or "COMPLETED" or "RETURNED") || order.PaymentStatus is not ("PAID" or "PARTIALLY_REFUNDED")
            || adminActor == null && (order.Status == "RETURNED" || !SellerWalletRules.InReturnWindow(delivered,DateTimeOffset.UtcNow))) throw new BusinessException("Chỉ tạo yêu cầu trong 7 ngày từ khi giao thành công và đã thanh toán. Ngoại lệ sau hạn cần admin xác minh.",409);
        if (await store.Set<Refund>().AnyAsync(r => r.PaymentId == payment.Id && r.OnlineBankReceiptId == null && r.Mode!="SHIPPING_FEE_REFUND"&&r.Mode!="RETURN_FEE_REFUND"&&(r.Status == "PENDING" || r.Status == "APPROVED"),ct)) throw new BusinessException("Đơn đang có yêu cầu xử lý. Hãy theo dõi yêu cầu hiện tại.",409);
        var items = await store.Set<OrderItem>().Where(i => i.OrderId == orderId).ToArrayAsync(ct);
        var selected = input.Items.Length == 0 ? items.Select(i => new ReturnLineInput(i.Id,i.Quantity)).ToArray() : input.Items;
        var refund = new Refund { Destination = "USER_WALLET", PaymentId = payment.Id,IdempotencyKey = key,RequestHash = hash,Reason = input.Reason.Trim(),Mode = input.Mode,ReturnStage = "WAITING_SHOP",EvidenceJson = evidence,Status = "PENDING",CreatedAt = DateTimeOffset.UtcNow };
        if (preDelivery) refund.Mode = PreDeliveryIncidents.RefundMode;
        decimal subsidyTotal = 0;
        refund.ReasonCode = input.ReasonCode;
        var sellerGross = new List<(Guid BrandId,Guid? StoreId,decimal Amount)>();
        var hours = await store.Set<MarketplaceFinanceConfiguration>().Select(c => c.ShopResponseHours).SingleAsync(ct);refund.ShopResponseDueAt = refund.CreatedAt.AddHours(hours);refund.StageDueAt = refund.ShopResponseDueAt;
        foreach (var line in selected)
        {
            var item = items.SingleOrDefault(i => i.Id == line.OrderItemId) ?? throw new BusinessException("Sản phẩm không thuộc đơn hàng.",404);
            var returned = await (from l in store.Set<RefundLine>() join r in store.Set<Refund>() on l.RefundId equals r.Id
                                  where l.OrderItemId == item.Id && r.Status != "REJECTED" select (int?)l.Quantity).SumAsync(ct) ?? 0;
            var quantity = input.Items.Length == 0 ? item.Quantity-returned : line.Quantity;
            if (quantity == 0 && input.Items.Length == 0) continue;
            var amount = MarketplaceMoneyRules.QuantityRefund(item.TotalPrice,item.Quantity,returned,quantity);
            var subsidy = MarketplaceMoneyRules.QuantityRefund(item.PlatformVoucherSubsidy,item.Quantity,returned,quantity);
            subsidyTotal += subsidy;
            sellerGross.Add((item.BrandId,item.StoreId,amount+subsidy));
            store.Set<RefundLine>().Add(new RefundLine { RefundId = refund.Id,OrderItemId = item.Id,Quantity = quantity,Amount = amount,PlatformVoucherSubsidy = subsidy });refund.Amount += amount;
        }
        var completed = await store.Set<Refund>().Where(r => r.PaymentId == payment.Id && r.OnlineBankReceiptId == null && r.Mode!="RETURN_FEE_REFUND"&&(r.Status == "COMPLETED"||r.Status=="PENDING"||r.Status=="APPROVED")).SumAsync(r => r.Amount,ct);
        if (preDelivery)
        {
            if (selected.Length != items.Length || selected.Any(l => l.Quantity != items.Single(i => i.Id == l.OrderItemId).Quantity)) throw new BusinessException("Sự cố toàn vận đơn trước giao cần xác định toàn bộ hàng hóa của đơn.",409);
            var remaining = await RefundMoneyRules.RemainingOriginalAsync(store,payment,order,ct);
            refund.ShippingRefundAmount = remaining.Shipping;refund.Amount += remaining.Shipping;
        }
        if (refund.Amount < 0 || refund.Amount == 0 && subsidyTotal == 0 && !order.FinanceReviewRequired || refund.Amount > payment.Amount-completed) throw new BusinessException("Số tiền hoàn vượt thanh toán còn lại hoặc sản phẩm không có giá trị cần điều chỉnh.",409);
        await store.Set<SellerSettlement>().Where(s => s.Status == "PENDING" && store.Set<SellerOrder>().Any(o => o.Id == s.SellerOrderId && o.OrderId == orderId))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.NetAmount,x => x.NetAmount),ct);
        store.Set<Refund>().Add(refund);
        var actor = adminActor ?? await store.Set<User>().Where(u => u.Id == userId).Select(u => u.AccountId).SingleAsync(ct);
        var credited = await (from s in store.Set<SellerSettlement>().AsNoTracking() join so in store.Set<SellerOrder>() on s.SellerOrderId equals so.Id
                              where so.OrderId == orderId && (s.SettledAt != null || s.Status == "PAID") && s.StoreId != null orderby s.StoreId select s).ToArrayAsync(ct);
        foreach (var settlement in credited)
        {
            var gross = sellerGross.Where(v => v.BrandId == settlement.BrandId && v.StoreId == settlement.StoreId).Sum(v => v.Amount);
            if (gross <= 0 || settlement.GrossAmount <= 0) continue;
            var fee = decimal.Round((settlement.RefundedGross+gross)*settlement.FeeAmount/settlement.GrossAmount,2,MidpointRounding.AwayFromZero)-settlement.RefundedFee;
            await MarketplaceLedger.CoordinateAsync(store,settlement.StoreId!.Value,ct);
            MarketplaceLedger.Post(store,settlement.StoreId.Value,"RETURN_HOLD",-(gross-fee),$"return-hold:{refund.Id}:{settlement.Id}","Tạm giữ doanh thu đã quyết toán trong khi xác minh yêu cầu.",orderId,actor:actor,sourceId:refund.Id);
        }
        Event(actor,orderId,adminActor != null ? "ADMIN_EXCEPTION_REFUND" : "REQUEST_RETURN",input.Reason,refund.Id);
        await UserNotifications.AddAsync(store,userId,"RETURN_REQUEST","Yêu cầu trả hàng đơn "+order.OrderCode,"Đã tiếp nhận yêu cầu. Shop cần phản hồi trong "+hours+" giờ.","Order",orderId,ct,"Khách gửi yêu cầu trả hàng. Vui lòng phản hồi trong "+hours+" giờ.");
        await store.SaveChangesAsync(ct);if(tx!=null)await tx.CommitAsync(ct);return refund.Id;
    }
    private async Task<(Refund Refund,Order Order)> CaseAsync(Guid id,CancellationToken ct)
    {
        var result = await (from r in store.Set<Refund>() join p in store.Set<Payment>() on r.PaymentId equals p.Id join o in store.Set<Order>() on p.OrderId equals o.Id where r.Id == id select new { Refund = r,Order = o }).SingleOrDefaultAsync(ct)
            ?? throw new BusinessException("Không tìm thấy yêu cầu.",404);
        return (result.Refund,result.Order);
    }
    private async Task ShopOrderAsync(Guid actor,Guid shop,Guid order,CancellationToken ct)
    {
        await ledger.OwnStoreAsync(actor,shop,ct);
        if (!await store.Set<OrderItem>().AnyAsync(i => i.OrderId == order && i.StoreId == shop,ct)
            || await store.Set<OrderItem>().AnyAsync(i => i.OrderId == order && (i.StoreId == null || i.StoreId != shop),ct)) throw new BusinessException("Đơn không thuộc cửa hàng.",404);
    }
    public async Task DecideAsync(Guid actor,Guid shop,Guid id,ShopReturnDecision input,CancellationToken ct)
    {
        if(input.ShippingConclusion!=null)throw new BusinessException("Chỉ admin được kết luận trách nhiệm phí vận chuyển.",403);
        Reason(input.Reason);_ = Evidence(input.Evidence);await using var tx = await store.BeginTransactionAsync(ct);
        var (r,o) = await CaseAsync(id,ct);await ShopOrderAsync(actor,shop,o.Id,ct);
        if (r.Status != "PENDING" || r.ReturnStage != "WAITING_SHOP") throw new BusinessException("Yêu cầu đã được xử lý hoặc chuyển admin.",409);
        if ((r.StageDueAt ?? r.ShopResponseDueAt) <= DateTimeOffset.UtcNow) throw new BusinessException("Đã quá hạn phản hồi. Yêu cầu chuyển admin xử lý.",409);
        var actionEvidence = await OwnedEvidenceAsync(actor,input.Evidence,false,ct);
        if (input.Decision == "ACCEPT")
        { r.ReturnStage = r.Mode == "REFUND_ONLY" ? "APPROVED_REFUND" : "WAITING_RETURN";if (r.Mode == "REFUND_ONLY") r.Status = "APPROVED"; }
        else if (input.Decision == "REJECT") r.ReturnStage = "ESCALATED";
        else throw new BusinessException("Phương án xử lý không hợp lệ.");
        r.StageDueAt = r.ReturnStage == "WAITING_RETURN" ? await ReturnWorkflow.NextDeadlineAsync(store,ct) : null;
        r.ShopResponse = input.Reason.Trim();Event(actor,o.Id,"SHOP_"+input.Decision,input.Reason,r.Id,evidence:actionEvidence);
        await NotifyCaseAsync(o,"Shop đã phản hồi yêu cầu hoàn hàng",input.Reason,ct);
        await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }
    public async Task ShipmentAsync(Guid userId,Guid id,ReturnShipmentInput input,CancellationToken ct)
    {
        Reason(input.Reason);
        if (string.IsNullOrWhiteSpace(input.Carrier) || input.Carrier.Length > 100 || string.IsNullOrWhiteSpace(input.TrackingCode) || input.TrackingCode.Length > 100) throw new BusinessException("Cần tên đơn vị và mã vận đơn trả hàng.");
        await using var tx = await store.BeginTransactionAsync(ct);var (r,o) = await CaseAsync(id,ct);
        if (o.UserId != userId) throw new BusinessException("Không tìm thấy yêu cầu của bạn.",404);
        if (r.ReturnStage != "WAITING_RETURN" || r.Status != "PENDING") throw new BusinessException("Yêu cầu chưa được chấp nhận trả hàng.",409);
        if (!await store.Set<ReturnShipment>().AnyAsync(s => s.RefundId == id && s.TrackingCode == input.TrackingCode && s.Carrier == input.Carrier && s.Status != "PENDING",ct)) throw new BusinessException("Vận đơn hoàn phải do shop tạo qua hệ thống; không nhập mã tự do.",409);
        r.ReturnCarrier = input.Carrier.Trim();r.ReturnTrackingCode = input.TrackingCode.Trim();r.ReturnStage = "IN_TRANSIT";
        Event(await store.Set<User>().Where(u => u.Id == userId).Select(u => u.AccountId).SingleAsync(ct),o.Id,"RETURN_SHIPPED",input.Reason,r.Id);
        await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }
    public async Task InspectAsync(Guid actor,Guid shop,Guid id,ReturnInspectionInput input,CancellationToken ct)
    {
        Reason(input.Reason);await using var tx = await store.BeginTransactionAsync(ct);var (r,o) = await CaseAsync(id,ct);await ShopOrderAsync(actor,shop,o.Id,ct);
        var evidence = await OwnedEvidenceAsync(actor,input.Evidence ?? [],false,ct);
        if (await store.Set<OrderComplaint>().AnyAsync(c => c.OrderId == o.Id && c.Status != "RESOLVED" && c.Status != "REJECTED",ct)) throw new BusinessException("Cần admin kết luận khiếu nại trước khi shop duyệt kiểm tra.",409);
        if (r.Status != "PENDING" || r.ReturnStage is not ("IN_TRANSIT" or "RECEIVED" or "INSPECTING")) throw new BusinessException("Yêu cầu không ở giai đoạn nhận/kiểm tra hàng.",409);
        if (input.Decision == "RECEIVED")
        {
            var shipment = await store.Set<ReturnShipment>().Where(s => s.RefundId == id && s.Status == "DELIVERED").OrderByDescending(s => s.AttemptNumber).FirstOrDefaultAsync(ct);
            if (shipment?.DeliveredAt == null) throw new BusinessException("Cần vận chuyển xác minh đã giao hàng hoàn trước khi kiểm tra.",409);
            r.ReturnReceivedAt ??= shipment.DeliveredAt;r.ReturnStage = "INSPECTING";
        }
        else if (input.Decision == "ACCEPT" && r.ReturnReceivedAt != null) { r.ReturnStage = "APPROVED_REFUND";r.Status = "APPROVED";r.StageDueAt = null; }
        else if (input.Decision == "DISPUTE") { r.ReturnStage = "ESCALATED";r.StageDueAt = null; }
        else throw new BusinessException("Cần xác nhận nhận lại và kiểm tra sản phẩm trước khi duyệt.",409);
        Event(actor,o.Id,"RETURN_"+input.Decision,input.Reason,r.Id,evidence:evidence);
        await NotifyCaseAsync(o,"Shop đã cập nhật kiểm tra hàng hoàn",input.Reason,ct);
        if (input.Decision == "DISPUTE") await NotifyAdminsAsync(o,input.Reason,ct);
        await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }
    public async Task<bool> EscalateOneAsync(CancellationToken ct)
    {
        await using var tx = await store.BeginTransactionAsync(ct);
        var transitCutoff=DateTimeOffset.UtcNow.AddHours(-Math.Clamp(config?.GetValue<int?>("Returns:InTransitMaxHours")??168,1,2160));
        var r = await store.Set<Refund>().Where(r => r.Status == "PENDING"
            && ((r.ReturnStage == "WAITING_SHOP" || r.ReturnStage == "WAITING_SHOP_CONFIRM" || r.ReturnStage == "WAITING_RETURN" || r.ReturnStage == "RETURN_CREATING" || r.ReturnStage == "WAITING_PICKUP" || r.ReturnStage == "IN_TRANSIT" || r.ReturnStage == "RECEIVED" || r.ReturnStage == "INSPECTING")
                && (r.StageDueAt ?? (r.ReturnStage == "WAITING_SHOP" ? r.ShopResponseDueAt : null)) <= DateTimeOffset.UtcNow
                ||r.ReturnStage=="IN_TRANSIT"&&r.StageDueAt==null&&(store.Set<ReturnShipment>().Any(s=>s.RefundId==r.Id&&s.Status!="DELIVERED"&&s.Status!="CANCELLED"&&s.Status!="FAILED"&&s.CreatedAt<=transitCutoff)
                    ||!store.Set<ReturnShipment>().Any(s=>s.RefundId==r.Id&&s.Status!="DELIVERED"&&s.Status!="CANCELLED"&&s.Status!="FAILED")&&r.CreatedAt<=transitCutoff)))
            .OrderBy(r => r.StageDueAt ?? r.ShopResponseDueAt ?? r.CreatedAt).FirstOrDefaultAsync(ct);
        if (r == null) return false;
        r.ReturnStage = "ESCALATED";r.StageDueAt = null;r.ShopResponse = "Quá hạn xử lý bước hiện tại. Chuyển admin xác minh trách nhiệm và xử lý.";
        var order = await store.Set<Payment>().Where(p => p.Id == r.PaymentId).Select(p => p.OrderId).SingleAsync(ct);
        var o = await store.Set<Order>().SingleAsync(o => o.Id == order,ct);
        Event(null,order,"AUTO_ESCALATED",r.ShopResponse,r.Id);
        await NotifyCaseAsync(o,"Yêu cầu hoàn hàng quá hạn xử lý",r.ShopResponse,ct); await NotifyAdminsAsync(o,r.ShopResponse,ct);
        await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return true;
    }
    public async Task<Guid> ComplainAsync(Guid userId,Guid orderId,ComplaintInput input,CancellationToken ct)
    {
        Reason(input.Subject);var evidence = Evidence(input.Evidence);await using var tx = await store.BeginTransactionAsync(ct);
        var o = await store.Set<Order>().SingleOrDefaultAsync(o => o.Id == orderId && o.UserId == userId,ct) ?? throw new BusinessException("Không tìm thấy đơn.",404);
        Refund? linked = null;
        if (input.RefundId != null)
        { var pair = await CaseAsync(input.RefundId.Value,ct);if (pair.Order.Id != orderId) throw new BusinessException("Yêu cầu trả hàng không khớp đơn.",404);linked = pair.Refund; }
        var delivered = await SellerWalletRules.DeliveredAtAsync(store,orderId,o.DeliveredAt ?? o.CompletedAt,ct);
        if (!SellerWalletRules.InReturnWindow(delivered,DateTimeOffset.UtcNow) && linked?.Status is not ("PENDING" or "APPROVED")) throw new BusinessException("Đã hết thời hạn khiếu nại đơn hàng. Vui lòng gửi hỗ trợ bảo hành/xử lý ngoại lệ.",409);
        if (await store.Set<OrderComplaint>().AnyAsync(c => c.OrderId == orderId && c.Status != "RESOLVED" && c.Status != "REJECTED",ct)) throw new BusinessException("Đơn đã có khiếu nại đang xử lý.",409);
        await store.Set<SellerSettlement>().Where(s => store.Set<SellerOrder>().Any(x => x.Id == s.SellerOrderId && x.OrderId == orderId)).ExecuteUpdateAsync(x => x.SetProperty(s => s.NetAmount,s => s.NetAmount),ct);
        var initiator = await store.Set<User>().Where(u => u.Id == userId).Select(u => u.AccountId).SingleAsync(ct);
        evidence = await OwnedEvidenceAsync(initiator,input.Evidence,false,ct);
        var c = new OrderComplaint { UserId = userId,OrderId = orderId,RefundId = input.RefundId,Subject = input.Subject.Trim(),EvidenceJson = evidence,InitiatorAccountId = initiator };
        store.Set<OrderComplaint>().Add(c);Event(await store.Set<User>().Where(u => u.Id == userId).Select(u => u.AccountId).SingleAsync(ct),orderId,"COMPLAINT_OPENED",input.Subject,input.RefundId,c.Id);
        await NotifyCaseAsync(o,"Đã gửi khiếu nại tới admin",input.Subject,ct);
        await NotifyAdminsAsync(o,input.Subject,ct);
        await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return c.Id;
    }
    public async Task ResolveComplaintAsync(Guid actor,Guid id,ComplaintDecision input,CancellationToken ct)
    {
        Reason(input.Reason);if (input.Status is not ("AWAITING_EVIDENCE" or "RESOLVED" or "REJECTED")) throw new BusinessException("Trạng thái khiếu nại không hợp lệ.");
        await using var tx = await store.BeginTransactionAsync(ct);await ledger.RequireAdminAsync(actor,ct);
        var c = await store.Set<OrderComplaint>().SingleOrDefaultAsync(c => c.Id == id,ct) ?? throw new BusinessException("Không tìm thấy khiếu nại.",404);
        if (c.Status is "RESOLVED" or "REJECTED") throw new BusinessException("Khiếu nại đã có kết luận.",409);
        if(input.Status=="RESOLVED")
        {
            if(input.Outcome is not("NO_REFUND" or "REFUND_ONLY" or "RETURN_REFUND"))throw new BusinessException("Cần chọn rõ kết quả xử lý: không hoàn tiền, chỉ hoàn tiền hoặc trả hàng và hoàn tiền.");
            if(input.Outcome is "REFUND_ONLY" or "RETURN_REFUND")
            {
                if(c.RefundId==null)
                {
                    var request=input.Refund??throw new BusinessException("Cần xác định sản phẩm và phạm vi hoàn theo kết luận khiếu nại.");
                    if(request.Mode!=input.Outcome)throw new BusinessException("Phạm vi hoàn không khớp kết luận khiếu nại.");
                    c.RefundId=await RequestCoreAsync(c.UserId,c.OrderId,"complaint:"+c.Id,request,actor,ct);
                }
                await ApplyAdminDecisionAsync(actor,c.RefundId.Value,new(input.Outcome=="RETURN_REFUND"?"ACCEPT_RETURN":"REFUND_ONLY",input.Reason,[]),ct);
            }
            else if(c.RefundId!=null)
            {
                var linked=await store.Set<Refund>().SingleAsync(r=>r.Id==c.RefundId,ct);
                if(linked.Status is "PENDING" or "APPROVED")await ApplyAdminDecisionAsync(actor,linked.Id,new("REJECT",input.Reason,[]),ct);
            }
        }
        c.Status = input.Status;c.Resolution = input.Reason.Trim();if (input.Status != "AWAITING_EVIDENCE") c.ResolvedAt = DateTimeOffset.UtcNow;
        var incidentOrder = await store.Set<Order>().SingleAsync(o => o.Id == c.OrderId,ct);
        if (input.Status == "RESOLVED" && await PreDeliveryIncidents.VerifiedAsync(store,incidentOrder,ct)) await PreDeliveryIncidents.WriteOffAsync(store,incidentOrder,actor,ct);
        Event(actor,c.OrderId,"COMPLAINT_"+input.Status,input.Reason+(input.Outcome==null?"":"\nKết luận: "+input.Outcome),c.RefundId,id);await store.SaveChangesAsync(ct);
        if(input.ShippingConclusion!=null)
        {
            if(input.Status!="RESOLVED")throw new BusinessException("Chỉ kết luận phí khi hồ sơ đã giải quyết.",409);
            await ledger.RecordShippingConclusionAsync(actor,"COMPLAINT",id,input.ShippingConclusion,ct);
        }
        await tx.CommitAsync(ct);
    }
    public async Task AdminDecisionAsync(Guid actor,Guid id,ShopReturnDecision input,CancellationToken ct)
    {
        Reason(input.Reason);_ = Evidence(input.Evidence);await using var tx = await store.BeginTransactionAsync(ct);await ledger.RequireAdminAsync(actor,ct);
        await ApplyAdminDecisionAsync(actor,id,input,ct);await store.SaveChangesAsync(ct);
        if(input.ShippingConclusion!=null)await ledger.RecordShippingConclusionAsync(actor,"REFUND",id,input.ShippingConclusion,ct);
        await tx.CommitAsync(ct);
    }
    private async Task ApplyAdminDecisionAsync(Guid actor,Guid id,ShopReturnDecision input,CancellationToken ct)
    {
        var (r,o) = await CaseAsync(id,ct);
        if (r.Mode == "UNALLOCATED_PAYMENT" && input.Decision != "REQUEST_EVIDENCE") throw new BusinessException("Duyệt tiền chưa phân bổ tại luồng hoàn vào ví; không chuyển thành hoàn hàng hoặc bác nghĩa vụ ngân hàng.",409);
        if (r.Status is "COMPLETED" or "REJECTED") throw new BusinessException("Yêu cầu đã có kết quả cuối cùng.",409);
        if(await store.Set<MarketplaceTransfer>().AnyAsync(t=>t.SubjectType=="REFUND"&&t.SubjectId==id&&t.Status!="VERIFIED_FAILED",ct))throw new BusinessException("Khoản hoàn đã chuyển sang thực hiện thanh toán. Cần đối soát lần chuyển trước khi thay đổi kết luận.",409);
        var online=await store.Set<AuditLog>().Where(a=>a.EntityType=="Refund"&&a.EntityId==id&&a.Action.StartsWith("ONLINE_REFUND_")).OrderByDescending(a=>a.CreatedAt).Select(a=>a.Action).FirstOrDefaultAsync(ct);
        if(online is "ONLINE_REFUND_PROCESSING" or "ONLINE_REFUND_UNKNOWN")throw new BusinessException("Cổng chưa xác minh kết quả hoàn tiền; không được thay đổi nghĩa vụ đang xử lý.",409);
        if (input.Decision == "REFUND_ONLY" && r.ReturnReceivedAt == null && await store.Set<AfterSalesEvent>().AnyAsync(e => e.RefundId == id && e.Action == "ADMIN_ACCEPT_RETURN",ct)) throw new BusinessException("Đã yêu cầu hoàn hàng; cần hoàn tất nhận hàng trước khi duyệt tiền.",409);
        if (input.Decision == "REFUND_ONLY" && await store.Set<ReturnShipment>().AnyAsync(s => s.RefundId == id && s.Status != "DELIVERED" && s.Status != "CANCELLED" && s.Status != "FAILED",ct)) throw new BusinessException("Cần xác minh kết quả vận đơn hoàn đang hoạt động trước khi chuyển sang chỉ hoàn tiền.",409);
        if (r.ReturnStage == "CANCEL_PENDING" && input.Decision != "REJECT") throw new BusinessException("Cần đối soát hủy vận đơn đang xử lý trước khi thay đổi quyết định.",409);
        if (input.Decision == "ACCEPT_RETURN") { r.Status = "PENDING";r.ReturnStage = r.ReturnReceivedAt == null ? "WAITING_SHOP_CONFIRM" : "INSPECTING";r.Mode = "RETURN_REFUND";r.StageDueAt = await ReturnWorkflow.NextDeadlineAsync(store,ct); }
        else if (input.Decision == "REFUND_ONLY") { r.Status = "APPROVED";if (r.Mode != PreDeliveryIncidents.RefundMode) r.Mode = "REFUND_ONLY";r.ReturnStage = "APPROVED_REFUND";r.StageDueAt = null; }
        else if (input.Decision == "REJECT")
        {
            if (!await ReturnWorkflow.RejectAsync(store,r,actor,input.Reason.Trim(),ct))
            {
                await NotifyCaseAsync(o,"Đang đối soát hủy vận đơn hoàn","Admin đã yêu cầu bác hồ sơ; cần xác minh kết quả vận đơn trước khi giải phóng tiền giữ.",ct);
                await store.SaveChangesAsync(ct);return;
            }
        }
        else if (input.Decision == "REQUEST_EVIDENCE") { r.Status = "PENDING";r.ReturnStage = "ESCALATED";r.StageDueAt = null; }
        else throw new BusinessException("Quyết định không hợp lệ.");
        if (input.Decision != "REQUEST_EVIDENCE")
        {
            var complaints = await store.Set<OrderComplaint>().Where(c => c.RefundId == id && c.Status != "RESOLVED" && c.Status != "REJECTED").ToArrayAsync(ct);
            foreach (var complaint in complaints)
            {
                complaint.Status = "RESOLVED"; complaint.Resolution = input.Reason.Trim(); complaint.ResolvedAt = DateTimeOffset.UtcNow;
                Event(actor,o.Id,"COMPLAINT_RESOLVED",input.Decision + ": " + input.Reason,id,complaint.Id);
            }
        }
        await NotifyCaseAsync(o,"Admin đã xử lý yêu cầu hoàn hàng",input.Reason,ct);
        Event(actor,o.Id,"ADMIN_"+input.Decision,input.Reason+"\nMinh chứng: "+JsonSerializer.Serialize(input.Evidence),r.Id);
        await store.SaveChangesAsync(ct);
    }
    public async Task<ReturnCaseDto> DetailAsync(Guid actor,Guid id,Guid? shop,bool admin,CancellationToken ct)
    {
        var (r,o) = await CaseAsync(id,ct);
        if (admin) await ledger.RequireAdminAsync(actor,ct);
        else if (shop != null) { if(r.OnlineBankReceiptId!=null)throw new BusinessException("Hồ sơ đối soát tiền này chỉ dành cho người mua và admin.",404);await ShopOrderAsync(actor,shop.Value,o.Id,ct); }
        else if (!await store.Set<User>().AnyAsync(u => u.Id == o.UserId && u.AccountId == actor,ct)) throw new BusinessException("Không tìm thấy yêu cầu.",404);
        var lines = await (from l in store.Set<RefundLine>() join i in store.Set<OrderItem>() on l.OrderItemId equals i.Id where l.RefundId == id select new ReturnCaseLineDto(i.Id,i.ProductName,i.SKU,l.Quantity,l.Amount)).ToArrayAsync(ct);
        var events = await store.Set<AfterSalesEvent>().Where(e => e.RefundId == id).OrderBy(e => e.CreatedAt).Select(e => new CaseEventDto(e.Id,e.Action,e.Reason,e.CreatedAt,admin?e.ActorAccountId:null,
            e.ActorAccountId==null?"Hệ thống":admin?store.Set<Account>().Where(a=>a.Id==e.ActorAccountId).Select(a=>a.Email).FirstOrDefault()??"Nhân viên sàn"
                :store.Set<User>().Any(u=>u.Id==o.UserId&&u.AccountId==e.ActorAccountId)?"Người mua"
                :(from item in store.Set<OrderItem>() join s in store.Set<Store>().IgnoreQueryFilters() on item.StoreId equals s.Id where item.OrderId==o.Id&&s.OwnerAccountId==e.ActorAccountId select s.Name).FirstOrDefault()??"Nhân viên sàn",JsonSerializer.Deserialize<string[]>(e.EvidenceJson,(JsonSerializerOptions?)null))).ToArrayAsync(ct);
        var transferStatus=await store.Set<MarketplaceTransfer>().Where(t=>t.SubjectType=="REFUND"&&t.SubjectId==id).OrderByDescending(t=>t.CreatedAt).Select(t=>t.Status).FirstOrDefaultAsync(ct)??"";
        var bankReceipt=admin&&r.OnlineBankReceiptId!=null?await store.Set<OnlineBankReceipt>().Where(b=>b.Id==r.OnlineBankReceiptId).Select(b=>new OnlinePaymentSourceDto(b.Provider,b.BankReference,b.Amount,b.BankOccurredAt,b.PostedAt)).SingleAsync(ct):null;
        return new(r.Id,o.Id,o.OrderCode,r.Mode,r.Status,r.ReturnStage,r.Amount,r.Reason,JsonSerializer.Deserialize<string[]>(r.EvidenceJson) ?? [],r.CreatedAt,r.StageDueAt ?? (r.ReturnStage == "WAITING_SHOP" ? r.ShopResponseDueAt : null),r.ShopResponse,r.ReturnCarrier,r.ReturnTrackingCode,r.ReturnReceivedAt,lines,events,r.ActualCashAmount,r.RoundingDifference,transferStatus,r.ShippingDeductionAmount,r.Amount-r.ShippingDeductionAmount,r.ShippingRefundAmount,r.RestockReturnedItems,await store.Set<ReturnShipment>().Where(s => s.RefundId == id).OrderBy(s => s.AttemptNumber).Select(s => new ReturnShipmentHistoryDto(s.Id,s.AttemptNumber,s.Carrier,s.TrackingCode,s.Status,s.FailureReason,s.CreatedAt,s.DeliveredAt)).ToArrayAsync(ct),bankReceipt);
    }
    public async Task<ReturnCaseDto[]> BuyerCasesAsync(Guid actor,Guid order,CancellationToken ct)
    {
        if (!await (from o in store.Set<Order>() join u in store.Set<User>() on o.UserId equals u.Id where o.Id == order && u.AccountId == actor select o.Id).AnyAsync(ct)) throw new BusinessException("Không tìm thấy đơn của bạn.",404);
        var ids = await (from r in store.Set<Refund>() join p in store.Set<Payment>() on r.PaymentId equals p.Id where p.OrderId == order orderby r.CreatedAt descending select r.Id).Take(100).ToArrayAsync(ct);
        var list = new List<ReturnCaseDto>();foreach (var id in ids) list.Add(await DetailAsync(actor,id,null,false,ct));return list.ToArray();
    }
    public async Task MessageAsync(Guid actor,Guid id,Guid? shop,bool admin,AfterSalesMessageInput input,CancellationToken ct)
    {
        Reason(input.Reason);_ = Evidence(input.Evidence);await using var tx = await store.BeginTransactionAsync(ct);
        _ = await DetailAsync(actor,id,shop,admin,ct);var (r,o) = await CaseAsync(id,ct);
        if (r.Status is "COMPLETED" or "REJECTED") throw new BusinessException("Yêu cầu đã kết thúc.",409);
        var evidence = await OwnedEvidenceAsync(actor,input.Evidence,false,ct);
        Event(actor,o.Id,"ADDITIONAL_EVIDENCE",input.Reason,r.Id,evidence:evidence);
        await NotifyCaseAsync(o,"Có trao đổi mới về hoàn hàng",input.Reason,ct);
        await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }
    public async Task<ComplaintDetailDto> ComplaintDetailAsync(Guid actor,Guid id,Guid? shop,bool admin,CancellationToken ct)
    {
        var c = await store.Set<OrderComplaint>().AsNoTracking().SingleOrDefaultAsync(c => c.Id == id,ct) ?? throw new BusinessException("Không tìm thấy khiếu nại.",404);
        if (admin) await ledger.RequireAdminAsync(actor,ct);
        else if (shop != null) await ShopOrderAsync(actor,shop.Value,c.OrderId,ct);
        else if (!await store.Set<User>().AnyAsync(u => u.Id == c.UserId && u.AccountId == actor,ct)) throw new BusinessException("Không tìm thấy khiếu nại.",404);
        return new(new(c.Id,c.OrderId,c.RefundId,c.Subject,c.Status,c.Resolution,c.CreatedAt,c.ResolvedAt,c.InitiatorSide),(JsonSerializer.Deserialize<string[]>(c.EvidenceJson) ?? []).Concat(c.RefundId == null ? [] : JsonSerializer.Deserialize<string[]>(await store.Set<Refund>().Where(r => r.Id == c.RefundId).Select(r => r.EvidenceJson).SingleAsync(ct)) ?? []).Distinct().ToArray(),await store.Set<AfterSalesEvent>().Where(e => e.ComplaintId == id || c.RefundId != null && e.RefundId == c.RefundId).OrderBy(e => e.CreatedAt).Select(e => new CaseEventDto(e.Id,e.Action,e.Reason,e.CreatedAt,admin?e.ActorAccountId:null,admin?store.Set<Account>().Where(a=>a.Id==e.ActorAccountId).Select(a=>a.Email).FirstOrDefault()??"Hệ thống":"Nhân viên xử lý",JsonSerializer.Deserialize<string[]>(e.EvidenceJson,(JsonSerializerOptions?)null))).ToArrayAsync(ct));
    }
    public async Task<ComplaintDto[]> BuyerComplaintsAsync(Guid actor,Guid order,CancellationToken ct)
    {
        if (!await (from o in store.Set<Order>() join u in store.Set<User>() on o.UserId equals u.Id where o.Id == order && u.AccountId == actor select o.Id).AnyAsync(ct)) throw new BusinessException("Không tìm thấy đơn.",404);
        return await store.Set<OrderComplaint>().AsNoTracking().Where(c => c.OrderId == order).OrderByDescending(c => c.CreatedAt).Take(100).Select(c => new ComplaintDto(c.Id,c.OrderId,c.RefundId,c.Subject,c.Status,c.Resolution,c.CreatedAt,c.ResolvedAt,c.InitiatorSide)).ToArrayAsync(ct);
    }
    public async Task<ReturnableItemDto[]> ReturnableItemsAsync(Guid actor,Guid order,CancellationToken ct)
    {
        if (!await (from o in store.Set<Order>() join u in store.Set<User>() on o.UserId equals u.Id where o.Id == order && u.AccountId == actor select o.Id).AnyAsync(ct)) throw new BusinessException("Không tìm thấy đơn.",404);
        return await store.Set<OrderItem>().AsNoTracking().Where(i => i.OrderId == order).OrderBy(i => i.Id)
            .Select(i => new ReturnableItemDto(i.Id,i.ProductName,i.SKU,store.Set<ProductVariant>().Where(v => v.Id == i.VariantId).Select(v => v.VariantName).FirstOrDefault(),i.Quantity,
                i.Quantity-((from l in store.Set<RefundLine>() join r in store.Set<Refund>() on l.RefundId equals r.Id where l.OrderItemId == i.Id && r.Status != "REJECTED" select (int?)l.Quantity).Sum() ?? 0),i.TotalPrice)).ToArrayAsync(ct);
    }
}
