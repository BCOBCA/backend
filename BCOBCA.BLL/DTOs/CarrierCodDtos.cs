namespace BCOBCA.BLL.DTOs;

public sealed record CarrierBankDto(string BankBin,string BankName,string AccountNumber,string AccountHolder,Guid Revision);
public sealed record CarrierBankInput(string BankBin,string BankName,string AccountNumber,string AccountHolder,Guid ExpectedRevision);
public sealed record CarrierCodCreate(Guid Id,DateOnly From,DateOnly To,decimal Amount,CarrierAllocation[] Allocations,string Note,Guid BankRevision);
public sealed record CarrierCodConfirm(decimal Amount,string BankReference,DateTimeOffset ReceivedAt,bool BankCreditVerified,string Reason,Guid ExpectedRevision);
public sealed record CarrierCodCancel(string Reason,Guid ExpectedRevision);
public sealed record CarrierCodEvidenceInput(Guid Id,string FileName,string ContentType,byte[] Content,string Reason,Guid ExpectedRevision);
public sealed record CarrierCodHistory(Guid Id,string Action,string Reason,Guid ActorAccountId,string ActorName,DateTimeOffset CreatedAt,Guid? EvidenceId);
public sealed record CarrierCodProof(Guid Id,string FileName,string ContentType,string Sha256,Guid UploadedBy,DateTimeOffset CreatedAt);
public sealed record CarrierCodDetail(Guid Id,string Code,DateOnly From,DateOnly To,decimal Amount,string Status,string Note,CarrierBankDto Bank,string QrPayload,string BankReference,DateTimeOffset CreatedAt,DateTimeOffset? ReceivedAt,Guid Revision,CarrierBatchLineDto[] Lines,CarrierCodProof[] Evidence,CarrierCodHistory[] History);
public sealed record CarrierPeriodDto(decimal OpeningCod,decimal CollectedCod,decimal ReceivedCod,decimal LegacyCodOffset,decimal ClosingCod,decimal OpeningFees,decimal ChargedFees,decimal PaidFees,decimal LegacyFeeOffset,decimal ClosingFees);
public sealed record CloseCarrierMonthInput(DateOnly Month,DateOnly? ExpectedClosedMonth,decimal ExpectedCodBalance,decimal ExpectedFeeBalance);
public sealed record CarrierClosingDto(DateOnly Month,decimal CodBalance,decimal FeeBalance,DateTimeOffset ClosedAt);
public sealed record CarrierMonthlyPositionDto(DateOnly CurrentMonth,DateOnly? ClosedMonth,DateOnly? NextCloseMonth,
    decimal SnapshotCod,decimal SnapshotFees,decimal SettledCod,decimal SettledFees,
    decimal ClosedCod,decimal ClosedFees,decimal PendingCod,decimal PendingFees,
    decimal CurrentCod,decimal CurrentFees,decimal TotalCod,decimal TotalFees,
    decimal NextSnapshotCod,decimal NextSnapshotFees,decimal CarryCod,decimal CarryFees,CarrierClosingDto[] Closings);
public sealed record CarrierPeriodReceiptInput(Guid Id,DateOnly From,DateOnly To,decimal Amount,string BankReference,DateTimeOffset ReceivedAt,bool BankCreditVerified,string Note);
public sealed record CarrierPeriodFeeInput(Guid Id,DateOnly From,DateOnly To,decimal Amount,string BankReference,DateTimeOffset PaidAt,CarrierPaymentProof Evidence,string Reason,bool BankPaymentVerified);
public sealed record CarrierCodReceiptInput(Guid Id,DateOnly From,DateOnly To,decimal Amount,CarrierAllocation[] Allocations,string BankReference,DateTimeOffset ReceivedAt,bool BankCreditVerified,string Note);
public sealed record CarrierPaymentProof(string FileName,string ContentType,byte[] Content);
public sealed record CarrierFeeAllocation(Guid ChargeId,decimal Amount);
public sealed record CarrierFeePaymentInput(Guid Id,DateOnly From,DateOnly To,decimal Amount,string BankReference,DateTimeOffset PaidAt,CarrierFeeAllocation[] Allocations,CarrierPaymentProof Evidence,string Reason,bool BankPaymentVerified);
public sealed record CarrierFeeLine(Guid ChargeId,string TrackingCode,string Kind,decimal Amount);
public sealed record CarrierFeePaymentDetail(Guid Id,DateOnly From,DateOnly To,decimal Amount,string BankReference,DateTimeOffset PaidAt,string Reason,string FileName,Guid ActorAccountId,string ActorName,DateTimeOffset CreatedAt,CarrierFeeLine[] Lines);
