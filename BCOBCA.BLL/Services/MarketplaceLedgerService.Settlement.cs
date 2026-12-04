using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class MarketplaceLedgerService
{
    public async Task<bool> CompleteLegacyDeliveryOneAsync(CancellationToken ct)
    {
        await using var tx=await store.BeginTransactionAsync(ct);
        var now=DateTimeOffset.UtcNow;
        var order=await store.Set<Order>().Where(o=>o.Status=="DELIVERED"&&(o.DeliveredAt!=null||o.CompletedAt!=null||store.Set<Shipment>().Any(s=>s.OrderId==o.Id&&s.DeliveredAt!=null&&(s.Status=="delivered"||s.Status=="DELIVERED"))))
            .OrderBy(o=>o.CreatedAt).ThenBy(o=>o.Id).FirstOrDefaultAsync(ct);
        if(order==null)return false;
        await store.Set<SellerSettlement>().Where(s=>store.Set<SellerOrder>().Any(so=>so.Id==s.SellerOrderId&&so.OrderId==order.Id))
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.NetAmount,x=>x.NetAmount),ct);
        order.DeliveredAt??=await SellerWalletRules.DeliveredAtAsync(store,order.Id,order.CompletedAt,ct);
        order.ProtectionExpiresAt??=order.DeliveredAt!.Value.AddDays(7);
        order.Status="COMPLETED";order.CompletedAt??=order.DeliveredAt;
        foreach(var seller in await store.Set<SellerOrder>().Where(s=>s.OrderId==order.Id).ToArrayAsync(ct))seller.Status="COMPLETED";
        store.Set<OrderStatusHistory>().Add(new OrderStatusHistory{OrderId=order.Id,OldStatus="DELIVERED",NewStatus="COMPLETED",CreatedAt=now,Note="Chuẩn hóa đơn cũ: giao thành công là hoàn thành. Hạn trả hàng và quyết toán được theo dõi riêng."});
        await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return true;
    }
    public async Task<bool> SettleOneAsync(CancellationToken ct)
    {
        await using var tx = await store.BeginTransactionAsync(ct);
        var now = DateTimeOffset.UtcNow;
        var disputed = MarketplaceLedger.DisputedOrderIds(store);
        var verifiedPayments=CarrierCollectionRules.EarnedPayments(store);
        var provisionalFunding=PlatformFeeRules.ProvisionalFundingOrderIds(store);
        var affiliateHeld = AffiliateProductSettlement.HeldOrderIds(store);
        var order = await store.Set<Order>().Where(o => (o.Status == "DELIVERED" || o.Status == "COMPLETED") && o.SettledAt == null && !o.FinanceReviewRequired && o.PlatformFeeRateSnapshot != null
            && (o.PaymentStatus == "PAID" || o.PaymentStatus == "PARTIALLY_REFUNDED")
            && verifiedPayments.Any(e=>e.Payment.OrderId==o.Id)
            && !provisionalFunding.Contains(o.Id)
            && !affiliateHeld.Contains(o.Id)
            && !store.Set<SellerSettlement>().Any(s => s.StoreId == null && s.Status == "PENDING" && store.Set<SellerOrder>().Any(so => so.Id == s.SellerOrderId && so.OrderId == o.Id))
            && o.ProtectionExpiresAt != null && o.ProtectionExpiresAt <= now && !disputed.Contains(o.Id))
            .OrderBy(o => o.ProtectionExpiresAt).ThenBy(o => o.Id).FirstOrDefaultAsync(ct);
        if (order == null) return false;
        if (await store.Set<SellerOrder>().AnyAsync(seller => seller.OrderId == order.Id && !store.Set<SellerSettlement>().Any(s => s.SellerOrderId == seller.Id),ct))
            await finance.AccrueOrderAsync(order.Id,ct);
        if (order.FinanceReviewRequired)
        { await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return true; }
        var settlements = await store.Set<SellerSettlement>().Where(s => s.Status == "PENDING" && s.SettledAt == null
            && store.Set<SellerOrder>().Any(o => o.Id == s.SellerOrderId && o.OrderId == order.Id)).OrderBy(s => s.StoreId).ToArrayAsync(ct);
        // All merchandise may be refunded while customer-paid shipping remains. Complete this
        // zero-credit order too, otherwise it would keep blocking every later worker candidate.
        foreach (var settlement in settlements)
        {
            if (settlement.StoreId == null) continue;
            await MarketplaceLedger.CoordinateAsync(store,settlement.StoreId.Value,ct);
            var credit = settlement.NetAmount-settlement.RefundedNet;
            var previousNet = await MarketplaceLedger.NetAsync(store,settlement.StoreId.Value,ct);
            var openReturnHolds = await MarketplaceLedger.ReturnHoldAsync(store,settlement.StoreId.Value,ct);
            var openWithdrawals = await store.Set<ShopWithdrawal>().Where(w => w.StoreId == settlement.StoreId && (w.Status == "PENDING" || w.Status == "APPROVED")).SumAsync(w => w.Amount,ct);
            MarketplaceLedger.Post(store,settlement.StoreId.Value,"SETTLEMENT_CREDIT",credit,"settlement:"+settlement.Id,"Hết 168 giờ bảo vệ, khách đã thanh toán và không còn tranh chấp. COD GHN chuyển về được đối soát riêng.",order.Id);
            var debtOffset = Math.Min(credit,Math.Max(0,-previousNet-openReturnHolds-openWithdrawals));
            if (debtOffset > 0) MarketplaceLedger.Post(store,settlement.StoreId.Value,"DEBT_OFFSET",0,"debt-offset:"+settlement.Id,"Doanh thu mới cấn trừ công nợ trước khi tăng số dư khả dụng.",order.Id,sourceId: settlement.Id,offset: debtOffset);
            await AllocateShippingDebtRecoveryAsync(settlement.StoreId.Value,settlement.Id,debtOffset,order.Id,ct);
            // The same new credit cannot fund both current ledger debt and the
            // separate legacy paid-refund debt a second time.
            credit-=debtOffset;
            // Recover legacy paid-refund debt once, before exposing any new spending power.
            var adjustments = await (from debt in store.Set<SellerSettlementAdjustment>() join original in store.Set<SellerSettlement>() on debt.SellerSettlementId equals original.Id
                                     where original.StoreId == settlement.StoreId && debt.RemainingAmount > 0 orderby debt.CreatedAt,debt.Id select debt).ToArrayAsync(ct);
            foreach (var adjustment in adjustments)
            {
                var recovered = Math.Min(credit,adjustment.RemainingAmount);if (recovered <= 0) break;
                adjustment.RemainingAmount -= recovered;credit -= recovered;if (adjustment.RemainingAmount == 0) adjustment.Status = "RECOVERED";
                store.Set<SellerSettlementRecovery>().Add(new SellerSettlementRecovery { AdjustmentId = adjustment.Id,AppliedToSettlementId = settlement.Id,Amount = recovered,CreatedAt = now });
                MarketplaceLedger.Post(store,settlement.StoreId.Value,"LEGACY_DEBT_RECOVERY",-recovered,$"recovery:{adjustment.Id}:{settlement.Id}","Cấn trừ công nợ hoàn tiền đã chi trước đây.",order.Id);
            }
            settlement.SettledAt = now;
            // Subsequent seller rows of the same shop must see this credit and
            // recovery. The outer transaction still commits the whole order once.
            await store.SaveChangesAsync(ct);
        }
        if (order.Status != "COMPLETED")
        {
            store.Set<OrderStatusHistory>().Add(new OrderStatusHistory { OrderId = order.Id,OldStatus = order.Status,NewStatus = "COMPLETED",CreatedAt = now,Note = "Chuẩn hóa đơn giao thành công; khoản quyết toán được ghi nhận riêng sau thời hạn bảo vệ." });
            order.Status = "COMPLETED";order.CompletedAt ??= order.DeliveredAt ?? now;
            foreach (var seller in await store.Set<SellerOrder>().Where(s => s.OrderId == order.Id).ToArrayAsync(ct)) seller.Status = "COMPLETED";
        }
        await finance.SettleOrderAffiliateAsync(order.Id, ct);
        order.SettledAt = now;
        await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return true;
    }
    private async Task<decimal> LegacyDebtAsync(Guid shop,CancellationToken ct) => await
        (from a in store.Set<SellerSettlementAdjustment>() join s in store.Set<SellerSettlement>() on a.SellerSettlementId equals s.Id
         where s.StoreId == shop && a.RemainingAmount > 0 select a.RemainingAmount).SumAsync(ct);
    public async Task<Guid> WithdrawAsync(Guid actor,Guid shop,string key,ShopWithdrawalInput input,CancellationToken ct)
    {
        Reference(key);if (key.Length > 100) throw new BusinessException("Mã yêu cầu rút tiền quá dài.");MarketplaceMoneyRules.Money(input.Amount);
        var bank = BankDataProtection.Validate(new(input.BankName,input.AccountNumber,input.AccountHolder));
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(input))));
        await using var tx = await store.BeginTransactionAsync(ct);await OwnStoreAsync(actor,shop,ct);
        var previous = await store.Set<ShopWithdrawal>().SingleOrDefaultAsync(w => w.StoreId == shop && w.IdempotencyKey == key,ct);
        if (previous != null) { if (previous.RequestHash != hash) throw new BusinessException("Mã yêu cầu đã dùng cho nội dung khác.",409);return previous.Id; }
        await MarketplaceLedger.CoordinateAsync(store,shop,ct);
        var settings = await store.Set<MarketplaceFinanceConfiguration>().SingleAsync(ct);
        if (settings.Revision != input.ExpectedConfigurationRevision) throw new BusinessException("Cấu hình rút tiền đã thay đổi. Vui lòng tải lại.",409);
        var available = await MarketplaceLedger.NetAsync(store,shop,ct)-await LegacyDebtAsync(shop,ct);
        if (input.Amount < settings.MinimumWithdrawal || input.Amount > settings.MaximumWithdrawal || input.Amount > available) throw new BusinessException("Số tiền vượt số dư khả dụng hoặc hạn mức rút tiền.",409);
        var withdrawal = new ShopWithdrawal { StoreId = shop,IdempotencyKey = key,RequestHash = hash,Amount = input.Amount,BankName = bank.BankName,MaskedAccountNumber = "****"+bank.AccountNumber[^4..],DetailsEncrypted = BankDataProtection.Encrypt(config,bank) };
        store.Set<ShopWithdrawal>().Add(withdrawal);MarketplaceLedger.Post(store,shop,"WITHDRAW_HOLD",-input.Amount,"withdraw-hold:"+withdrawal.Id,"Tạm giữ cho yêu cầu rút tiền.",actor: actor);
        Audit(actor,"REQUEST_SHOP_WITHDRAWAL",withdrawal.Id);await store.SaveChangesAsync(ct);await tx.CommitAsync(ct);return withdrawal.Id;
    }
    public async Task DecideWithdrawalAsync(Guid actor,Guid id,ShopWithdrawalDecision input,CancellationToken ct,bool actualBankPaymentVerified = false)
    {
        Reason(input.Reason);await using var tx = store.HasTransaction ? null : await store.BeginTransactionAsync(ct);await RequireAdminAsync(actor,ct);
        var w = await store.Set<ShopWithdrawal>().SingleOrDefaultAsync(w => w.Id == id,ct) ?? throw new BusinessException("Không tìm thấy yêu cầu rút.",404);
        if (w.Status == input.Status)
        { if (w.Reason != input.Reason || w.TransferReference != input.TransferReference) throw new BusinessException("Kết quả xử lý không khớp.",409);return; }
        await MarketplaceLedger.CoordinateAsync(store,w.StoreId,ct);
        if (input.Status == "APPROVED" && w.Status == "PENDING") { w.Status = "APPROVED";w.ReviewedAt = DateTimeOffset.UtcNow; }
        else if ((input.Status == "REJECTED" && w.Status == "PENDING") || (input.Status == "FAILED" && w.Status == "APPROVED"))
        {
            if (!string.IsNullOrEmpty(input.TransferReference)) throw new BusinessException("Nếu đã có chuyển tiền thực tế cần đối chiếu trước khi giải phóng khoản giữ.",409);
            w.Status = input.Status;w.CompletedAt = DateTimeOffset.UtcNow;
            MarketplaceLedger.Post(store,w.StoreId,"WITHDRAW_RELEASE",w.Amount,"withdraw-release:"+w.Id,input.Reason,actor: actor);
        }
        else if (input.Status == "PAID" && w.Status == "APPROVED")
        {
            Reference(input.TransferReference);
            if (!actualBankPaymentVerified&&await MarketplaceLedger.NetAsync(store,w.StoreId,ct)-await LegacyDebtAsync(w.StoreId,ct) < 0) throw new BusinessException("Cửa hàng phát sinh công nợ sau khi giữ tiền. Cần xử lý trước khi chi trả.",409);
            var executedAt=(input.ExecutedAt??DateTimeOffset.UtcNow).ToUniversalTime();executedAt=executedAt.AddTicks(-(executedAt.Ticks%10));
            if(executedAt<w.CreatedAt||executedAt>DateTimeOffset.UtcNow.AddMinutes(5))throw new BusinessException("Ngày chuyển tiền thực tế không hợp lệ.",409);
            if(input.ActualCashAmount!=null)FinancialCashRules.Validate(w.Amount,input.ActualCashAmount.Value);
            w.Status = "PAID";w.CompletedAt = executedAt;w.TransferReference = input.TransferReference;
            w.ActualCashAmount=input.ActualCashAmount;w.RoundingDifference=input.ActualCashAmount!=null?w.Amount-input.ActualCashAmount:null;
            MarketplaceLedger.Post(store,w.StoreId,"WITHDRAW_PAID",0,"withdraw-paid:"+w.Id,input.Reason,cash: -(input.ActualCashAmount??w.Amount),actor: actor);
        }
        else throw new BusinessException("Chuyển trạng thái rút tiền không hợp lệ.",409);
        w.Reason = input.Reason.Trim();Audit(actor,"SHOP_WITHDRAWAL_"+input.Status,id,details:new{input.Reason,input.Status,input.TransferReference,input.ExecutedAt,input.ActualCashAmount});await store.SaveChangesAsync(ct);if(tx!=null)await tx.CommitAsync(ct);
    }
    public async Task<BankDetailsDto> BankDetailsAsync(Guid actor,Guid id,CancellationToken ct)
    {
        await RequireAdminAsync(actor,ct);
        var w = await store.Set<ShopWithdrawal>().AsNoTracking().SingleOrDefaultAsync(w => w.Id == id,ct) ?? throw new BusinessException("Không tìm thấy yêu cầu.",404);
        var details = BankDataProtection.Decrypt(config,w.DetailsEncrypted);Audit(actor,"VIEW_SHOP_WITHDRAWAL_BANK",id);await store.SaveChangesAsync(ct);return details;
    }
    public async Task<PageResult<ShopWithdrawalDto>> WithdrawalsAsync(Guid actor,Guid shop,CatalogQuery q,CancellationToken ct)
    {
        await OwnStoreAsync(actor,shop,ct);var (page,size) = CatalogService.Paging(q);
        var source = store.Set<ShopWithdrawal>().AsNoTracking().Where(w => w.StoreId == shop);
        return new(await source.OrderByDescending(w => w.CreatedAt).Skip((page-1)*size).Take(size)
            .Select(w => new ShopWithdrawalDto(w.Id,w.StoreId,"",w.Amount,w.BankName,w.MaskedAccountNumber,w.Status,w.TransferReference,w.Reason,w.CreatedAt,w.ReviewedAt,w.CompletedAt,w.ActualCashAmount,w.RoundingDifference,store.Set<MarketplaceTransfer>().Where(t=>t.SubjectType=="WITHDRAWAL"&&t.SubjectId==w.Id).OrderByDescending(t=>t.CreatedAt).Select(t=>t.Status).FirstOrDefault()??"")).ToArrayAsync(ct),page,size,await source.CountAsync(ct));
    }
}
