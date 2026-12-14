using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace BCOBCA.BLL.Services;

public sealed partial class UserWalletService(ICommerceStore store, IConfiguration config) : IUserWalletService
{
    public async Task<UserWalletDto> GetAsync(Guid userId, CancellationToken ct)
    {
        await using var tx = await store.BeginTransactionAsync(ct);
        var wallet = await UserWalletLedger.GetOrCreateAsync(store, userId, ct);
        var debt = await (from profile in store.Set<AffiliateProfile>() join affiliate in store.Set<AffiliateWallet>() on profile.Id equals affiliate.AffiliateProfileId where profile.UserId == userId select (decimal?)affiliate.DebtBalance).SingleOrDefaultAsync(ct) ?? 0;
        var held = await store.Set<AffiliateWithdrawal>().Where(w => w.UserWalletId == wallet.Id && (w.Status == "PENDING" || w.Status == "APPROVED")).SumAsync(w => w.Amount, ct);
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return new(wallet.AvailableBalance, held, debt, wallet.Currency);
    }
    public async Task<Guid> TransferAffiliateAsync(Guid userId, string idempotencyKey, AffiliateWalletTransferRequest input, CancellationToken ct)
    {
        UserWalletLedger.Amount(input.Amount);
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 100) throw new BusinessException("Mã yêu cầu chuyển ví không hợp lệ.");
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input.Amount.ToString("0.00", CultureInfo.InvariantCulture))));
        await using var tx = await store.BeginTransactionAsync(ct);
        var existing = await store.Set<AffiliateWalletTransfer>().SingleOrDefaultAsync(t => t.UserId == userId && t.IdempotencyKey == idempotencyKey, ct);
        if (existing != null)
        {
            if (existing.RequestHash != hash) throw new BusinessException("Mã yêu cầu đã dùng cho số tiền khác.", 409);
            return existing.Id;
        }
        var source = await (from profile in store.Set<AffiliateProfile>() join wallet in store.Set<AffiliateWallet>() on profile.Id equals wallet.AffiliateProfileId where profile.UserId == userId && profile.Status == "ACTIVE" select wallet).SingleOrDefaultAsync(ct) ?? throw new BusinessException("Ví Affiliate chưa hoạt động.", 409);
        if (source.Currency != "VND" || source.DebtBalance > 0) throw new BusinessException("Cần đối soát hoa hồng bị thu hồi trước khi chuyển ví.", 409);
        if (source.AvailableBalance < input.Amount) throw new BusinessException("Số dư Affiliate khả dụng không đủ; hoa hồng đang chờ chưa được chuyển.", 409);
        var destination = await UserWalletLedger.GetOrCreateAsync(store, userId, ct);
        var transfer = new AffiliateWalletTransfer { UserId = userId, SourceWalletId = source.Id, DestinationWalletId = destination.Id, Amount = input.Amount, IdempotencyKey = idempotencyKey, RequestHash = hash };
        source.AvailableBalance -= input.Amount; source.UpdatedAt = DateTimeOffset.UtcNow;
        WalletLedger.Entry(store, source, "DEBIT", -input.Amount, source.AvailableBalance, "WalletTransfer", transfer.Id);
        UserWalletLedger.Credit(store, destination, input.Amount, "AFFILIATE_TRANSFER_CREDIT", "AffiliateTransfer", transfer.Id);
        await MarkTransferredCommissionsAsync(source, input.Amount, ct);
        store.Set<AffiliateWalletTransfer>().Add(transfer);
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct); return transfer.Id;
    }
    private async Task MarkTransferredCommissionsAsync(AffiliateWallet wallet, decimal amount, CancellationToken ct)
    {
        var remaining = amount;
        foreach (var commission in await store.Set<AffiliateCommission>().Where(c => c.AffiliateProfileId == wallet.AffiliateProfileId && c.Status == "APPROVED" && c.PaidAmount < c.CommissionAmount).OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).ToListAsync(ct))
        {
            var recovered = -await store.Set<AffiliateWalletTransaction>().Where(t => t.WalletId == wallet.Id && t.ReferenceType == "Commission" && t.ReferenceId == commission.Id && t.Type == "RECOVERY_DEBIT").SumAsync(t => t.Amount, ct);
            var payable = Math.Max(0, commission.CommissionAmount - commission.ReversedAmount - recovered);
            var portion = Math.Min(remaining, Math.Max(0, payable - commission.PaidAmount));
            commission.PaidAmount += portion; remaining -= portion;
            if (portion > 0 && commission.PaidAmount >= payable) commission.Status = "PAID";
            if (remaining == 0) break;
        }
    }
    public async Task<PageResult<WalletTransactionDto>> TransactionsAsync(Guid userId, CatalogQuery query, CancellationToken ct, string period = "all", string transactionType = "all")
    {
        var (page, size) = CatalogService.Paging(query);
        var range = WalletHistoryFilters.Range(period, DateTimeOffset.UtcNow); var search = WalletHistoryFilters.Search(query.Search);
        var source = store.Set<UserWalletTransaction>().AsNoTracking().Where(t => store.Set<UserWallet>().Any(w => w.Id == t.WalletId && w.UserId == userId));
        if (range.Start is { } start) source = source.Where(t => t.CreatedAt >= start);
        if (range.End is { } end) source = source.Where(t => t.CreatedAt < end);
        source = transactionType switch {
            "all" => source, "refund" => source.Where(t => t.ReferenceType == "Refund" && t.Type == "REFUND_CREDIT"), "transfer" => source.Where(t => t.ReferenceType == "AffiliateTransfer"),
            "recovery" => source.Where(t => t.Type == "AFFILIATE_RECOVERY_DEBIT"),
            "payment" => source.Where(t => t.ReferenceType == "Order"), "withdrawal" => source.Where(t => t.ReferenceType == "Withdrawal"),
            _ => throw new BusinessException("Loại giao dịch ví không hợp lệ.")
        };
        if (search != "") source = source.Where(t => t.Id.ToString().Contains(search) || t.ReferenceId.ToString().Contains(search));
        var total = await source.CountAsync(ct);
        var rows = await source.OrderByDescending(t => t.CreatedAt).ThenBy(t => t.Id).Skip((page - 1) * size).Take(size)
            .Select(t => new WalletTransactionDto(t.Id, t.Type, t.Amount, t.BalanceAfter, t.ReferenceType, t.ReferenceId, t.CreatedAt, "", "POSTED")).ToArrayAsync(ct);
        return new(rows, page, size, total);
    }
}
