using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;

namespace BCOBCA.BLL.Interfaces;

public interface IFinanceService
{
    // Called within the order completion transaction, after its payment changes are saved.
    Task AccrueOrderAsync(Guid orderId, CancellationToken ct);
    Task SettleOrderAffiliateAsync(Guid orderId, CancellationToken ct);
    Task<Guid> WithdrawAsync(Guid userId, string idempotencyKey, WithdrawalRequest input, CancellationToken ct);
    Task<PageResult<WithdrawalDto>> WithdrawalsAsync(Guid userId, CatalogQuery query, CancellationToken ct, string period = "all");
    Task<PageResult<WalletTransactionDto>> TransactionsAsync(Guid userId, CatalogQuery query, CancellationToken ct, string period = "all", string transactionType = "all");
    Task<PageResult<CommissionDto>> CommissionsAsync(Guid userId, CatalogQuery query, CancellationToken ct);
    Task<PageResult<AffiliateWalletHistoryDto>> WalletHistoryAsync(Guid userId, CatalogQuery query, CancellationToken ct, string period = "all", string kind = "all");
    Task<LeaderboardPageDto> LeaderboardAsync(CatalogQuery query, CancellationToken ct, string period = "all", Guid? userId = null);
    Task ApproveCommissionAsync(Guid accountId, Guid id, CancellationToken ct);
    Task SetWithdrawalStatusAsync(Guid accountId, Guid id, WithdrawalStatusRequest input, CancellationToken ct);
    Task<BankDetailsDto> BankDetailsAsync(Guid accountId, Guid id, CancellationToken ct);
    Task<PageResult<WithdrawalDto>> AdminUserWithdrawalsAsync(Guid accountId, CatalogQuery query, CancellationToken ct);
    Task SaveWithdrawalProofAsync(Guid accountId, Guid id, WithdrawalProofRequest input, CancellationToken ct);
    Task<WithdrawalProofDto> WithdrawalProofAsync(Guid accountId, Guid id, CancellationToken ct);
}
