using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace BCOBCA.BLL.Services;

public sealed partial class RefundSettlementService(ICommerceStore store) : IRefundSettlementService
{
    private async Task RequireAdmin(Guid accountId, CancellationToken ct)
    {
        if (!await store.Set<Account>().AnyAsync(x => x.Id == accountId && x.Status == 1 && (x.Role == "Admin" || x.Role == "SuperAdmin"), ct)) throw new BusinessException("Không có quyền quản trị tài chính", 403);
    }
    private void Audit(Guid actor, string action, string entity, Guid id) => store.Set<AuditLog>().Add(new AuditLog { AccountId = actor, Action = action, EntityType = entity, EntityId = id, CreatedAt = DateTimeOffset.UtcNow });
    private static async Task<PageResult<T>> Page<T>(IQueryable<T> source, CatalogQuery query, CancellationToken ct)
    {
        var (page, size) = CatalogService.Paging(query);
        return new(await source.Skip((page - 1) * size).Take(size).ToListAsync(ct), page, size, await source.CountAsync(ct));
    }

    public async Task<Guid> RequestRefundAsync(Guid userId, Guid orderId, string idempotencyKey, RefundRequest input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 2000 || string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 100) throw new BusinessException("Lý do hoặc mã yêu cầu hoàn tiền không hợp lệ");
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(input))));
        await using var tx = await store.BeginTransactionAsync(ct);
        var order = await store.Set<Order>().SingleOrDefaultAsync(x => x.Id == orderId && x.UserId == userId, ct) ?? throw new BusinessException("Không tìm thấy đơn hàng", 404);
        var payment = await store.Set<Payment>().SingleAsync(x => x.OrderId == orderId, ct);
        var prior = await store.Set<Refund>().SingleOrDefaultAsync(x => x.PaymentId == payment.Id && x.IdempotencyKey == idempotencyKey, ct);
        if (prior is not null) { if (prior.RequestHash != hash) throw new BusinessException("Mã yêu cầu đã dùng cho nội dung khác", 409); return prior.Id; }
        if (order.Status != "COMPLETED" || order.PaymentStatus != "PAID" || payment.Amount <= 0) throw new BusinessException("Đơn hàng chưa đủ điều kiện yêu cầu hoàn tiền", 409);
        var deliveredAt = await SellerWalletRules.DeliveredAtAsync(store, order.Id, order.CompletedAt, ct);
        if (!SellerWalletRules.InReturnWindow(deliveredAt, DateTimeOffset.UtcNow)) throw new BusinessException("Yêu cầu trả hàng chỉ được gửi trong vòng 7 ngày kể từ khi giao hàng thành công.", 409);
        if (await store.Set<Refund>().AnyAsync(x => x.PaymentId == payment.Id && x.Status != "REJECTED", ct)) throw new BusinessException("Đơn hàng đã có yêu cầu hoàn tiền", 409);
        // Deliberate row write: a payout using an older serializable snapshot must conflict,
        // rather than miss this return when it crosses the seven-day deadline mid-transaction.
        await store.Set<SellerSettlement>().Where(s => s.Status == "PENDING"
            && store.Set<SellerOrder>().Any(o => o.Id == s.SellerOrderId && o.OrderId == orderId))
            .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.NetAmount, s => s.NetAmount), ct);
        var refund = new Refund { Destination = "USER_WALLET", PaymentId = payment.Id, Amount = payment.Amount, ShippingRefundAmount=Math.Min(payment.Amount,Math.Max(0,order.ShippingFee-order.ShippingDiscountAmount)), Reason = input.Reason.Trim(), Status = "PENDING", IdempotencyKey = idempotencyKey, RequestHash = hash, CreatedAt = DateTimeOffset.UtcNow };
        store.Set<Refund>().Add(refund); await store.SaveChangesAsync(ct); await tx.CommitAsync(ct); return refund.Id;
    }

    private IQueryable<RefundDto> RefundQuery(Guid? userId) => from refund in store.Set<Refund>().AsNoTracking() join payment in store.Set<Payment>() on refund.PaymentId equals payment.Id join order in store.Set<Order>() on payment.OrderId equals order.Id where userId == null || order.UserId == userId
        orderby refund.CreatedAt descending, refund.Id select new RefundDto(refund.Id, order.Id, refund.Amount, refund.Reason, refund.Status, refund.ProviderRefundCode, refund.RestockReturnedItems, refund.CreatedAt, refund.CompletedAt,refund.ShippingDeductionAmount,refund.Amount-refund.ShippingDeductionAmount,refund.ShippingRefundAmount,refund.Destination);
    public Task<PageResult<RefundDto>> RefundsAsync(Guid userId, CatalogQuery query, CancellationToken ct) => Page(RefundQuery(userId), query, ct);
    public async Task<PageResult<RefundDto>> AdminRefundsAsync(Guid accountId, CatalogQuery query, CancellationToken ct) { await RequireAdmin(accountId, ct); return await Page(RefundQuery(null), query, ct); }

    public async Task SetRefundStatusAsync(Guid accountId, Guid id, RefundStatusRequest input, CancellationToken ct)
    {
        await using var tx = store.HasTransaction ? null : await store.BeginTransactionAsync(ct); await RequireAdmin(accountId, ct);
        var refund = await store.Set<Refund>().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new BusinessException("Không tìm thấy yêu cầu hoàn tiền", 404);
        if (input.Status == "COMPLETED" && refund.Mode != "LEGACY_FULL") input = input with { RestockReturnedItems = refund.RestockReturnedItems };
        if (refund.Mode != "LEGACY_FULL" && (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 2000)) throw new BusinessException("Cần lý do xử lý hoàn tiền.");
        if (refund.Mode == "UNALLOCATED_PAYMENT")
        {
            await HandleUnallocatedAsync(accountId,refund,input,ct);await store.SaveChangesAsync(ct);if(tx!=null)await tx.CommitAsync(ct);return;
        }
        if (input.Status == "COMPLETED" && refund.Destination == "USER_WALLET")
        {
            var reference = UserWalletRefunds.Reference(refund.Id);
            if (!string.IsNullOrWhiteSpace(input.ProviderRefundCode) && input.ProviderRefundCode != reference || input.ActualCashAmount is > 0)
                throw new BusinessException("Yêu cầu này hoàn vào ví người dùng, không chuyển tiền qua ngân hàng.", 409);
            input = input with { ProviderRefundCode = reference, ActualCashAmount = null, ExecutedAt = null };
        }
        if (input.Status == "COMPLETED" && refund.Destination == "ORIGINAL" && RefundMoneyRules.CustomerAmount(refund) == 0) input = input with { ProviderRefundCode = "NO-CASH-REFUND:"+refund.Id };
        if (refund.Status == input.Status)
        {
            if (input.Status == "COMPLETED" && (refund.ProviderRefundCode != input.ProviderRefundCode || refund.RestockReturnedItems != input.RestockReturnedItems)) throw new BusinessException("Xác nhận hoàn tiền không khớp", 409);
            if (input.Status == "APPROVED" && refund.RestockReturnedItems != input.RestockReturnedItems)
            {
                if (input.RestockReturnedItems && (refund.ReturnReceivedAt == null || RefundMoneyRules.ShippingOnly(refund))) throw new BusinessException("Chỉ nhập kho hàng đã xác minh nhận hoàn.",409);
                if (await store.Set<MarketplaceTransfer>().AnyAsync(t => t.SubjectType == "REFUND" && t.SubjectId == id && t.Status != "VERIFIED_FAILED",ct)) throw new BusinessException("Khoản hoàn đang thực hiện; không thay đổi quyết định nhập kho.",409);
                var execution = await store.Set<AuditLog>().Where(a => a.EntityType == "Refund" && a.EntityId == id && a.Action.StartsWith("ONLINE_REFUND_")).OrderByDescending(a => a.CreatedAt).Select(a => a.Action).FirstOrDefaultAsync(ct);
                if (execution is "ONLINE_REFUND_PROCESSING" or "ONLINE_REFUND_UNKNOWN" or "ONLINE_REFUND_SUCCEEDED") throw new BusinessException("Cần đối soát lần hoàn qua cổng trước khi thay đổi quyết định nhập kho.",409);
                refund.RestockReturnedItems = input.RestockReturnedItems;Audit(accountId,"REFUND_RESTOCK_DECISION","Refund",id);
                await store.SaveChangesAsync(ct);if (tx != null) await tx.CommitAsync(ct);
            }
            return;
        }
        if (input.Status == "APPROVED" && refund.Status == "PENDING")
        {
            if (refund.ReturnStage == "CANCEL_PENDING" || await store.Set<OrderComplaint>().AnyAsync(c => c.RefundId == id && c.Status != "RESOLVED" && c.Status != "REJECTED",ct)) throw new BusinessException("Cần hoàn tất kết luận khiếu nại hoặc đối soát hủy vận đơn trước khi duyệt tiền.",409);
            if (refund.Mode == "RETURN_REFUND" && refund.ReturnReceivedAt == null) throw new BusinessException("Cần xác nhận nhận hàng trả hoặc ra quyết định chỉ hoàn tiền trước khi duyệt.",409);
            if (input.RestockReturnedItems && (refund.ReturnReceivedAt == null || RefundMoneyRules.ShippingOnly(refund))) throw new BusinessException("Chỉ nhập lại kho hàng đã xác minh nhận hoàn.",409);
            refund.RestockReturnedItems = input.RestockReturnedItems;
            refund.ReturnStage = "APPROVED_REFUND";
            refund.StageDueAt = null;
            refund.Status = "APPROVED";
        }
        else if (input.Status == "REJECTED" && refund.Status == "PENDING") { await ReturnWorkflow.RejectAsync(store,refund,accountId,input.Reason,ct); }
        else if (input.Status == "COMPLETED" && refund.Status == "APPROVED")
        {
            if (string.IsNullOrWhiteSpace(input.ProviderRefundCode) || input.ProviderRefundCode.Length > 150) throw new BusinessException("Cần mã xác nhận hoàn tiền thực tế");
            await RefundMoneyRules.LockPaymentAsync(store,refund.Id,ct);
            var payment = await store.Set<Payment>().SingleAsync(x => x.Id == refund.PaymentId, ct);
            var order = await store.Set<Order>().SingleAsync(x => x.Id == payment.OrderId, ct);
            var preDelivery = refund.Mode == PreDeliveryIncidents.RefundMode && await PreDeliveryIncidents.VerifiedAsync(store,order,ct);
            if(payment.PaymentMethod=="COD"&&!await CarrierCollectionRules.EarnedPayments(store).AnyAsync(e=>e.Payment.Id==payment.Id,ct))
                throw new BusinessException("Cần xác minh số tiền COD thực thu trước khi xác nhận hoàn tiền.",409);
            if(order.FinanceReviewRequired&&!RefundMoneyRules.ShippingOnly(refund))throw new BusinessException("Cần rà soát phân bổ trợ giá gốc của đơn cũ trước khi xác nhận hoàn tiền.",409);
            if ((!RefundMoneyRules.ShippingOnly(refund)&&(payment.Status is not ("PAID" or "PARTIALLY_REFUNDED") || !preDelivery && order.Status is not ("DELIVERED" or "COMPLETED" or "RETURNED" or "CANCELLED")))
                ||RefundMoneyRules.ShippingOnly(refund)&&payment.Status is not("PAID" or "PARTIALLY_REFUNDED" or "REFUNDED")
                || order.Status=="CANCELLED"&&refund.Mode!="CANCELLATION"&&!RefundMoneyRules.ShippingOnly(refund)
                || refund.Amount > payment.Amount || refund.Mode == "RETURN_REFUND" && refund.ReturnReceivedAt == null) throw new BusinessException("Giao dịch hoàn tiền không khớp", 409);
            var executedAt=(input.ExecutedAt??DateTimeOffset.UtcNow).ToUniversalTime();executedAt=executedAt.AddTicks(-(executedAt.Ticks%10));
            if(executedAt.Year<2000||executedAt>DateTimeOffset.UtcNow.AddMinutes(5)||payment.PaidAt!=null&&executedAt<payment.PaidAt)throw new BusinessException("Thời điểm hoàn tiền thực tế không hợp lệ.",409);
            var refunded = await store.Set<Refund>().Where(r => r.PaymentId == payment.Id && r.OnlineBankReceiptId == null && r.Mode!="RETURN_FEE_REFUND"&&r.Status == "COMPLETED").SumAsync(r => r.Amount,ct);
            if (refund.Mode!="RETURN_FEE_REFUND"&&refunded+refund.Amount > payment.Amount) throw new BusinessException("Tổng hoàn tiền vượt thanh toán.",409);
            var alreadyReimbursed=await store.Set<Refund>().Where(r=>r.PaymentId==payment.Id&&r.OnlineBankReceiptId==null&&r.Status=="COMPLETED").SumAsync(r=>r.Amount-r.ShippingDeductionAmount,ct);
            if(alreadyReimbursed+RefundMoneyRules.CustomerAmount(refund)>payment.Amount)throw new BusinessException("Tổng tiền hoàn cho khách vượt thanh toán gốc.",409);
            if(input.RestockReturnedItems&&(RefundMoneyRules.ShippingOnly(refund)||refund.Mode!="LEGACY_FULL"&&refund.ReturnReceivedAt==null))throw new BusinessException("Chỉ nhập kho hàng hóa đã xác minh nhận hoàn.",409);
            await ShippingChargeRules.ValidateRefundDeductionAsync(store,refund,ct);
            // Customer reimbursement cannot establish an unknown voucher payer or
            // turn a provisional original fee into recognized historical revenue.
            if(await PlatformFeeRules.ProvisionalFundingOrderIds(store).ContainsAsync(order.Id,ct)
                &&!await store.Set<AuditLog>().AnyAsync(a=>a.EntityType=="Order"&&a.EntityId==order.Id&&a.Action=="ORIGINAL_FUNDING_UNVERIFIED_AT_REFUND",ct))
                Audit(accountId,"ORIGINAL_FUNDING_UNVERIFIED_AT_REFUND","Order",order.Id);
            if(input.ActualCashAmount!=null&&input.ActualCashAmount!=await FinancialCashRules.RefundCashAsync(store,payment.Id,RefundMoneyRules.CustomerAmount(refund),ct))throw new BusinessException("Số tiền thực hoàn không khớp phần làm tròn có tính các lần hoàn trước.",409);
            await MarketplaceLedger.ReleaseReturnAsync(store,refund.Id,accountId,ct);
            if (refund.Mode == "LEGACY_FULL") { await ReverseRewardsAsync(order, refund.Id, ct);await ReverseSettlementsAsync(order.Id, refund.Id, ct); }
            else if(refund.Mode!="CANCELLATION"&&!RefundMoneyRules.ShippingOnly(refund))await ReverseCaseAsync(order,refund,input.RestockReturnedItems,ct);
            if (input.RestockReturnedItems && refund.Mode == "LEGACY_FULL")
            {
                foreach (var reservation in await store.Set<InventoryReservation>().Where(x => x.OrderId == order.Id && x.Status == "CONSUMED").ToListAsync(ct))
                {
                    var variant = await store.Set<ProductVariant>().SingleAsync(x => x.Id == reservation.VariantId, ct);
                    variant.StockQuantity = checked(variant.StockQuantity + reservation.Quantity); reservation.Status = "RETURNED";
                    store.Set<InventoryMovement>().Add(new InventoryMovement { OrderId = order.Id, VariantId = variant.Id, Quantity = reservation.Quantity, Type = "RETURN", CreatedAt = DateTimeOffset.UtcNow });
                }
            }
            var oldOrderStatus = order.Status;
            // Zero-priced sponsored items can remain after all customer cash has been refunded.
            var allItemsReturned = refund.Mode is "LEGACY_FULL" or "CANCELLATION" || !await store.Set<OrderItem>().AnyAsync(i => i.OrderId == order.Id && i.Quantity >
                ((from l in store.Set<RefundLine>() join r in store.Set<Refund>() on l.RefundId equals r.Id
                 where l.OrderItemId == i.Id && (r.Status == "COMPLETED" || r.Id == refund.Id) select (int?)l.Quantity).Sum() ?? 0),ct);
            refund.Status = "COMPLETED"; refund.ProviderRefundCode = input.ProviderRefundCode; refund.RestockReturnedItems = input.RestockReturnedItems; refund.CompletedAt = executedAt;
            refund.ActualCashAmount=input.ActualCashAmount;refund.RoundingDifference=input.ActualCashAmount!=null?RefundMoneyRules.CustomerAmount(refund)-input.ActualCashAmount:null;
            refund.ClosedAt = refund.CompletedAt;
            var fullRefund = refunded+refund.Amount == payment.Amount && allItemsReturned;
            payment.Status = RefundMoneyRules.ShippingOnly(refund)&&payment.Status=="REFUNDED"?"REFUNDED":fullRefund ? "REFUNDED" : "PARTIALLY_REFUNDED";order.PaymentStatus = payment.Status;
            if (allItemsReturned&&refund.Mode!="CANCELLATION"&&!RefundMoneyRules.ShippingOnly(refund))
            {
                order.Status = "REFUNDED";
                foreach (var seller in await store.Set<SellerOrder>().Where(x => x.OrderId == order.Id).ToListAsync(ct)) seller.Status = "REFUNDED";
            }
            refund.ReturnStage = "COMPLETED";
            var actualCash=input.ActualCashAmount??RefundMoneyRules.CustomerAmount(refund);
            if (refund.Destination == "USER_WALLET") await UserWalletRefunds.CreditAsync(store, order, payment, refund, ct);
            if(refund.Destination == "ORIGINAL" && actualCash>0)store.Set<PaymentTransaction>().Add(new PaymentTransaction { PaymentId = payment.Id, Provider = payment.PaymentMethod, TransactionCode = input.ProviderRefundCode, EventId = "refund:" + refund.Id, Amount = -actualCash, Status = "REFUNDED", ResponseData = "{}", CreatedAt = executedAt });
            store.Set<OrderStatusHistory>().Add(new OrderStatusHistory { OrderId = order.Id, OldStatus = oldOrderStatus, NewStatus = order.Status, ChangedByAccountId = accountId, Note = "Hoàn tiền " + input.ProviderRefundCode, CreatedAt = DateTimeOffset.UtcNow });
            await UserNotifications.AddAsync(store, order.UserId, "REFUND_COMPLETED", "Đã hoàn tiền đơn " + order.OrderCode, refund.Destination == "USER_WALLET" ? "Tiền hoàn đã được cộng vào ví người dùng." : "Mã xác nhận hoàn tiền: " + input.ProviderRefundCode, "Order", order.Id, ct);
        }
        else throw new BusinessException("Chuyển trạng thái hoàn tiền không hợp lệ", 409);
        if (refund.Mode != "LEGACY_FULL")
        {
            var eventOrder = await store.Set<Payment>().Where(p => p.Id == refund.PaymentId).Select(p => p.OrderId).SingleAsync(ct);
            store.Set<AfterSalesEvent>().Add(new AfterSalesEvent { ActorAccountId = accountId,OrderId = eventOrder,RefundId = id,Action = refund.ReturnStage == "CANCEL_PENDING" ? "REFUND_REJECT_PENDING" : "REFUND_"+input.Status,Reason = input.Reason });
        }
        Audit(accountId, refund.ReturnStage == "CANCEL_PENDING" ? "REFUND_REJECT_PENDING" : "REFUND_" + input.Status, "Refund", id); await store.SaveChangesAsync(ct); if(tx!=null)await tx.CommitAsync(ct);
    }

    private async Task ReverseRewardsAsync(Order order, Guid refundId, CancellationToken ct)
    {
        var member = await store.Set<UserMembership>().SingleAsync(x => x.UserId == order.UserId, ct);
        var earned = await store.Set<PointTransaction>().SingleOrDefaultAsync(x => x.MembershipId == member.Id && x.ReferenceId == order.Id && x.ReferenceType == "Order" && x.Type == "ORDER_EARN", ct);
        if (earned is not null)
        {
            if (member.TotalQualifiedSpend < order.Subtotal - order.DiscountAmount) throw new BusinessException("Doanh số thành viên không khớp", 409);
            member.TotalQualifiedSpend -= order.Subtotal - order.DiscountAmount; RewardLedger.Reverse(store, member, earned.Points, refundId);
            await LoyaltyQueries.RefreshMembershipAsync(store, member, ct);
        }
        var commissions = await (from commission in store.Set<AffiliateCommission>() join item in store.Set<OrderItem>() on commission.OrderItemId equals item.Id where item.OrderId == order.Id && (commission.Status == "PENDING" || commission.Status == "APPROVED" || commission.Status == "PAID") select commission).ToListAsync(ct);
        foreach (var group in commissions.GroupBy(x => x.AffiliateProfileId))
        {
            var wallet = await store.Set<AffiliateWallet>().SingleAsync(x => x.AffiliateProfileId == group.Key, ct);
            var pending = group.Where(x => x.Status == "PENDING").Sum(x => x.CommissionAmount); var approved = group.Where(x => x.Status is "APPROVED" or "PAID").Sum(x => x.CommissionAmount);
            if (wallet.PendingBalance < pending) throw new BusinessException("Sổ cái hoa hồng chờ duyệt không khớp", 409);
            wallet.PendingBalance -= pending; WalletLedger.Entry(store, wallet, "PENDING_DEBIT", -pending, wallet.PendingBalance, "Refund", refundId);
            var available = Math.Min(wallet.AvailableBalance, approved); wallet.AvailableBalance -= available;
            WalletLedger.Entry(store, wallet, "DEBIT", -available, wallet.AvailableBalance, "Refund", refundId);
            if (available < approved) { wallet.DebtBalance += approved - available; WalletLedger.Entry(store, wallet, "DEBT_CREDIT", approved - available, wallet.DebtBalance, "Refund", refundId); }
            wallet.UpdatedAt = DateTimeOffset.UtcNow; foreach (var commission in group)
            {
                if (commission.PolicyVersion == AffiliateV2Rules.Policy)
                {
                    await AffiliateSponsorshipBudget.ReverseAsync(store, commission, commission.PlatformCommissionAmount - commission.ReversedPlatformAmount, commission.Status is "APPROVED" or "PAID", refundId, ct);
                    commission.ReversedShopAmount = commission.ShopCommissionAmount; commission.ReversedPlatformAmount = commission.PlatformCommissionAmount;
                    commission.ReversedAmount = commission.CommissionAmount;
                }
                commission.Status = "REVERSED";
            }
        }
    }

    private async Task ReverseSettlementsAsync(Guid orderId, Guid refundId, CancellationToken ct)
    {
        var settlements = await (from settlement in store.Set<SellerSettlement>() join seller in store.Set<SellerOrder>() on settlement.SellerOrderId equals seller.Id where seller.OrderId == orderId select settlement).ToListAsync(ct);
        foreach (var settlement in settlements)
        {
            var net = settlement.NetAmount-settlement.RefundedNet;
            if (settlement.SettledAt != null && settlement.StoreId != null && net > 0)
            {
                await MarketplaceLedger.CoordinateAsync(store,settlement.StoreId.Value,ct);
                MarketplaceLedger.Post(store,settlement.StoreId.Value,"REFUND_DEBIT",-net,$"refund:{refundId}:{settlement.Id}","Hoàn toàn bộ đơn hàng theo yêu cầu trước đây.",orderId);
            }
            if (settlement.Status == "PENDING") settlement.Status = "CANCELLED";
            else if (settlement.SettledAt == null && settlement.Status == "PAID" && net > 0) store.Set<SellerSettlementAdjustment>().Add(new SellerSettlementAdjustment { SellerSettlementId = settlement.Id, RefundId = refundId, Amount = net, RemainingAmount = net, Status = "OPEN", CreatedAt = DateTimeOffset.UtcNow });
            store.Set<SettlementRefundAllocation>().Add(new SettlementRefundAllocation { RefundId = refundId,SettlementId = settlement.Id,GrossAmount = settlement.GrossAmount-settlement.RefundedGross,FeeAmount = settlement.FeeAmount-settlement.RefundedFee,NetAmount = net,ShopAffiliateAmount = settlement.ShopAffiliateAmount - settlement.RefundedShopAffiliateAmount,PlatformVoucherSubsidy = settlement.PlatformVoucherSubsidy });
            settlement.RefundedGross = settlement.GrossAmount;settlement.RefundedFee = settlement.FeeAmount;settlement.RefundedNet = settlement.NetAmount;
            settlement.RefundedShopAffiliateAmount = settlement.ShopAffiliateAmount;
        }
    }

    public async Task<PageResult<SettlementDto>> SettlementsAsync(Guid accountId, bool allBrands, CatalogQuery query, CancellationToken ct)
    {
        if (allBrands) await RequireAdmin(accountId, ct);
        else if (!await store.Set<Store>().AnyAsync(s => s.OwnerAccountId == accountId && s.StoreType == 1 && s.DeletedAt == null, ct)
            && !await store.Set<Account>().AnyAsync(x => x.Id == accountId && x.Status == 1 && (x.Role == "BrandOwner" || x.Role == "BrandStaff"), ct)) throw new BusinessException("Cần quyền quản lý cửa hàng", 403);
        var source = store.Set<SellerSettlement>().AsNoTracking().Where(x => allBrands
            || x.StoreId != null && store.Set<Store>().Any(s => s.Id == x.StoreId && s.OwnerAccountId == accountId && s.StoreType == 1 && s.DeletedAt == null)
            || x.StoreId == null && (store.Set<Brand>().Any(b => b.Id == x.BrandId && b.OwnerAccountId == accountId) || store.Set<BrandMember>().Any(m => m.BrandId == x.BrandId && m.AccountId == accountId && m.Status == 1 && (m.Role == "Owner" || m.Role == "Manager"))));
        return await Page(from s in source join seller in store.Set<SellerOrder>() on s.SellerOrderId equals seller.Id orderby s.CreatedAt descending, s.Id select new SettlementDto(s.Id, seller.OrderId, s.BrandId, s.GrossAmount, s.FeeAmount, s.NetAmount, s.PaidAmount, s.Status, s.TransactionReference, s.CreatedAt, s.PaidAt, s.StoreId, s.ShopAffiliateAmount, s.RefundedShopAffiliateAmount, s.PlatformVoucherSubsidy), query, ct);
    }

    public async Task PaySettlementAsync(Guid accountId, Guid id, SettlementPaymentRequest input, CancellationToken ct)
    {
        await using var tx = await store.BeginTransactionAsync(ct); await RequireAdmin(accountId, ct);
        var settlement = await store.Set<SellerSettlement>().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw new BusinessException("Không tìm thấy đối soát", 404);
        if (settlement.Status == "PAID") { if (settlement.PaidAmount > 0 && settlement.TransactionReference != input.TransactionReference) throw new BusinessException("Mã giao dịch không khớp", 409); return; }
        throw new BusinessException("Doanh thu được tự động quyết toán vào số dư shop. Chuyển tiền qua yêu cầu rút tiền của shop, không thanh toán riêng từng đơn.",409);
    }

    public async Task<PageResult<SettlementAdjustmentDto>> AdjustmentsAsync(Guid accountId, CatalogQuery query, CancellationToken ct)
    {
        await RequireAdmin(accountId, ct);
        return await Page(store.Set<SellerSettlementAdjustment>().AsNoTracking().OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
            .Select(x => new SettlementAdjustmentDto(x.Id, x.SellerSettlementId, x.RefundId, x.Amount, x.RemainingAmount, x.Status, x.CreatedAt)), query, ct);
    }
}
