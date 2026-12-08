using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class UserWalletService
{
    public async Task<Guid> WithdrawAsync(Guid userId, string idempotencyKey, WithdrawalRequest input, CancellationToken ct)
    {
        UserWalletLedger.Amount(input.Amount);
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 100) throw new BusinessException("Mã yêu cầu rút tiền không hợp lệ.");
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(input))));
        await using var tx = await store.BeginTransactionAsync(ct);
        var wallet = await UserWalletLedger.GetOrCreateAsync(store, userId, ct);
        var existing = await store.Set<AffiliateWithdrawal>().SingleOrDefaultAsync(w => w.UserWalletId == wallet.Id && w.IdempotencyKey == idempotencyKey, ct);
        if (existing != null)
        {
            if (existing.RequestHash != hash) throw new BusinessException("Mã yêu cầu đã dùng cho nội dung khác.", 409);
            return existing.Id;
        }
        var settings = await store.Set<WithdrawalConfiguration>().AsNoTracking().SingleAsync(s => s.Id == WithdrawalConfiguration.SingletonId, ct);
        if (settings.FeeAmount > 0 && input.ExpectedConfigurationRevision == null || input.ExpectedConfigurationRevision is { } revision && revision != settings.Revision)
            throw new BusinessException("Phí hoặc giới hạn rút tiền vừa thay đổi. Vui lòng kiểm tra lại trước khi gửi.", 409);
        if (input.Amount < settings.MinimumAmount || input.Amount > settings.MaximumAmount || input.Amount <= settings.FeeAmount) throw new BusinessException("Số tiền nằm ngoài giới hạn rút tiền hiện tại.");
        if (await (from profile in store.Set<AffiliateProfile>() join affiliate in store.Set<AffiliateWallet>() on profile.Id equals affiliate.AffiliateProfileId where profile.UserId == userId && affiliate.DebtBalance > 0 select affiliate.Id).AnyAsync(ct))
            throw new BusinessException("Cần đối soát hoa hồng bị thu hồi trước khi rút tiền.", 409);
        BankDetailsDto bank;
        if (input.BankAccountId is { } bankId)
        {
            var saved = await store.Set<AffiliateBankAccount>().AsNoTracking().SingleOrDefaultAsync(b => b.Id == bankId && b.UserId == userId, ct) ?? throw new BusinessException("Không tìm thấy tài khoản ngân hàng của bạn.", 404);
            bank = BankDataProtection.Validate(BankDataProtection.Decrypt(config, saved.DetailsEncrypted));
        }
        else bank = BankDataProtection.Validate(new(input.BankName, input.AccountNumber, input.AccountHolder));
        var request = new AffiliateWithdrawal { UserWalletId = wallet.Id, Amount = input.Amount, FeeAmount = settings.FeeAmount, NetAmount = input.Amount - settings.FeeAmount,
            BankName = bank.BankName, AccountNumber = "****" + bank.AccountNumber[^4..], AccountHolder = bank.AccountHolder[..1] + "***", BankDetailsEncrypted = BankDataProtection.Encrypt(config, bank),
            IdempotencyKey = idempotencyKey, RequestHash = hash, Status = "PENDING", RequestedAt = DateTimeOffset.UtcNow };
        UserWalletLedger.Debit(store, wallet, input.Amount, "WITHDRAWAL_HOLD", "Withdrawal", request.Id);
        store.Set<AffiliateWithdrawal>().Add(request);
        var admins = await store.Set<Account>().Where(a => a.Status == 1 && (a.Role == "Admin" || a.Role == "SuperAdmin")).Select(a => a.Id).ToArrayAsync(ct);
        foreach (var admin in admins) await UserNotifications.AddAccountAsync(store, admin, "USER_WITHDRAWAL_REQUESTED", "Có yêu cầu rút tiền mới", $"Yêu cầu #{request.Id.ToString()[..8]}: {request.Amount:N0} VNĐ, thực nhận {request.NetAmount:N0} VNĐ.", "UserWithdrawal", request.Id, ct);
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct); return request.Id;
    }
    public async Task<PageResult<WithdrawalDto>> WithdrawalsAsync(Guid userId, CatalogQuery query, CancellationToken ct, string period = "all")
    {
        var (page, size) = CatalogService.Paging(query); var range = WalletHistoryFilters.Range(period, DateTimeOffset.UtcNow); var search = WalletHistoryFilters.Search(query.Search);
        var source = store.Set<AffiliateWithdrawal>().AsNoTracking().Where(w => w.UserWalletId != null && store.Set<UserWallet>().Any(wallet => wallet.Id == w.UserWalletId && wallet.UserId == userId));
        if (range.Start is { } start) source = source.Where(w => w.RequestedAt >= start);
        if (range.End is { } end) source = source.Where(w => w.RequestedAt < end);
        if (!string.IsNullOrWhiteSpace(query.Status) && query.Status != "all")
        {
            if (query.Status is not ("PENDING" or "APPROVED" or "PAID" or "REJECTED")) throw new BusinessException("Trạng thái rút tiền không hợp lệ.");
            source = source.Where(w => w.Status == query.Status);
        }
        if (search != "") source = source.Where(w => w.Id.ToString().Contains(search) || w.TransactionReference.ToLower().Contains(search) || w.BankName.ToLower().Contains(search));
        var total = await source.CountAsync(ct);
        var items = await source.OrderByDescending(w => w.RequestedAt).ThenBy(w => w.Id).Skip((page - 1) * size).Take(size)
            .Select(w => new WithdrawalDto(w.Id, w.Amount, w.BankName, w.AccountNumber, w.AccountHolder, w.Status, w.TransactionReference, w.RequestedAt, w.ProcessedAt, w.FeeAmount, w.NetAmount,
                store.Set<UserWalletTransaction>().Where(t => t.WalletId == w.UserWalletId && t.ReferenceId == w.Id && t.Type == "WITHDRAWAL_HOLD").Select(t => (decimal?)t.BalanceAfter).FirstOrDefault(), w.RejectionReason, w.ProofUploadedAt != null, w.ConfirmedAt, "", "")).ToArrayAsync(ct);
        return new(items, page, size, total);
    }
}
