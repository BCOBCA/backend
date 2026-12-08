using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class UserWalletService
{
    public async Task<PageResult<UserWalletHistoryDto>> HistoryAsync(Guid userId, CatalogQuery query, CancellationToken ct, string period = "all", string direction = "all")
    {
        var (page, size) = CatalogService.Paging(query);
        var range = WalletHistoryFilters.Range(period, DateTimeOffset.UtcNow);
        var search = WalletHistoryFilters.Search(query.Search);
        var walletIds = store.Set<UserWallet>().Where(w => w.UserId == userId).Select(w => w.Id);
        var withdrawals = store.Set<AffiliateWithdrawal>().AsNoTracking().Where(w => w.UserWalletId != null && walletIds.Contains(w.UserWalletId.Value));
        var orders = store.Set<Order>().Where(o => o.UserId == userId);
        var refunds = from refund in store.Set<Refund>() join payment in store.Set<Payment>() on refund.PaymentId equals payment.Id
            join order in orders on payment.OrderId equals order.Id select new { refund.Id, order.OrderCode };
        var postings = from entry in store.Set<UserWalletTransaction>().AsNoTracking()
            where walletIds.Contains(entry.WalletId)
                && !(entry.ReferenceType == "Withdrawal" && (entry.Type == "WITHDRAWAL_HOLD" || entry.Type == "WITHDRAWAL_RELEASE")
                    && withdrawals.Any(w => w.Id == entry.ReferenceId && w.UserWalletId == entry.WalletId))
            join order in orders on entry.ReferenceId equals order.Id into matchedOrders from order in matchedOrders.DefaultIfEmpty()
            join refund in refunds on entry.ReferenceId equals refund.Id into matchedRefunds from refund in matchedRefunds.DefaultIfEmpty()
            select new { entry.Id, entry.Type, Direction = entry.Amount > 0 ? "IN" : "OUT", entry.Amount, Status = "SUCCESS", entry.CreatedAt,
                ReferenceCode = entry.ReferenceType == "Order" && order != null ? order.OrderCode : entry.ReferenceType == "Refund" && refund.OrderCode != null ? refund.OrderCode : entry.ReferenceId.ToString(),
                FeeAmount = 0m, NetAmount = 0m, BankName = "", AccountNumber = "", RejectionReason = "" };
        var requests = from withdrawal in withdrawals
            let refunded = withdrawal.Status == "REJECTED" && store.Set<UserWalletTransaction>().Any(t => t.WalletId == withdrawal.UserWalletId && t.ReferenceType == "Withdrawal" && t.ReferenceId == withdrawal.Id && t.Type == "WITHDRAWAL_RELEASE" && t.Amount == withdrawal.Amount)
            select new { withdrawal.Id, Type = "WITHDRAWAL", Direction = "OUT", Amount = -withdrawal.Amount,
                Status = refunded ? "REFUNDED" : withdrawal.Status, CreatedAt = withdrawal.ProcessedAt ?? withdrawal.RequestedAt,
                ReferenceCode = withdrawal.TransactionReference != "" ? withdrawal.TransactionReference : withdrawal.Id.ToString(),
                withdrawal.FeeAmount, withdrawal.NetAmount, withdrawal.BankName, withdrawal.AccountNumber, withdrawal.RejectionReason };
        var history = postings.Concat(requests);
        history = direction switch
        {
            "all" => history, "in" => history.Where(x => x.Direction == "IN"), "out" => history.Where(x => x.Direction == "OUT"),
            _ => throw new BusinessException("Chiều giao dịch ví không hợp lệ.")
        };
        if (range.Start is { } start) history = history.Where(x => x.CreatedAt >= start);
        if (range.End is { } end) history = history.Where(x => x.CreatedAt < end);
        if (search != "") history = history.Where(x => x.ReferenceCode.ToLower().Contains(search) || x.BankName.ToLower().Contains(search) || x.AccountNumber.Contains(search) || x.Id.ToString().Contains(search));
        var total = await history.CountAsync(ct);
        var items = await history.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).Skip((page - 1) * size).Take(size)
            .Select(x => new UserWalletHistoryDto(x.Id, x.Type, x.Direction, x.Amount, x.Status, x.CreatedAt, x.ReferenceCode, x.Type == "WITHDRAWAL" ? x.FeeAmount : null, x.Type == "WITHDRAWAL" ? x.NetAmount : null, x.BankName, x.AccountNumber, x.RejectionReason)).ToArrayAsync(ct);
        return new(items, page, size, total);
    }
}
