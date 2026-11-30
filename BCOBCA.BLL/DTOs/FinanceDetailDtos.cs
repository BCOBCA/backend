namespace BCOBCA.BLL.DTOs;

public sealed record FinanceSettlementDetail(FinanceRecordDto Record,string PaymentMethod,string PaymentStatus,decimal OriginalGross,decimal RefundedGross,decimal ShopCharges,decimal NetAfterCharges,DateTimeOffset? DeliveredAt,DateTimeOffset? ProtectionExpiresAt,DateTimeOffset? SettledAt,CaseEventDto[] History);
public sealed record FinanceExecutionSummary(decimal Pending,decimal Approved,decimal Paid,decimal Processing,decimal Failed,int FailedCount);
