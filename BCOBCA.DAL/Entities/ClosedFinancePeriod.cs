namespace BCOBCA.DAL.Entities;

// Vietnam calendar month. Closing is append-only; reopening is not authorized.
public sealed class ClosedFinancePeriod
{
    public DateOnly Month { get; set; }
    public DateTimeOffset ClosedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid ClosedByAccountId { get; set; }
    public string Reference { get; set; } = "";
    public string Reason { get; set; } = "";
}
