using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class FinanceService
{
    public async Task<PageResult<WithdrawalDto>> AdminUserWithdrawalsAsync(Guid actor, CatalogQuery query, CancellationToken ct)
    {
        await RequireAdmin(actor, ct);
        var (page, size) = CatalogService.Paging(query);
        var source = store.Set<AffiliateWithdrawal>().AsNoTracking().Where(w => w.UserWalletId != null);
        var search = WalletHistoryFilters.Search(query.Search);
        if (search != "") source = source.Where(w => w.Id.ToString().Contains(search) || w.BankName.ToLower().Contains(search) || w.TransactionReference.ToLower().Contains(search)
            || (from wallet in store.Set<UserWallet>() join user in store.Set<User>() on wallet.UserId equals user.Id join account in store.Set<Account>() on user.AccountId equals account.Id
                where wallet.Id == w.UserWalletId && (user.Nickname.ToLower().Contains(search) || account.Email.ToLower().Contains(search)) select wallet.Id).Any());
        if (!string.IsNullOrWhiteSpace(query.Status) && query.Status != "all")
        {
            if (query.Status is not ("PENDING" or "APPROVED" or "PAID" or "REJECTED")) throw new BusinessException("Trạng thái rút tiền không hợp lệ.");
            source = source.Where(w => w.Status == query.Status);
        }
        var total = await source.CountAsync(ct);
        var items = await source.OrderByDescending(w => w.RequestedAt).ThenBy(w => w.Id).Skip((page - 1) * size).Take(size)
            .Select(w => new WithdrawalDto(w.Id, w.Amount, w.BankName, w.AccountNumber, w.AccountHolder, w.Status, w.TransactionReference, w.RequestedAt, w.ProcessedAt, w.FeeAmount, w.NetAmount, null, w.RejectionReason, w.ProofUploadedAt != null, w.ConfirmedAt,
                (from wallet in store.Set<UserWallet>() join user in store.Set<User>() on wallet.UserId equals user.Id where wallet.Id == w.UserWalletId select user.Nickname).FirstOrDefault() ?? "",
                (from wallet in store.Set<UserWallet>() join user in store.Set<User>() on wallet.UserId equals user.Id join account in store.Set<Account>() on user.AccountId equals account.Id where wallet.Id == w.UserWalletId select account.Email).FirstOrDefault() ?? "", w.BankConfirmedAt, w.Status == "APPROVED" && w.ConfirmedByAccountId == actor)).ToArrayAsync(ct);
        return new(items, page, size, total);
    }
}
