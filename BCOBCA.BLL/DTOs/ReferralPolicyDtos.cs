namespace BCOBCA.BLL.DTOs;

public sealed record ReferralPolicyDto(Guid Id, string Name, string PeriodType, int Version, string Status, DateTimeOffset EffectiveFrom, int Revision, ReferralConfigurationDto Configuration, string Announcement, DateTimeOffset CreatedAt);
public sealed record ReferralPoliciesDto(ReferralPolicyDto? ActiveMonthly, ReferralPolicyDto? ActiveAnnual, IReadOnlyList<ReferralPolicyDto> Scheduled, IReadOnlyList<ReferralPolicyDto> History);
public sealed record ReferralPolicyRequest(string PeriodType, string Name, DateTimeOffset EffectiveFrom, ReferralConfigurationDto Configuration, string Announcement, Guid? SourcePolicyId = null, int? ExpectedRevision = null);
public sealed record ReferralPolicyRevisionRequest(int ExpectedRevision);
