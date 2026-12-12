using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class PlatformWalletService
{
    public async Task<PageResult<PlatformWalletRow>> TransactionsAsync(Guid actor, DateOnly from, DateOnly to, int page, int pageSize, string type, string search, CancellationToken ct)
    {
        var (start, end) = Range(from, to);
        await RequireAdmin(actor, ct);
        return await TransactionsCore(start, end, page, pageSize, type, search, ct);
    }
    private async Task<PageResult<PlatformWalletRow>> TransactionsCore(DateTimeOffset start, DateTimeOffset end, int page, int pageSize, string type, string search, CancellationToken ct)
    {
        if (page is < 1 or > 100000 || pageSize is < 1 or > 50 || search.Length > 200 || type is not ("ALL" or "INCOME" or "COST" or "TOPUP" or "WITHDRAW" or "EXPENSE" or "HOLD" or "RELEASE" or "REVERSAL" or "CASH_RECEIPT"))
            throw new BusinessException("Bộ lọc giao dịch không hợp lệ.");
        var automatic = Economics().Select(e => new { e.Id, Type = e.Category == "REVENUE" ? "INCOME" : "COST", Description = e.StoreName + " · " + e.Code, e.Reference,
            Amount = e.Category == "REVENUE" ? e.Amount : -e.Amount, CashDelta = e.Category == "REVENUE" ? e.Amount : -e.Amount, HeldDelta = 0m, Status = "POSTED", e.CreatedAt });
        var manual = store.Set<PlatformWalletEntry>().Select(e => new { e.Id, e.Type, e.Description, e.Reference, Amount = e.CashDelta != 0 ? e.CashDelta : -e.HeldDelta, e.CashDelta, e.HeldDelta, Status = "POSTED", e.CreatedAt });
        var receipts = store.Set<PlatformWalletCashReceipt>().Select(e => new { e.Id,Type = "CASH_RECEIPT",Description = e.Kind + " · " + e.BankReference,Reference = e.SourceReference,Amount = e.Amount,CashDelta = 0m,HeldDelta = 0m,Status = "VERIFIED",e.CreatedAt });
        var query = automatic.Concat(manual).Concat(receipts).Where(e => e.CreatedAt >= start && e.CreatedAt < end);
        if (type != "ALL") query = query.Where(e => e.Type == type);
        if (!string.IsNullOrWhiteSpace(search)) { var term = search.Trim().ToLower(); query = query.Where(e => e.Reference.ToLower().Contains(term) || e.Description.ToLower().Contains(term)); }
        var count = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(e => e.CreatedAt).ThenBy(e => e.Id).ThenBy(e => e.Type).ThenBy(e => e.Reference).Skip((page - 1) * pageSize).Take(pageSize).ToArrayAsync(ct);
        var ids = rows.Where(e => e.Type is "TOPUP" or "WITHDRAW" or "EXPENSE").Select(e => e.Id).ToArray();
        var reversed = await store.Set<PlatformWalletEntry>().Where(e => e.ReversalOfEntryId != null && ids.Contains(e.ReversalOfEntryId.Value)).Select(e => e.ReversalOfEntryId!.Value).ToArrayAsync(ct);
        var sources = ids.Select(id => id.ToString()).ToArray();
        var recoveries = await store.Set<PlatformWalletCashReceipt>().Where(e => (e.Kind == "MANUAL_RECOVERY" || e.Kind == "MANUAL_CORRECTION") && sources.Contains(e.SourceReference)).GroupBy(e => e.SourceReference).Select(g => new { Source = g.Key,Amount = g.Sum(e => e.Amount) }).ToDictionaryAsync(e => e.Source,e => e.Amount,ct);
        return new(rows.Select(e => new PlatformWalletRow(e.Id, e.Type, e.Description, e.Reference, e.Amount, e.CashDelta, e.HeldDelta, e.Status, e.CreatedAt,IsReversed:reversed.Contains(e.Id),VerifiedRecovery:recoveries.GetValueOrDefault(e.Id.ToString()))).ToArray(), page, pageSize, count);
    }
}
