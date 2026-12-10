namespace BCOBCA.DAL.Entities;

// Operational GHN statement, independent of general accounting period locks.
public sealed class CarrierMonthlyClosing
{
    public DateOnly Month { get; set; }
    public decimal CodBalance { get; set; }
    public decimal FeeBalance { get; set; }
    public DateTimeOffset ClosedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid ClosedByAccountId { get; set; }
}
