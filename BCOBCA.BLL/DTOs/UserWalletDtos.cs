namespace BCOBCA.BLL.DTOs;

public sealed record UserWalletDto(decimal AvailableBalance, decimal PendingBalance, decimal DebtBalance, string Currency);
public sealed record AffiliateWalletTransferRequest(decimal Amount);
