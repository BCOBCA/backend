using BCOBCA.BLL.Common;
namespace BCOBCA.BLL.DTOs;

public sealed record ReferralManagementQuery(int Page = 1, int PageSize = 20, string? Search = null, string? Status = null, string PeriodType = "MONTHLY_TOP", string? Month = null, bool TopOnly = false, int? Rank = null, DateTimeOffset? From = null, DateTimeOffset? To = null);
public sealed record ReferralMetricDto(string Key, string Label, int Value, decimal? ChangePercent);
public sealed record ReferralMonthCountDto(int Month, int Total, int Qualified);
public sealed record ReferralActivityDto(Guid Id, string Type, string Title, string Description, DateTimeOffset CreatedAt);
public sealed record ReferralOverviewDto(int Year, string ScopeLabel, IReadOnlyList<ReferralMetricDto> Metrics, IReadOnlyList<ReferralMonthCountDto> Months, ReferralPolicyDto? ActiveMonthly, ReferralPolicyDto? ActiveAnnual, IReadOnlyList<ReferralPolicyDto> Scheduled, DateTimeOffset NextMonthlyClose, DateTimeOffset NextAnnualClose, IReadOnlyList<ReferralActivityDto> Activities);
public sealed record ReferralManagementEntryDto(Guid UserId, string DisplayName, string FullName, string AccountCode, string AvatarUrl, string ReferralCode, int? Position, int TotalReferrals, int SuccessfulReferrals, int PendingReferrals, int Rank, string RankName, string RankIcon, string RankColor, string? NextRankName, int ReferralsToNextRank, decimal ProgressPercent, IReadOnlyList<ReferralRewardDto> Rewards, decimal TotalRewardValue, int? PolicyVersion, string PeriodType = "MONTHLY_TOP");
public sealed record ReferralGrantSummaryDto(int Eligible, int Issued, int Pending, int Failed, decimal TotalValue);
public sealed record ReferralManagementGrantsDto(IReadOnlyList<ReferralGrantDto> Items, int Page, int PageSize, int TotalItems, ReferralGrantSummaryDto Summary) { public int TotalPages => (int)Math.Ceiling((decimal)TotalItems / PageSize); }
public sealed record ReferralManagementUserDto(Guid Id, string AccountCode, string FullName, string Email, string Phone, string AvatarUrl, string ReferralCode, DateTimeOffset CreatedAt, short Status);
public sealed record ReferralReferrerStatsDto(int Total, int Qualified, int Pending, int Invalid, int MonthQualified, int YearQualified);
public sealed record ReferralReferrerDetailDto(ReferralManagementUserDto User, ReferralReferrerStatsDto Stats, int? MonthlyPosition, int? AnnualPosition, int Rank, string RankName, IReadOnlyList<string> Warnings);
public sealed record ReferralInvitedUserDto(Guid Id, Guid UserId, string DisplayName, string AccountCode, DateTimeOffset RegisteredAt, string? FirstOrderCode, string? FirstOrderStatus, string? DeviceId, string? IpAddress, string EligibilityStatus, DateTimeOffset? QualifiedAt, string? Reason, string? ReferralStatus = null);
public sealed record ReferralRegistrationDto(DateTimeOffset RegisteredAt, string? DeviceId, string? IpAddress, string? Platform, string? Os, bool CanViewSensitiveEvidence);
public sealed record ReferralOrderEvidenceDto(Guid Id, string Code, string Status, string PaymentStatus, decimal TotalAmount, DateTimeOffset CreatedAt, DateTimeOffset? CompletedAt, DateTimeOffset? CancelledAt, DateTimeOffset? DeliveredAt = null, DateTimeOffset? ProtectionEndsAt = null);
public sealed record ReferralTimelineDto(string Type, string Title, DateTimeOffset CreatedAt, string? Description);
public sealed record ReferralManagementDetailDto(ReferralInvitedUserDto Referral, ReferralManagementUserDto Referrer, ReferralManagementUserDto User, ReferralRegistrationDto Registration, ReferralOrderEvidenceDto? FirstOrder, IReadOnlyList<ReferralTimelineDto> Timeline, IReadOnlyList<string> Warnings, string? Reason);
