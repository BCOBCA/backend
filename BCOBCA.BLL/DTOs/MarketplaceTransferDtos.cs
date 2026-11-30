namespace BCOBCA.BLL.DTOs;

public sealed record StartTransferInput(Guid Id,string SubjectType,Guid SubjectId,Guid? BankAccountId,decimal ExpectedAmount,Guid ExpectedBankRevision,string Reason);
public sealed record TransferOutcomeInput(string Status,decimal Amount,string BankReference,DateTimeOffset? ExecutedAt,bool BankResultVerified,FinancialProofInput? Evidence,string Reason,Guid ExpectedRevision,decimal? CashAmount=null,bool RestockReturnedItems=false);
public sealed record MarketplaceTransferView(Guid Id,string SubjectType,Guid SubjectId,Guid OwnerAccountId,Guid? BankAccountId,string BankName,string MaskedAccountNumber,decimal Amount,string Status,string BankReference,DateTimeOffset? ExecutedAt,DateTimeOffset CreatedAt,DateTimeOffset? CheckedAt,Guid PreparedByAccountId,Guid? CheckedByAccountId,Guid? ProofId,string Reason,Guid Revision,decimal ExpectedCashAmount,decimal? ActualCashAmount,decimal? RoundingDifference);
public sealed record TransferContext(Guid OwnerAccountId,Guid? StoreId,string Purpose,decimal BookAmount,decimal ExpectedCashAmount,string Status);
public sealed record NonCashRefundInput(string Reason,bool RestockReturnedItems=false);
