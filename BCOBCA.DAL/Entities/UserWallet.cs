namespace BCOBCA.DAL.Entities;

public sealed class UserWallet
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public decimal AvailableBalance { get; set; }
    public string Currency { get; set; } = "VND";
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public uint Version { get; set; }
}
