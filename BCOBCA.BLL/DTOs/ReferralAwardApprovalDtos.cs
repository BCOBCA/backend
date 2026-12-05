namespace BCOBCA.BLL.DTOs;

public sealed record ReferralAwardApprovalRequest(Guid PeriodId, int ExpectedRevision, int ExpectedGrantCount, decimal ExpectedTotalValue);
public sealed record ReferralAwardPeriodDto(Guid Id, string Month, string PeriodType, string Status, int Revision, int? PolicyVersion);
public sealed record ReferralAwardPreviewDto(Guid PeriodId, string Month, string PeriodType, int Revision, string Status, int GrantCount, int RecipientCount, decimal TotalValue, int ApprovedGrantCount, int AwaitingApprovalCount, IReadOnlyList<ReferralGrantDto> Grants);
