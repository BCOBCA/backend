namespace BCOBCA.BLL.DTOs;

public sealed record UserWalletDto(decimal AvailableBalance, decimal PendingBalance, decimal DebtBalance, string Currency);
public sealed record AffiliateWalletTransferRequest(decimal Amount);
public sealed record UserWalletHistoryDto(Guid Id, string Type, string Direction, decimal Amount, string Status, DateTimeOffset CreatedAt, string ReferenceCode, decimal? FeeAmount = null, decimal? NetAmount = null, string BankName = "", string AccountNumber = "", string RejectionReason = "");
