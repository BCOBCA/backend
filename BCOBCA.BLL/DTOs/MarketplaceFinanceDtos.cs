using BCOBCA.BLL.Common;

namespace BCOBCA.BLL.DTOs;

public sealed record FinancePeriod(DateOnly From,DateOnly To,int Page = 1,int PageSize = 10,string? Search = null,string? Status = null,Guid? StoreId = null,string? Direction = null,string? TransactionType = null,string? PaymentMethod = null,bool SettledFeesOnly = false,DateTimeOffset? AsOf = null);
public sealed record FinanceCashSummary(decimal Incoming,decimal Outgoing,decimal Net,int Count);
public sealed record CarrierAllocation(Guid ShipmentId,decimal CodAmount);
public sealed record CarrierBatchInput(string Reference,string BankReference,DateTimeOffset OccurredAt,decimal CashReceived,CarrierAllocation[] Allocations,Guid[] ChargeIds,string Note);
public sealed record CarrierBatchDetailDto(CarrierBatchInput Input,string Status,decimal CodAmount,decimal FeeOffset,decimal Difference,CarrierBatchLineDto[] Lines);
public sealed record CarrierBatchLineDto(Guid ShipmentId,string TrackingCode,string OrderCode,decimal CodAmount);
public sealed record ShippingChargeInput(Guid ShipmentId,string Kind,string Payer,decimal EstimatedAmount,decimal? ActualAmount,string Reference,string Reason);
public sealed record ShippingInvoiceAdjustmentInput(Guid CommandId,decimal ActualTotal,DateTimeOffset OccurredAt,string InvoiceReference,string EvidenceReference,string Reason,Guid? PreviousEventId=null);
public sealed record CustomerReturnPolicyEvidence(string Version,string PublicationReference,DateTimeOffset PublishedAt,string DisclosureReference,DateTimeOffset DisclosedAt);
public sealed record ShippingLiabilityInput(Guid CommandId,string Cause,string EvidenceReference,string Reason,string CaseType="",Guid? CaseId=null,CustomerReturnPolicyEvidence? CustomerPolicy=null,Guid? PreviousEventId=null);
public sealed record CloseFinancePeriodInput(DateOnly Month,string Reference,string Reason);
public sealed record ShippingDeductionInput(Guid CommandId,Guid RefundId,decimal Amount,string EvidenceReference,string Reason,Guid? PreviousEventId=null);
public sealed record ClosedFinancePeriodDto(DateOnly Month,DateTimeOffset ClosedAt,Guid ClosedByAccountId,string Reference,string Reason);
public sealed record ShippingCaseOptionDto(Guid Id,string Type,string Description,string Status,string Mode,DateTimeOffset CreatedAt,decimal? RefundAmount=null,decimal? CustomerRefundAmount=null,bool ReturnReceived=false);
public sealed record ShippingWorkflowDto(string OrderCode,string TrackingCode,string ShipmentStatus,string OrderStatus,DateTimeOffset? DeliveredAt,bool CustomerPaymentVerified,bool HasActiveAfterSales);
public sealed record ShippingChargeDetailDto(Guid Id,Guid ShipmentId,Guid OrderId,string Kind,string Reference,DateTimeOffset AsOf,bool ActualConfirmed,
    decimal Amount,decimal EstimatedAmount,decimal PlatformCost,decimal ShopLiability,decimal CustomerLiability,decimal UnassignedLiability,decimal CarrierLiability,
    decimal Paid,decimal Offset,decimal CarrierPayable,decimal CarrierRefundReceivable,decimal ShopRecovered,decimal? ShopDebt,
    decimal CustomerDeductionReserved,decimal CustomerRecovered,decimal CustomerRemaining,decimal CustomerRefundDue,ShippingChargeHistoryDto[] History,ShippingCaseOptionDto[] Cases,
    decimal OriginalCustomerShippingPaid,decimal OriginalShippingRefundReserved,decimal OriginalShippingRefundPaid,ShippingWorkflowDto? Workflow=null);
public sealed record ShippingChargeHistoryDto(Guid Id,Guid? PreviousEventId,string Kind,string Reference,decimal Amount,decimal PlatformCost,
    decimal ShopLiability,decimal CustomerLiability,decimal UnassignedLiability,decimal CarrierLiability,DateTimeOffset OccurredAt,DateTimeOffset CreatedAt,
    Guid? ActorAccountId,string Cause,string CaseType,Guid? CaseId,string EvidenceReference,string DetailsJson,decimal CustomerRecoveryAmount=0);
public sealed record ChargePaymentInput(decimal Amount,string Reference,string Reason);
public sealed record CarrierClaimInput(Guid ShipmentId,string Reference,decimal Amount,string Reason);
public sealed record CarrierClaimDecision(string Status,decimal Amount,string Reason,string BankReference = "",DateTimeOffset? ReceivedAt=null,FinancialProofInput? Evidence=null,bool BankResultVerified=false,decimal? CashAmount=null);
public sealed record FundingReviewLine(Guid OrderItemId,decimal Subsidy);
public sealed record FundingReviewInput(FundingReviewLine[] Items,string Reference,string Reason,decimal? OriginalFeeRate = null);
public sealed record FundingReviewItem(Guid OrderItemId,string ProductName,decimal DiscountAmount,decimal Subsidy);
public sealed record FundingReviewDto(bool Required,FundingReviewItem[] Items,decimal? OriginalFeeRate,string ReviewCode="NONE",bool CanReviewFunding=false);
public sealed record ShopWithdrawalInput(decimal Amount,string BankName,string AccountNumber,string AccountHolder,Guid ExpectedConfigurationRevision);
public sealed record ShopWithdrawalDecision(string Status,string Reason,string TransferReference = "",DateTimeOffset? ExecutedAt = null,decimal? ActualCashAmount = null);
public sealed record ShopWithdrawalDto(Guid Id,Guid StoreId,string StoreName,decimal Amount,string BankName,string MaskedAccountNumber,string Status,string TransferReference,string Reason,DateTimeOffset CreatedAt,DateTimeOffset? ReviewedAt,DateTimeOffset? CompletedAt,decimal? ActualCashAmount=null,decimal? RoundingDifference=null,string TransferStatus="",decimal ShippingDeductionAmount=0,decimal? CustomerRefundAmount=null,decimal ShippingRefundAmount=0);
public sealed record FinanceSettingsDto(int ProtectionDays,int ShopResponseHours,decimal MinimumWithdrawal,decimal MaximumWithdrawal,Guid Revision,bool SponsorStandardShipping);
public sealed record FinanceSettingsInput(int ShopResponseHours,decimal MinimumWithdrawal,decimal MaximumWithdrawal,Guid ExpectedRevision,bool SponsorStandardShipping = false);
public sealed record FinanceDayDto(string Date,decimal CustomerPaid,decimal CashReceived,decimal ShopPaid,decimal ShippingPaid,decimal Refunded,decimal CashOutgoing = 0,decimal AffiliatePaid = 0);
public sealed record FinanceRecordDto
{
    public string CustomerName { get; init; } = "";
    public decimal RefundedAmount { get; init; }
    public string PaymentStatus { get; init; } = "";
    public Guid Id { get; init; }
    public string Type { get; init; } = "";
    public string Code { get; init; } = "";
    public Guid? OrderId { get; init; }
    public Guid? StoreId { get; init; }
    public string StoreName { get; init; } = "";
    public decimal Amount { get; init; }
    public decimal FeeAmount { get; init; }
    public decimal SecondaryAmount { get; init; }
    public string Status { get; init; } = "";
    public string Reference { get; init; } = "";
    public string Reason { get; init; } = "";
    public string Direction { get; init; } = "";
    public string PaymentMethod { get; init; } = "";
    public string Category { get; init; } = "";
    public DateTimeOffset CreatedAt { get; init; }
}
public sealed record FinanceOverviewDto(string From,string To,DateTimeOffset AsOf,Dictionary<string,decimal> Period,Dictionary<string,decimal> Balances,FinanceDayDto[] Daily,FinanceRecordDto[] Recent,string[] Notices);
public sealed record FinanceShopBalanceDto
{
    public Guid StoreId { get; init; }
    public string StoreName { get; init; } = "";
    public decimal Available { get; init; }
    public decimal Pending { get; init; }
    public decimal Disputed { get; init; }
    public decimal Reserved { get; init; }
    public decimal Paid { get; init; }
    public decimal Debt { get; init; }
}
public sealed record ReturnLineInput(Guid OrderItemId,int Quantity);
public sealed record ReturnableItemDto(Guid Id,string ProductName,string SKU,string? VariantName,int Quantity,int ReturnableQuantity,decimal OriginalPaidAmount);
public sealed record ReturnCaseInput(string Reason,string Mode,ReturnLineInput[] Items,string[] Evidence,string ReasonCode="OTHER");
public sealed record ShippingConclusionInput(string Cause,string EvidenceReference,CustomerReturnPolicyEvidence? CustomerPolicy=null);
public sealed record ShippingConclusionDto(Guid Id,string Cause,string EvidenceReference,DateTimeOffset ConcludedAt);
public sealed record ShippingAutomationWork(Guid SourceId,Guid? ChargeId);
public sealed record ShopReturnDecision(string Decision,string Reason,string[] Evidence,ShippingConclusionInput? ShippingConclusion=null);
public sealed record ReturnShipmentInput(string Carrier,string TrackingCode,string Reason);
public sealed record ReturnInspectionInput(string Decision,string Reason,string[]? Evidence=null);
public sealed record ComplaintInput(Guid? RefundId,string Subject,string[] Evidence);
public sealed record ComplaintDecision(string Status,string Reason,string? Outcome=null,ReturnCaseInput? Refund=null,ShippingConclusionInput? ShippingConclusion=null);
public sealed record AfterSalesMessageInput(string Reason,string[] Evidence);
public sealed record ComplaintDetailDto(ComplaintDto Complaint,string[] Evidence,CaseEventDto[] History);
public sealed record ReturnCaseLineDto(Guid OrderItemId,string ProductName,string SKU,int Quantity,decimal Amount);
public sealed record CaseEventDto(Guid Id,string Action,string Reason,DateTimeOffset CreatedAt,Guid? ActorAccountId=null,string ActorName="",string[]? Evidence=null);
public sealed record ReturnCaseDto(Guid Id,Guid OrderId,string OrderCode,string Mode,string Status,string ReturnStage,decimal Amount,string Reason,string[] Evidence,DateTimeOffset CreatedAt,DateTimeOffset? ResponseDueAt,string ShopResponse,string ReturnCarrier,string ReturnTrackingCode,DateTimeOffset? ReturnReceivedAt,ReturnCaseLineDto[] Items,CaseEventDto[] History,decimal? ActualCashAmount=null,decimal? RoundingDifference=null,string TransferStatus="",decimal ShippingDeductionAmount=0,decimal? CustomerRefundAmount=null,decimal ShippingRefundAmount=0,bool RestockReturnedItems=false,ReturnShipmentHistoryDto[]? Shipments=null,OnlinePaymentSourceDto? BankReceipt=null);
public sealed record ComplaintDto(Guid Id,Guid OrderId,Guid? RefundId,string Subject,string Status,string Resolution,DateTimeOffset CreatedAt,DateTimeOffset? ResolvedAt,string InitiatorSide="BUYER");

public sealed record ReturnShipmentHistoryDto(Guid Id,int AttemptNumber,string Carrier,string TrackingCode,string Status,string FailureReason,DateTimeOffset CreatedAt,DateTimeOffset? DeliveredAt);

public sealed record OnlinePaymentSourceDto(string Provider,string BankReference,decimal Amount,DateTimeOffset BankOccurredAt,DateTimeOffset PostedAt);
