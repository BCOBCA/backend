using BCOBCA.BLL.Common;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class RefundSettlementService
{
    private async Task ReverseCaseAsync(Order order,Refund refund,bool restock,CancellationToken ct)
    {
        var lines = await (from l in store.Set<RefundLine>() join i in store.Set<OrderItem>() on l.OrderItemId equals i.Id
                           where l.RefundId == refund.Id select new { Line = l,Item = i }).ToArrayAsync(ct);
        if (lines.Length == 0 || lines.Any(l => l.Item.OrderId != order.Id)) throw new BusinessException("Chi tiết hoàn tiền không khớp đơn.",409);
        var settlements = await (from s in store.Set<SellerSettlement>() join so in store.Set<SellerOrder>() on s.SellerOrderId equals so.Id where so.OrderId == order.Id select s).ToArrayAsync(ct);
        foreach (var s in settlements)
        {
            var selectedLines = lines.Where(l => l.Item.BrandId == s.BrandId && l.Item.StoreId == s.StoreId).ToArray();
            var subsidy = selectedLines.Sum(l => l.Line.PlatformVoucherSubsidy);
            var gross = selectedLines.Sum(l => l.Line.Amount)+subsidy;
            if (gross == 0) continue;
            if (s.GrossAmount <= 0 || s.RefundedGross+gross > s.GrossAmount) throw new BusinessException("Khoản hoàn vượt doanh thu gốc.",409);
            var nextFee = decimal.Round((s.RefundedGross+gross)*s.FeeAmount/s.GrossAmount,2,MidpointRounding.AwayFromZero);
            var fee = nextFee-s.RefundedFee;
            decimal affiliateRebate = 0;
            foreach (var selected in selectedLines.Where(l => l.Item.AffiliatePolicyVersion == AffiliateV2Rules.Policy))
            {
                var previousQuantity = await (from l in store.Set<RefundLine>() join r in store.Set<Refund>() on l.RefundId equals r.Id
                    where l.OrderItemId == selected.Item.Id && r.Status == "COMPLETED" select (int?)l.Quantity).SumAsync(ct) ?? 0;
                affiliateRebate += AffiliateV2Rules.Refund(selected.Item.AffiliateShopAmountSnapshot, selected.Item.Quantity, previousQuantity, selected.Line.Quantity);
            }
            var net = gross-fee-affiliateRebate;
            s.RefundedShopAffiliateAmount += affiliateRebate;
            s.RefundedGross += gross;s.RefundedFee = nextFee;s.RefundedNet += net;
            refund.FeeReversal += fee;refund.SellerNetReversal += net;
            store.Set<SettlementRefundAllocation>().Add(new SettlementRefundAllocation { RefundId = refund.Id,SettlementId = s.Id,GrossAmount = gross,FeeAmount = fee,NetAmount = net,ShopAffiliateAmount = affiliateRebate,PlatformVoucherSubsidy = subsidy });
            if (s.SettledAt != null && s.StoreId != null)
            {
                await MarketplaceLedger.CoordinateAsync(store,s.StoreId.Value,ct);
                MarketplaceLedger.Post(store,s.StoreId.Value,"REFUND_DEBIT",-net,$"refund:{refund.Id}:{s.Id}",refund.Reason,order.Id);
            }
            else if (s.Status == "PAID" && net > 0)
                store.Set<SellerSettlementAdjustment>().Add(new SellerSettlementAdjustment { SellerSettlementId = s.Id,RefundId = refund.Id,Amount = net,RemainingAmount = net,Status = "OPEN",CreatedAt = DateTimeOffset.UtcNow });
            if (s.RefundedNet == s.NetAmount && s.Status == "PENDING") s.Status = "CANCELLED";
        }
        var member = await store.Set<UserMembership>().SingleAsync(m => m.UserId == order.UserId,ct);
        var earned = await store.Set<PointTransaction>().SingleOrDefaultAsync(p => p.MembershipId == member.Id && p.Type == "ORDER_EARN" && p.ReferenceId == order.Id,ct);
        if (earned != null)
        {
            var merchandise = await store.Set<OrderItem>().Where(i => i.OrderId == order.Id).SumAsync(i => i.TotalPrice,ct);
            var previous = await store.Set<Refund>().Where(r => r.PaymentId == refund.PaymentId && r.Status == "COMPLETED"
                && r.OnlineBankReceiptId == null && r.Mode != "SHIPPING_FEE_REFUND" && r.Mode != "RETURN_FEE_REFUND").ToArrayAsync(ct);
            var targetPoints = merchandise <= 0 ? 0 : checked((long)decimal.Floor(earned.Points*Math.Min(merchandise,previous.Sum(r => r.Amount-r.ShippingRefundAmount)+RefundMoneyRules.Merchandise(refund))/merchandise));
            refund.ReversedPoints = Math.Max(0, targetPoints-previous.Sum(r => r.ReversedPoints));
            if (member.TotalQualifiedSpend < RefundMoneyRules.Merchandise(refund)) throw new BusinessException("Doanh số thành viên không khớp khoản hoàn.",409);
            member.TotalQualifiedSpend -= RefundMoneyRules.Merchandise(refund);RewardLedger.Reverse(store,member,refund.ReversedPoints,refund.Id);
            await LoyaltyQueries.RefreshMembershipAsync(store,member,ct);
        }
        var itemIds = lines.Select(l => l.Item.Id).ToArray();
        var commissions = await store.Set<AffiliateCommission>().Where(c => itemIds.Contains(c.OrderItemId) && c.Status != "REVERSED").ToArrayAsync(ct);
        foreach (var group in commissions.GroupBy(c => c.AffiliateProfileId))
        {
            var wallet = await store.Set<AffiliateWallet>().SingleAsync(w => w.AffiliateProfileId == group.Key,ct);
            decimal pending = 0,approved = 0;
            foreach (var commission in group)
            {
                var selected = lines.Single(l => l.Item.Id == commission.OrderItemId);
                var previousQuantity = await (from l in store.Set<RefundLine>() join r in store.Set<Refund>() on l.RefundId equals r.Id
                                              where l.OrderItemId == selected.Item.Id && r.Status == "COMPLETED" select (int?)l.Quantity).SumAsync(ct) ?? 0;
                var reverse = MarketplaceMoneyRules.QuantityRefund(commission.CommissionAmount,selected.Item.Quantity,previousQuantity,selected.Line.Quantity);
                if (commission.PolicyVersion == AffiliateV2Rules.Policy)
                {
                    var shopReverse = AffiliateV2Rules.Refund(commission.ShopCommissionAmount, selected.Item.Quantity, previousQuantity, selected.Line.Quantity);
                    var platformReverse = AffiliateV2Rules.Refund(commission.PlatformCommissionAmount, selected.Item.Quantity, previousQuantity, selected.Line.Quantity);
                    await AffiliateSponsorshipBudget.ReverseAsync(store, commission, platformReverse, commission.Status is "APPROVED" or "PAID", refund.Id, ct);
                    commission.ReversedShopAmount += shopReverse; commission.ReversedPlatformAmount += platformReverse;
                    reverse = shopReverse + platformReverse;
                }
                if (commission.Status == "PENDING") pending += reverse;else approved += reverse;
                commission.ReversedAmount += reverse;if (commission.ReversedAmount == commission.CommissionAmount) commission.Status = "REVERSED";
            }
            if (pending > wallet.PendingBalance) throw new BusinessException("Số dư hoa hồng chờ thu hồi không khớp.",409);
            wallet.PendingBalance -= pending;WalletLedger.Entry(store,wallet,"PENDING_DEBIT",-pending,wallet.PendingBalance,"Refund",refund.Id);
            await RecoverAvailableAffiliateAsync(wallet, approved, refund.Id, ct);
            wallet.UpdatedAt = DateTimeOffset.UtcNow;
        }
        foreach (var selected in lines.Where(l => l.Item.AffiliatePolicyVersion == AffiliateV2Rules.Policy && l.Item.AffiliateSponsorshipIdSnapshot != null))
        {
            if (commissions.Any(c => c.OrderItemId == selected.Item.Id)) continue;
            // Refunds can complete before delivery creates the pending commission.
            var previousQuantity = await (from l in store.Set<RefundLine>() join r in store.Set<Refund>() on l.RefundId equals r.Id
                where l.OrderItemId == selected.Item.Id && r.Status == "COMPLETED" select (int?)l.Quantity).SumAsync(ct) ?? 0;
            var amount = AffiliateV2Rules.Refund(selected.Item.AffiliatePlatformAmountSnapshot, selected.Item.Quantity, previousQuantity, selected.Line.Quantity);
            var key = $"placement-refund:{refund.Id}:{selected.Item.Id}";
            if (amount > 0 && !await store.Set<AffiliateBudgetEntry>().AnyAsync(e => e.Reference == key, ct))
            {
                var sponsor = await store.Set<AffiliateSponsorship>().SingleAsync(s => s.Id == selected.Item.AffiliateSponsorshipIdSnapshot, ct);
                sponsor.CommittedAmount -= amount; sponsor.ReleasedAmount += amount;
                AffiliateSponsorshipBudget.Entry(store, sponsor, selected.Item, "RELEASE", key, amount);
            }
        }
        if (restock)
        {
            if (refund.ReturnReceivedAt == null) throw new BusinessException("Chỉ nhập kho khi đã nhận lại hàng thực tế.",409);
            foreach (var selected in lines)
            {
                if (selected.Item.VariantId == null) continue;
                var variant = await store.Set<ProductVariant>().SingleAsync(v => v.Id == selected.Item.VariantId,ct);
                variant.StockQuantity = checked(variant.StockQuantity+selected.Line.Quantity);
                store.Set<InventoryMovement>().Add(new InventoryMovement { VariantId = variant.Id,OrderId = order.Id,Quantity = selected.Line.Quantity,Type = "RETURN",CreatedAt = DateTimeOffset.UtcNow });
            }
        }
    }

    private async Task RecoverAvailableAffiliateAsync(AffiliateWallet wallet, decimal amount, Guid refundId, CancellationToken ct)
    {
        if (amount <= 0) return;
        var available = Math.Min(wallet.AvailableBalance, amount);
        wallet.AvailableBalance -= available;
        WalletLedger.Entry(store, wallet, "DEBIT", -available, wallet.AvailableBalance, "Refund", refundId);
        var shortfall = amount - available;
        var userId = await store.Set<AffiliateProfile>().Where(p => p.Id == wallet.AffiliateProfileId).Select(p => p.UserId).SingleAsync(ct);
        var recovered = 0m;
        if (shortfall > 0)
        {
            wallet.DebtBalance += shortfall;
            WalletLedger.Entry(store, wallet, "DEBT_CREDIT", shortfall, wallet.DebtBalance, "Refund", refundId);
            var userWallet = await store.Set<UserWallet>().SingleOrDefaultAsync(w => w.UserId == userId, ct);
            recovered = Math.Min(userWallet?.AvailableBalance ?? 0, shortfall);
            if (userWallet != null && recovered > 0)
            {
                UserWalletLedger.Debit(store, userWallet, recovered, "AFFILIATE_RECOVERY_DEBIT", "Refund", refundId);
                wallet.DebtBalance -= recovered;
                WalletLedger.Entry(store, wallet, "DEBT_DEBIT", -recovered, wallet.DebtBalance, "Refund", refundId);
            }
        }
        await UserNotifications.AddAsync(store, userId, "AFFILIATE_RECOVERY", "Thu hồi hoa hồng đơn hoàn tiền",
            $"Đã thu hồi {available:N0}đ từ ví Affiliate, {recovered:N0}đ từ ví người dùng. Số tiền còn cần đối soát: {wallet.DebtBalance:N0}đ.", "Refund", refundId, ct);
    }
}
