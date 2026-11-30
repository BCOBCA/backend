namespace BCOBCA.DAL.Entities;

public sealed class MarketplaceBankAccount
{
    public Guid Id { get; set; }
    public Guid OwnerAccountId { get; set; }
    public Guid? StoreId { get; set; }
    public string Purpose { get; set; } = "";
    public string BankName { get; set; } = "";
    public string MaskedAccountNumber { get; set; } = "";
    public string DetailsEncrypted { get; set; } = "";
    public string RequestHash { get; set; } = "";
    public string Status { get; set; } = "PENDING";
    public string ReviewReason { get; set; } = "";
    public string ReviewHash { get; set; } = "";
    public Guid? VerificationProofId { get; set; }
    public Guid? VerifiedByAccountId { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid Revision { get; set; } = Guid.NewGuid();
    public uint Version { get; set; }
}

public sealed class MarketplaceFinancialProof
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string SubjectType { get; set; } = "";
    public Guid SubjectId { get; set; }
    public Guid OwnerAccountId { get; set; }
    public Guid UploadedByAccountId { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public byte[] Content { get; set; } = [];
    public string Sha256 { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
