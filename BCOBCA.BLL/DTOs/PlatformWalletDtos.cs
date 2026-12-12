namespace BCOBCA.BLL.DTOs;

public sealed record PlatformWalletCommand(Guid CommandId, string Kind, decimal Amount, string Note);
public sealed record PlatformWalletConfirm(string TransferReference);
public sealed record PlatformWalletCorrection(string Reason);
public sealed record PlatformWalletCashInput(string Kind,string SourceReference,decimal Amount,string BankReference,string EvidenceReference="",string Note="");
public sealed record PlatformWalletBank(string BankName, string AccountNumber, string AccountHolder);
public sealed record PlatformWalletHold(Guid Id, string Kind, string Label, decimal Amount, string Reference);
public sealed record PlatformWalletRow(Guid Id, string Type, string Description, string Reference, decimal Amount, decimal CashDelta, decimal HeldDelta, string Status, DateTimeOffset CreatedAt, decimal? AvailableAfter = null, decimal? HeldAfter = null,bool IsReversed=false,decimal VerifiedRecovery=0);
public sealed record PlatformWalletDay(string Date, decimal Income, decimal Cost);
public sealed record PlatformWalletTotals(decimal Income, decimal Cost, decimal Net, decimal Topups, decimal Withdrawals);
public sealed record PlatformWalletOverview(decimal Available, decimal Held, decimal Total, decimal PendingIncome, DateTimeOffset UpdatedAt,
    PlatformWalletBank Bank, PlatformWalletTotals Period, PlatformWalletDay[] Daily, PlatformWalletHold[] Holds, PlatformWalletRow[] Recent,
    PlatformWalletRequestDto[] Requests, string[] Notices,decimal? CashAvailable=null,PlatformWalletFunding[]? Funding=null);
public sealed record PlatformWalletFunding(Guid Id,string Kind,string Label);
public sealed record PlatformWalletRequestDto(Guid Id, string Kind, decimal Amount, string Status, string Note, PlatformWalletBank Bank, string TransferReference, DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt);
