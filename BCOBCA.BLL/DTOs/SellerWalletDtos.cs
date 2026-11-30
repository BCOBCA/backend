namespace BCOBCA.BLL.DTOs;

public sealed record ReturnWindowDto(Guid OrderId, DateTimeOffset? DeliveredAt, DateTimeOffset? ReturnDeadline,
    bool CanRequestReturn, bool HasReturnRequest, DateTimeOffset ServerTime, int HoldDays = 7);
public sealed record SellerWalletRow(Guid Id, Guid OrderId, string OrderCode, decimal GrossAmount, decimal FeeAmount, decimal NetAmount,
    string Status, DateTimeOffset? DeliveredAt, DateTimeOffset? AvailableAt, bool HasActiveReturn, DateTimeOffset CreatedAt);
public sealed record SellerWalletSummary(decimal AvailableBalance, decimal PendingBalance, decimal DebtBalance, decimal OffsetAmount,
    DateTimeOffset ServerTime, int HoldDays = 7,decimal ReservedBalance = 0,decimal DisputedBalance = 0,decimal PaidTotal = 0,decimal WaitingFundsBalance = 0,decimal WithdrawalShortfall = 0);
public sealed record SellerWalletDto(SellerWalletSummary Summary, BCOBCA.BLL.Common.PageResult<SellerWalletRow> Entries);
public sealed record SellerReturnDto(Guid Id, Guid OrderId, string OrderCode, decimal Amount, string Reason, string Status,
    DateTimeOffset CreatedAt, DateTimeOffset? DeliveredAt, DateTimeOffset? ReturnDeadline, DateTimeOffset? CompletedAt);
