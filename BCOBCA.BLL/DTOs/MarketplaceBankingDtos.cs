namespace BCOBCA.BLL.DTOs;

public sealed record MarketplaceBankInput(Guid Id,string Purpose,Guid? StoreId,BankDetailsDto Details,string Reason);
public sealed record FinancialProofInput(string FileName,string ContentType,byte[] Content);
public sealed record BankVerificationInput(string Status,string Reason,bool BankOwnershipVerified,FinancialProofInput? Evidence,Guid ExpectedRevision);
public sealed record MarketplaceBankView(Guid Id,Guid OwnerAccountId,Guid? StoreId,string Purpose,string BankName,string MaskedAccountNumber,string Status,string ReviewReason,DateTimeOffset CreatedAt,DateTimeOffset? VerifiedAt,Guid Revision,Guid? VerificationProofId,Guid? VerifiedByAccountId);
public sealed record FinancialProofFile(string FileName,string ContentType,byte[] Content);
public sealed record FinancialActionHistory(Guid Id,Guid? ActorAccountId,string ActorName,string Action,string Reason,DateTimeOffset CreatedAt);
