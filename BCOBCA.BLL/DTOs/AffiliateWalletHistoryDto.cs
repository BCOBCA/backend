namespace BCOBCA.BLL.DTOs;

public sealed record AffiliateWalletHistoryDto(Guid Id, string Type, decimal Amount, string Status, DateTimeOffset CreatedAt, string ReferenceCode, string ProductName, decimal ReversedAmount = 0, decimal RecoveryAmount = 0);
