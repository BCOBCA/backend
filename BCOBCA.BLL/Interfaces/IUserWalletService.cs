using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;

namespace BCOBCA.BLL.Interfaces;

public interface IUserWalletService
{
    Task<UserWalletDto> GetAsync(Guid userId, CancellationToken ct);
    Task<PageResult<UserWalletHistoryDto>> HistoryAsync(Guid userId, CatalogQuery query, CancellationToken ct, string period = "all", string direction = "all");
    Task<Guid> TransferAffiliateAsync(Guid userId, string idempotencyKey, AffiliateWalletTransferRequest input, CancellationToken ct);
    Task<Guid> WithdrawAsync(Guid userId, string idempotencyKey, WithdrawalRequest input, CancellationToken ct);
    Task<PageResult<WithdrawalDto>> WithdrawalsAsync(Guid userId, CatalogQuery query, CancellationToken ct, string period = "all");
    Task<PageResult<WalletTransactionDto>> TransactionsAsync(Guid userId, CatalogQuery query, CancellationToken ct, string period = "all", string transactionType = "all");
}
