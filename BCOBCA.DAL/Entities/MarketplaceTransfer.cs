namespace BCOBCA.DAL.Entities;

public sealed class MarketplaceTransfer
{
    public Guid Id { get; set; }
    public string SubjectType { get; set; } = "";
    public Guid SubjectId { get; set; }
    public Guid OwnerAccountId { get; set; }
    public Guid? StoreId { get; set; }
    public Guid? BankAccountId { get; set; }
    public string BankName { get; set; } = "";
    public string MaskedAccountNumber { get; set; } = "";
    public string BankSnapshotEncrypted { get; set; } = "";
    public decimal Amount { get; set; }
    public decimal ExpectedCashAmount { get; set; }
    public decimal? ActualCashAmount { get; set; }
    public decimal? RoundingDifference { get; set; }
    public string Status { get; set; } = "PROCESSING";
    public string BankReference { get; set; } = "";
    public DateTimeOffset? ExecutedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CheckedAt { get; set; }
    public Guid PreparedByAccountId { get; set; }
    public Guid? CheckedByAccountId { get; set; }
    public Guid? ProofId { get; set; }
    public string Reason { get; set; } = "";
    public string RequestHash { get; set; } = "";
    public string OutcomeHash { get; set; } = "";
    public Guid Revision { get; set; } = Guid.NewGuid();
    public uint Version { get; set; }
}
