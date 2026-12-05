namespace BCOBCA.DAL.Entities;

public sealed class ReferralPeriod
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Month { get; set; } = "";
    public string PeriodType { get; set; } = "LEGACY_MONTHLY";
    public Guid? ParentAnnualId { get; set; }
    public Guid? PolicyId { get; set; }
    public int? PolicyVersion { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    public string Status { get; set; } = "DRAFT";
    public string ConfigurationJson { get; set; } = "{}";
    public string VoucherSnapshotsJson { get; set; } = "{}";
    public int Revision { get; set; } = 1;
    public DateTimeOffset? PublishedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ReferralParticipant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PeriodId { get; set; }
    public Guid UserId { get; set; }
    public DateTimeOffset JoinedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ReferralResult
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PeriodId { get; set; }
    public Guid UserId { get; set; }
    public int SuccessfulReferrals { get; set; }
    public int Position { get; set; }
    public DateTimeOffset AchievedAt { get; set; }
    public string SnapshotJson { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ReferralRewardGrant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PeriodId { get; set; }
    public Guid UserId { get; set; }
    public Guid ResultId { get; set; }
    public Guid VoucherTemplateId { get; set; }
    public string Type { get; set; } = "";
    public string RewardJson { get; set; } = "{}";
    public string VoucherSnapshotJson { get; set; } = "{}";
    public string Status { get; set; } = "PENDING";
    public int Attempts { get; set; }
    public string? Error { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? IssuedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
}

public sealed class ReferralPolicy
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string PeriodType { get; set; } = "";
    public int Version { get; set; }
    public string Status { get; set; } = "DRAFT";
    public DateTimeOffset EffectiveFrom { get; set; }
    public int Revision { get; set; } = 1;
    public string ConfigurationJson { get; set; } = "{}";
    public string VoucherSnapshotsJson { get; set; } = "{}";
    public string Announcement { get; set; } = "";
    public Guid? CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? PublishedAt { get; set; }
    public DateTimeOffset? ActivatedAt { get; set; }
}
