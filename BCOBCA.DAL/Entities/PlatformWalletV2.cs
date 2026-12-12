namespace BCOBCA.DAL.Entities;

public sealed class PlatformWalletReserve
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Kind { get; set; } = "";
    public Guid SourceId { get; set; }
    public decimal HeldAmount { get; set; }
    public bool IsFunded { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class PlatformWalletCashReceipt
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Kind { get; set; } = "";
    public string SourceReference { get; set; } = "";
    public decimal Amount { get; set; }
    public string BankReference { get; set; } = "";
    public Guid ActorAccountId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
