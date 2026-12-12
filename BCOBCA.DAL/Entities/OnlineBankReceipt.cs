namespace BCOBCA.DAL.Entities;

// Immutable bank facts. Allocations and refunds reference this source separately.
public sealed class OnlineBankReceipt
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Provider { get; set; } = "PAYOS";
    public string BankReference { get; set; } = "";
    public Guid PaymentId { get; set; }
    public Guid UserId { get; set; }
    public Guid CheckoutGroupId { get; set; }
    public decimal Amount { get; set; }
    public DateTimeOffset BankOccurredAt { get; set; }
    public DateTimeOffset PostedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string EvidenceJson { get; set; } = "{}";
}
