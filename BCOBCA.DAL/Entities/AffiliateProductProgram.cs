namespace BCOBCA.DAL.Entities;

public sealed class AffiliateSelection
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AffiliateProfileId { get; set; }
    public Guid ProductId { get; set; }
    public DateTimeOffset AddedAt { get; set; }
    public DateTimeOffset? RemovedAt { get; set; }
}

public sealed class AffiliateTrackingSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TokenHash { get; set; } = "";
    public Guid? UserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}

public sealed class AffiliateSponsorship
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Status { get; set; } = "DRAFT";
    public string Scope { get; set; } = "ALL";
    public decimal Rate { get; set; }
    public decimal Budget { get; set; }
    public decimal CommittedAmount { get; set; }
    public decimal SettledAmount { get; set; }
    public decimal ReleasedAmount { get; set; }
    public decimal? PerOrderCap { get; set; }
    public int Priority { get; set; }
    public int Revision { get; set; } = 1;
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public uint Version { get; set; }
}

public sealed class AffiliateSponsorshipTarget
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SponsorshipId { get; set; }
    public Guid? ProductId { get; set; }
    public Guid? StoreId { get; set; }
    public Guid? CategoryId { get; set; }
}

// Append-only budget movements. Current counters are a transactional concurrency guard.
public sealed class AffiliateBudgetEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SponsorshipId { get; set; }
    public Guid OrderItemId { get; set; }
    public string Type { get; set; } = "";
    public string Reference { get; set; } = "";
    public decimal Amount { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
