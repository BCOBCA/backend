namespace BCOBCA.BLL.DTOs;

public sealed record ReferralRewardDto(Guid VoucherId, string? Name, decimal Value, int Quantity, int ValidDays, int MinSuccessfulReferrals, decimal MinOrderAmount = 0, string? DiscountType = null, decimal DiscountValue = 0, decimal? MaxDiscount = null, int MinLevel = 1);
public sealed record ReferralRankDto(int Rank, string Name, int MinSuccessfulReferrals, string Icon, string Color, ReferralRewardDto? Reward);
public sealed record ReferralTopRewardDto(Guid Id, string Name, int FromPosition, int ToPosition, int MinSuccessfulReferrals, ReferralRewardDto Reward);
public sealed record ReferralConfigurationDto(decimal MinOrderAmount, decimal Budget, int MaximumParticipants, IReadOnlyList<ReferralRankDto> Ranks, IReadOnlyList<ReferralTopRewardDto> TopRewards);
public sealed record ReferralConfigurationRequest(int ExpectedRevision, decimal MinOrderAmount, decimal Budget, int MaximumParticipants, IReadOnlyList<ReferralRankDto> Ranks, IReadOnlyList<ReferralTopRewardDto> TopRewards);
public sealed record CreateReferralPeriodRequest(string Month);
public sealed record ReferralParticipationRequest(string? Month);
public sealed record ReferralReviewRequest(string Status, string Reason);
public sealed record ReferralProgramDto(Guid? Id, string Month, string Status, DateTimeOffset StartsAt, DateTimeOffset EndsAt, decimal MinOrderAmount, decimal Budget, int MaximumParticipants, int ParticipantCount, IReadOnlyList<ReferralRankDto> Ranks, IReadOnlyList<ReferralTopRewardDto> TopRewards, DateTimeOffset? PublishedAt, int Revision = 0);
public sealed record ReferralEntryDto(Guid UserId, string DisplayName, string AvatarUrl, int Position, int SuccessfulReferrals, int Rank, string RankName, string RankIcon, string RankColor, ReferralRewardDto? TopReward, ReferralRewardDto? RankReward = null);
public sealed record ReferralLeaderboardDto(IReadOnlyList<ReferralEntryDto> Items, int Page, int PageSize, int TotalItems, string Month, ReferralEntryDto? MyEntry)
{
    public int TotalPages => (int)Math.Ceiling((decimal)TotalItems / PageSize);
}
public sealed record ReferralMeDto(string Month, string Status, int SuccessfulReferrals, int PendingReferrals, int? Position, int Rank, string RankName, string RankIcon, string RankColor, string? NextRank, int? NextRankMinReferrals, int ReferralsToNextRank, ReferralRewardDto? RankReward, ReferralRewardDto? TopReward, decimal TotalRewardValue, bool IsParticipating);
public sealed record ReferralHistoryDto(Guid Id, string DisplayName, string Status, DateTimeOffset CreatedAt, DateTimeOffset? QualifiedAt, string? Month, string Reason);
public sealed record ReferralGrantDto(Guid Id, string Month, string Type, string Status, string Name, decimal Value, int Quantity, DateTimeOffset? ExpiresAt, Guid VoucherId, Guid UserId, string? Error, int Attempts, string DisplayName = "", int? Rank = null, int? Position = null, int? SuccessfulReferrals = null, IReadOnlyList<ReferralVoucherUnitDto>? Vouchers = null);
public sealed record ReferralVoucherUnitDto(Guid Id, string Code, string Status, DateTimeOffset ExpiresAt, DateTimeOffset? UsedAt, decimal Value, string DiscountType, decimal DiscountValue, decimal? MaxDiscount, decimal MinOrderAmount);
public sealed record ReferralRewardMonthDto(string Month, string Status, int Rank, string RankName, string RankIcon, string RankColor, int Position, int SuccessfulReferrals, ReferralRewardDto? RankReward, ReferralRewardDto? TopReward, decimal TotalValue, IReadOnlyList<ReferralGrantDto> Grants);
public sealed record ReferralHistorySummaryDto(int Total, int Pending, int Qualified, int Invalid, int Held);
