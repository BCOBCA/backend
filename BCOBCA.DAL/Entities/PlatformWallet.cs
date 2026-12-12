namespace BCOBCA.DAL.Entities;

public sealed class PlatformWallet
{
    public static readonly Guid SingletonId = Guid.Parse("a4dd796f-96f0-45c5-bbbc-df7d7bf578a1");
    public Guid Id { get; set; } = SingletonId;
    public string BankName { get; set; } = "";
    public string AccountNumber { get; set; } = "";
    public string AccountHolder { get; set; } = "";
    public Guid Revision { get; set; } = Guid.NewGuid();
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class PlatformWalletEntry
{
    public Guid? ReversalOfEntryId { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Type { get; set; } = "";
    public string Reference { get; set; } = "";
    public string Description { get; set; } = "";
    public Guid? SourceId { get; set; }
    public decimal CashDelta { get; set; }
    public decimal HeldDelta { get; set; }
    public Guid ActorAccountId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class PlatformWalletRequest
{
    public Guid Id { get; set; }
    public string Kind { get; set; } = "";
    public decimal Amount { get; set; }
    public string Status { get; set; } = "PENDING";
    public string Note { get; set; } = "";
    public string BankName { get; set; } = "";
    public string AccountNumber { get; set; } = "";
    public string AccountHolder { get; set; } = "";
    public string TransferReference { get; set; } = "";
    public Guid ActorAccountId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }
}

public sealed class PlatformVoucherBudget
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid VoucherId { get; set; }
    public decimal InitialAmount { get; set; }
    public decimal UnitAmount { get; set; }
    public int Capacity { get; set; }
    public decimal HeldAmount { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
