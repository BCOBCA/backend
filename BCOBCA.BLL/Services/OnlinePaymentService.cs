using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed class OnlinePaymentService(ICommerceStore store,IFinanceService finance,IEnumerable<IOnlinePaymentGateway> gateways,IRefundSettlementService refunds)
{
    private IOnlinePaymentGateway Gateway(string provider)
        =>gateways.SingleOrDefault(g=>string.Equals(g.Provider,provider,StringComparison.OrdinalIgnoreCase))??throw new BusinessException("Cổng thanh toán không được hỗ trợ.",404);
    public OnlinePaymentCapability[] Capabilities()=>gateways.Select(g=>new OnlinePaymentCapability(g.Provider,g.Available,g.Available?"Sẵn sàng":"Chưa kích hoạt thanh toán thực tế")).ToArray();

    public async Task<OnlineCheckoutResult> BeginAsync(Guid userId,Guid paymentId,string provider,CancellationToken ct)
    {
        var gateway=Gateway(provider);if(!gateway.Available)throw new BusinessException("Cổng thanh toán chưa được kích hoạt.",409);
        var pair=await(from p in store.Set<Payment>().AsNoTracking() join o in store.Set<Order>().AsNoTracking() on p.OrderId equals o.Id where p.Id==paymentId&&o.UserId==userId select new{Payment=p,Order=o}).SingleOrDefaultAsync(ct)
            ??throw new BusinessException("Không tìm thấy thanh toán của bạn.",404);
        if(pair.Payment.PaymentMethod!=gateway.Provider||pair.Payment.Amount<=0||pair.Payment.Status is not("PENDING" or "FAILED")||pair.Order.Status is not("PENDING" or "CONFIRMED" or "READY"))
            throw new BusinessException("Thanh toán không còn đủ điều kiện tạo giao dịch.",409);
        var result=await gateway.CreateOrGetAsync(new(paymentId,paymentId.ToString("N"),pair.Payment.Amount,pair.Payment.Currency),ct);
        if(result.PaymentId!=paymentId||result.Provider!=gateway.Provider||string.IsNullOrWhiteSpace(result.ProviderReference)||result.ProviderReference.Length>150
            ||!Uri.TryCreate(result.CheckoutUrl,UriKind.Absolute,out var uri)||uri.Scheme!=Uri.UriSchemeHttps
            ||pair.Payment.ProviderReference!=""&&pair.Payment.ProviderReference!=result.ProviderReference)
            throw new BusinessException("Thông tin giao dịch từ cổng thanh toán không hợp lệ.",503);
        // No network operation under a database lock. The stable merchant reference lets the
        // provider reuse its intent if the local transaction fails or the client retries.
        await using var tx=await store.BeginTransactionAsync(ct);
        await store.Set<Payment>().Where(p=>p.Id==paymentId).ExecuteUpdateAsync(s=>s.SetProperty(p=>p.ProviderReference,p=>p.ProviderReference),ct);
        var current=await(from p in store.Set<Payment>().AsNoTracking() join o in store.Set<Order>().AsNoTracking() on p.OrderId equals o.Id where p.Id==paymentId&&o.UserId==userId select new{Payment=p,Order=o}).SingleAsync(ct);
        if(current.Payment.PaymentMethod!=gateway.Provider||current.Payment.Amount!=pair.Payment.Amount||current.Payment.Currency!=pair.Payment.Currency
            ||current.Payment.Status is not("PENDING" or "FAILED")||current.Order.Status is not("PENDING" or "CONFIRMED" or "READY")
            ||current.Payment.ProviderReference!=""&&current.Payment.ProviderReference!=result.ProviderReference)
            throw new BusinessException("Đơn hoặc thanh toán vừa thay đổi. Vui lòng kiểm tra lại.",409);
        await store.Set<Payment>().Where(p=>p.Id==paymentId).ExecuteUpdateAsync(s=>s.SetProperty(p=>p.ProviderReference,result.ProviderReference),ct);
        await tx.CommitAsync(ct);return result;
    }

    public async Task<OnlineNotificationResult> NotifyAsync(string provider,string body,IReadOnlyDictionary<string,string> headers,CancellationToken ct)
    {
        var gateway=Gateway(provider);if(!gateway.Available)throw new BusinessException("Cổng thanh toán chưa được kích hoạt.",503);
        var verified=await gateway.VerifyAsync(body,headers,ct)??throw new BusinessException("Không xác minh được nguồn thông báo thanh toán.",401);
        return await ApplyVerifiedAsync(gateway.Provider,verified,ct);
    }

    // Internal callers must authenticate provider facts before entering this path.
    // A checkout-wide transaction makes multi-store capture/refunds atomic.
    internal async Task<OnlineNotificationResult> ApplyVerifiedAsync(string provider,VerifiedOnlinePayment verified,CancellationToken ct)
    {
        if(verified.PaymentId==Guid.Empty||string.IsNullOrWhiteSpace(verified.EventId)||verified.EventId.Length>150||string.IsNullOrWhiteSpace(verified.TransactionCode)||verified.TransactionCode.Length>150
            ||verified.Status is not("CAPTURED" or "FAILED" or "PENDING")||verified.OccurredAt==default||verified.OccurredAt>DateTimeOffset.UtcNow.AddMinutes(5))
            throw new BusinessException("Kết quả xác minh thanh toán không hợp lệ.",409);
        var eventKey="online:"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(verified.EventId)));
        await using var tx=store.HasTransaction?null:await store.BeginTransactionAsync(ct);
        await store.Set<Payment>().Where(p=>p.Id==verified.PaymentId).ExecuteUpdateAsync(s=>s.SetProperty(p=>p.ProviderReference,p=>p.ProviderReference),ct);
        var payment=await store.Set<Payment>().AsNoTracking().SingleOrDefaultAsync(p=>p.Id==verified.PaymentId,ct)??throw new BusinessException("Không tìm thấy thanh toán.",404);
        var order=await store.Set<Order>().SingleAsync(o=>o.Id==payment.OrderId,ct);
        MarketplaceMoneyRules.Money(verified.Amount);
        if(payment.PaymentMethod!=provider||payment.ProviderReference==""||payment.ProviderReference!=verified.ProviderReference
            ||verified.Amount!=payment.Amount||verified.Currency!=payment.Currency||verified.OccurredAt<payment.CreatedAt.AddMinutes(-5))
            throw new BusinessException("Số tiền, tiền tệ hoặc giao dịch không khớp đơn hàng.",409);
        var previous=await store.Set<PaymentTransaction>().SingleOrDefaultAsync(t=>t.Provider==provider&&t.EventId==eventKey,ct);
        if(previous!=null){if(previous.PaymentId!=payment.Id||previous.Amount!=verified.Amount||previous.TransactionCode!=verified.TransactionCode)throw new BusinessException("Thông báo lặp có nội dung khác.",409);return new(payment.Id,payment.Status,false);}
        if(payment.Status is "PAID" or "PARTIALLY_REFUNDED" or "REFUNDED")
        {
            if(verified.Status!="CAPTURED"||await store.Set<PaymentTransaction>().AnyAsync(t=>t.PaymentId==payment.Id&&t.Provider==provider&&t.TransactionCode==verified.TransactionCode&&t.Status=="SUCCESS",ct))return new(payment.Id,payment.Status,false);
            await PlatformFeeRules.PreserveKnownFundingBeforeReviewAsync(store,order,ct);
            order.FinanceReviewRequired=true;Event(payment.Id,"DUPLICATE_CAPTURE_REVIEW",eventKey,verified);await store.SaveChangesAsync(ct);if(tx!=null)await tx.CommitAsync(ct);return new(payment.Id,payment.Status,false,true);
        }
        if(verified.Status!="CAPTURED")
        {
            if(verified.Status=="FAILED"){payment.Status="FAILED";await store.Set<Payment>().Where(p=>p.Id==payment.Id).ExecuteUpdateAsync(s=>s.SetProperty(p=>p.Status,"FAILED"),ct);}
            if(!await store.Set<AuditLog>().AnyAsync(a=>a.EntityId==payment.Id&&a.Action=="ONLINE_"+verified.Status&&a.Details!=null&&a.Details.Contains(eventKey),ct))Event(payment.Id,verified.Status,eventKey,verified);
            await store.SaveChangesAsync(ct);if(tx!=null)await tx.CommitAsync(ct);return new(payment.Id,payment.Status,false);
        }
        if(payment.Amount<=0)throw new BusinessException("Đơn không phát sinh thanh toán online.",409);
        payment.Status="PAID";payment.PaidAt=verified.OccurredAt.ToUniversalTime();order.PaymentStatus="PAID";
        await store.Set<Payment>().Where(p=>p.Id==payment.Id).ExecuteUpdateAsync(s=>s.SetProperty(p=>p.Status,"PAID").SetProperty(p=>p.PaidAt,payment.PaidAt),ct);
        store.Set<PaymentTransaction>().Add(new(){PaymentId=payment.Id,Provider=provider,TransactionCode=verified.TransactionCode,EventId=eventKey,Amount=payment.Amount,Status="SUCCESS",ResponseData=JsonSerializer.Serialize(new{verified.ProviderReference,verified.EventId}),CreatedAt=payment.PaidAt.Value});
        if(order.Status=="CANCELLED"&&!await store.Set<Refund>().AnyAsync(r=>r.PaymentId==payment.Id&&r.Status!="REJECTED",ct))
        {
            var refund = new Refund { Destination="USER_WALLET",PaymentId=payment.Id,Amount=payment.Amount,ShippingRefundAmount=Math.Min(payment.Amount,Math.Max(0,order.ShippingFee-order.ShippingDiscountAmount)),Reason="Cổng thanh toán xác nhận tiền sau khi đơn đã hủy; hoàn về ví người dùng.",Mode="CANCELLATION",Status="APPROVED",ReturnStage="APPROVED_REFUND",IdempotencyKey="late-online:"+payment.Id,RequestHash=eventKey["online:".Length..],CreatedAt=DateTimeOffset.UtcNow };
            store.Set<Refund>().Add(refund);
            if (order.DeliveredAt == null && order.CompletedAt == null && payment.Amount == order.TotalAmount
                && !await store.Set<InventoryReservation>().AnyAsync(r=>r.OrderId==order.Id&&r.Status=="CONSUMED",ct)
                && !await store.Set<SellerSettlement>().AnyAsync(s=>store.Set<SellerOrder>().Any(o=>o.Id==s.SellerOrderId&&o.OrderId==order.Id),ct))
            {
                await UserWalletRefunds.CompleteCancellationAsync(store, order, payment, refund, DateTimeOffset.UtcNow, ct);
                // Notification verification loads an untracked payment; persist its final refund state explicitly.
                await store.Set<Payment>().Where(p=>p.Id==payment.Id).ExecuteUpdateAsync(s=>s.SetProperty(p=>p.Status,"REFUNDED"),ct);
            }
            else order.FinanceReviewRequired = true;
        }
        Event(payment.Id,"CAPTURED",eventKey,verified);await store.SaveChangesAsync(ct);
        if(order.Status is "DELIVERED" or "COMPLETED")await finance.AccrueOrderAsync(order.Id,ct);
        if(tx!=null)await tx.CommitAsync(ct);return new(payment.Id,payment.Status,true);
    }

    public async Task<OnlineRefundResult> RefundAsync(Guid actor,Guid id,bool restock,CancellationToken ct)
    {
        if(!await store.Set<Account>().AnyAsync(a=>a.Id==actor&&a.Status==1&&(a.Role=="Admin"||a.Role=="SuperAdmin"),ct))throw new BusinessException("Cần quyền quản trị tài chính.",403);
        await using var preparation=await store.BeginTransactionAsync(ct);
        await RefundMoneyRules.LockPaymentAsync(store,id,ct);
        _=await store.Set<Refund>().FromSqlInterpolated($"SELECT *, xmin FROM \"Refunds\" WHERE \"Id\" = {id} FOR UPDATE").AsNoTracking().SingleOrDefaultAsync(ct);
        var pair=await(from r in store.Set<Refund>().AsNoTracking() join p in store.Set<Payment>().AsNoTracking() on r.PaymentId equals p.Id
            join o in store.Set<Order>().AsNoTracking() on p.OrderId equals o.Id where r.Id==id select new{Refund=r,Payment=p,Order=o}).SingleOrDefaultAsync(ct)??throw new BusinessException("Không tìm thấy nghĩa vụ hoàn tiền.",404);
        if(pair.Refund.Destination == "USER_WALLET") throw new BusinessException("Yêu cầu này phải hoàn về ví người dùng.",409);
        if(pair.Refund.Status=="COMPLETED")return new("SUCCEEDED",pair.Refund.ProviderRefundCode,pair.Refund.CompletedAt!.Value,pair.Refund.ActualCashAmount);
        if(pair.Refund.Status!="APPROVED"||pair.Refund.Amount<=0||pair.Order.FinanceReviewRequired&&!RefundMoneyRules.ShippingOnly(pair.Refund)
            ||pair.Payment.Status is not("PAID" or "PARTIALLY_REFUNDED")&&!(RefundMoneyRules.ShippingOnly(pair.Refund)&&pair.Payment.Status=="REFUNDED")
            ||pair.Refund.Mode=="RETURN_REFUND"&&pair.Refund.ReturnReceivedAt==null||restock&&pair.Refund.ReturnReceivedAt==null
            ||!RefundMoneyRules.ShippingOnly(pair.Refund)&&pair.Order.Status is not("DELIVERED" or "COMPLETED" or "RETURNED" or "CANCELLED")
            ||pair.Order.Status=="CANCELLED"&&pair.Refund.Mode!="CANCELLATION"&&!RefundMoneyRules.ShippingOnly(pair.Refund))throw new BusinessException("Yêu cầu chưa đủ điều kiện hoàn tiền.",409);
        await RefundMoneyRules.RequireCapacityAsync(store,pair.Refund,pair.Payment,ct);
        await RefundMoneyRules.RequireNoOtherExecutionAsync(store,pair.Payment.Id,id,ct);
        var gateway=Gateway(pair.Payment.PaymentMethod);if(!gateway.Available||pair.Payment.ProviderReference=="")throw new BusinessException("Cổng hoàn tiền chưa được kích hoạt.",503);
        if(await store.Set<MarketplaceTransfer>().AnyAsync(t=>t.SubjectType=="REFUND"&&t.SubjectId==id&&t.Status!="VERIFIED_FAILED",ct))throw new BusinessException("Đang có lần xử lý hoàn tiền thủ công cần đối chiếu.",409);
        var last=await store.Set<AuditLog>().Where(a=>a.EntityType=="Refund"&&a.EntityId==id&&a.Action.StartsWith("ONLINE_REFUND_")).OrderByDescending(a=>a.CreatedAt).Select(a=>a.Action).FirstOrDefaultAsync(ct);
        var queryOnly=last is "ONLINE_REFUND_PROCESSING" or "ONLINE_REFUND_UNKNOWN";
        // A persisted processing marker closes the manual/gateway race before the network call.
        // Retrying UNKNOWN always uses the same immutable refund ID at the gateway.
        await ShippingChargeRules.ValidateRefundDeductionAsync(store,pair.Refund,ct);
        var cash=await FinancialCashRules.RefundCashAsync(store,pair.Payment.Id,RefundMoneyRules.CustomerAmount(pair.Refund),ct);
        store.Set<AuditLog>().Add(new(){AccountId=actor,EntityType="Refund",EntityId=id,Action="ONLINE_REFUND_PROCESSING",CreatedAt=DateTimeOffset.UtcNow});
        await store.SaveChangesAsync(ct);await preparation.CommitAsync(ct);await preparation.DisposeAsync();
        OnlineRefundResult result;
        try
        {
            var intent=new OnlineRefundIntent(id,pair.Payment.Id,pair.Payment.ProviderReference,cash,pair.Payment.Currency);
            result=cash==0?new("SUCCEEDED","ROUNDING:"+id,DateTimeOffset.UtcNow,0):queryOnly?await gateway.QueryRefundAsync(intent,ct):await gateway.RefundAsync(intent,ct);
        }
        catch(HttpRequestException) { result=new("UNKNOWN","",DateTimeOffset.UtcNow); }
        catch(OperationCanceledException) { result=new("UNKNOWN","",DateTimeOffset.UtcNow); }
        if(result.Status is not("SUCCEEDED" or "FAILED" or "UNKNOWN")||result.OccurredAt==default||result.OccurredAt>DateTimeOffset.UtcNow.AddMinutes(5)
            ||result.Status=="SUCCEEDED"&&(result.CashAmount!=cash||string.IsNullOrWhiteSpace(result.TransactionCode)||result.TransactionCode.Length>150))
            result=new("UNKNOWN","",DateTimeOffset.UtcNow);
        // Persist uncertainty even if the request was cancelled after the provider received it.
        var outcomeToken=ct.IsCancellationRequested?CancellationToken.None:ct;
        await using var completion=await store.BeginTransactionAsync(outcomeToken);
        await RefundMoneyRules.LockPaymentAsync(store,id,ct);
        _=await store.Set<Refund>().FromSqlInterpolated($"SELECT *, xmin FROM \"Refunds\" WHERE \"Id\" = {id} FOR UPDATE").AsNoTracking().SingleAsync(outcomeToken);
        store.Set<AuditLog>().Add(new(){AccountId=actor,EntityType="Refund",EntityId=id,Action="ONLINE_REFUND_"+result.Status,CreatedAt=DateTimeOffset.UtcNow,Details=JsonSerializer.Serialize(new{gateway.Provider,result.TransactionCode,result.OccurredAt})});
        if(result.Status!="SUCCEEDED"){await store.SaveChangesAsync(outcomeToken);await completion.CommitAsync(outcomeToken);return result;}
        if(result.CashAmount!=cash)throw new BusinessException("Số tiền hoàn thực tế từ cổng chưa khớp khoản cần chuyển sau làm tròn.",503);
        if(string.IsNullOrWhiteSpace(result.TransactionCode)||result.TransactionCode.Length>150)throw new BusinessException("Thiếu mã hoàn tiền được cổng xác minh.",503);
        await refunds.SetRefundStatusAsync(actor,id,new("COMPLETED",result.TransactionCode,restock,cash==0?"Xử lý khoản chỉ có chênh lệch làm tròn, không phát sinh chuyển tiền":"Cổng thanh toán xác minh hoàn tiền thành công",result.OccurredAt,cash),outcomeToken);
        await completion.CommitAsync(outcomeToken);
        return result;
    }

    private void Event(Guid id,string action,string key,VerifiedOnlinePayment value)
        =>store.Set<AuditLog>().Add(new(){EntityType="Payment",EntityId=id,Action="ONLINE_"+action,CreatedAt=DateTimeOffset.UtcNow,Details=JsonSerializer.Serialize(new{Event=key,value.ProviderReference,value.TransactionCode,value.Status,value.Amount,value.OccurredAt})});
}
