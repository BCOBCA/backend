using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class FinanceService
{
    public async Task<PageResult<AffiliateWalletHistoryDto>> WalletHistoryAsync(Guid userId, CatalogQuery query, CancellationToken ct, string period = "all", string kind = "all")
    {
        var wallet = await Wallet(userId, ct);
        var range = WalletHistoryFilters.Range(period, DateTimeOffset.UtcNow);
        var search = WalletHistoryFilters.Search(query.Search);
        var commissions = from item in store.Set<OrderItem>().AsNoTracking()
            join order in store.Set<Order>() on item.OrderId equals order.Id
            join candidate in store.Set<AffiliateCommission>().Where(c => c.AffiliateProfileId == wallet.AffiliateProfileId)
                on item.Id equals candidate.OrderItemId into candidates
            from commission in candidates.DefaultIfEmpty()
            where commission != null || item.AffiliateProfileIdSnapshot == wallet.AffiliateProfileId && item.AffiliateCommissionAmountSnapshot > 0
            let original = commission != null ? commission.CommissionAmount : item.AffiliateCommissionAmountSnapshot ?? 0
            let returned = (from line in store.Set<RefundLine>() join refund in store.Set<Refund>() on line.RefundId equals refund.Id
                where line.OrderItemId == item.Id && refund.Status == "COMPLETED" select (int?)line.Quantity).Sum() ?? 0
            let reversed = commission != null ? commission.ReversedAmount : item.Quantity > 0 ? Math.Round(original * Math.Min(item.Quantity, returned) / item.Quantity, 2) : 0
            let remaining = Math.Max(0, original - reversed)
            let credit = store.Set<AffiliateWalletTransaction>().Where(t => commission != null && t.WalletId == wallet.Id && t.ReferenceType == "Commission" && t.ReferenceId == commission.Id && t.Type == "CREDIT").Sum(t => (decimal?)t.Amount) ?? 0
            let recovery = -(store.Set<AffiliateWalletTransaction>().Where(t => commission != null && t.WalletId == wallet.Id && t.ReferenceType == "Commission" && t.ReferenceId == commission.Id && t.Type == "RECOVERY_DEBIT").Sum(t => (decimal?)t.Amount) ?? 0)
            let creditAt = store.Set<AffiliateWalletTransaction>().Where(t => commission != null && t.WalletId == wallet.Id && t.ReferenceType == "Commission" && t.ReferenceId == commission.Id && t.Type == "CREDIT").Max(t => (DateTimeOffset?)t.CreatedAt)
            let failed = remaining <= 0 || order.Status == "CANCELLED" || order.Status == "REFUNDED" || order.Status == "RETURNED"
                || commission != null && (commission.Status == "REVERSED" || commission.Status == "REJECTED" || commission.Status == "CANCELLED")
            select new { Id = item.Id, Type = "COMMISSION",
                Amount = failed ? original : credit > 0 ? Math.Max(0, Math.Min(remaining, credit) - recovery) : remaining,
                Status = failed ? "FAILED" : credit > 0 ? "SUCCESS" : "PENDING",
                CreatedAt = failed ? order.CancelledAt ?? (commission != null ? commission.CreatedAt : item.AffiliateCapturedAt ?? order.CreatedAt)
                    : creditAt ?? item.AffiliateCapturedAt ?? order.CreatedAt,
                ReferenceCode = order.OrderCode, item.ProductName, ReversedAmount = credit > 0 ? reversed : 0m, RecoveryAmount = recovery };

        var transfers = from transfer in store.Set<AffiliateWalletTransfer>().AsNoTracking()
            join entry in store.Set<AffiliateWalletTransaction>() on transfer.Id equals entry.ReferenceId
            where transfer.UserId == userId && transfer.SourceWalletId == wallet.Id && entry.WalletId == wallet.Id
                && entry.ReferenceType == "WalletTransfer" && entry.Type == "DEBIT" && entry.Amount == -transfer.Amount
            select new { Id = transfer.Id, Type = "TRANSFER", entry.Amount, Status = "SUCCESS", entry.CreatedAt, ReferenceCode = transfer.Id.ToString(), ProductName = "", ReversedAmount = 0m, RecoveryAmount = 0m };
        var history = commissions.Concat(transfers);
        history = kind switch
        {
            "all" => history,
            "transfer" => history.Where(x => x.Type == "TRANSFER"),
            "credited" => history.Where(x => x.Type == "COMMISSION" && x.Status == "SUCCESS"),
            "pending" => history.Where(x => x.Type == "COMMISSION" && x.Status == "PENDING"),
            "failed" => history.Where(x => x.Type == "COMMISSION" && x.Status == "FAILED"),
            _ => throw new BusinessException("Loại lịch sử ví Affiliate không hợp lệ.")
        };
        if (range.Start is { } start) history = history.Where(x => x.CreatedAt >= start);
        if (range.End is { } end) history = history.Where(x => x.CreatedAt < end);
        if (search != "") history = history.Where(x => x.ReferenceCode.ToLower().Contains(search) || x.ProductName.ToLower().Contains(search) || x.Id.ToString().Contains(search));
        return await Page(history.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
            .Select(x => new AffiliateWalletHistoryDto(x.Id, x.Type, x.Amount, x.Status, x.CreatedAt, x.ReferenceCode, x.ProductName, x.ReversedAmount, x.RecoveryAmount)), query, ct);
    }
}
