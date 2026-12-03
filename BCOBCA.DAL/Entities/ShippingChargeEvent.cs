namespace BCOBCA.DAL.Entities;

// Immutable movements. Amount changes the carrier obligation; allocation columns
// move final liability independently. Their sum must equal Amount for every event.
public sealed class ShippingChargeEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ShippingChargeId { get; set; }
    public Guid? PreviousEventId { get; set; }
    public string Kind { get; set; } = "";
    public string Reference { get; set; } = "";
    public decimal Amount { get; set; }
    public decimal PlatformCost { get; set; }
    public decimal ShopLiability { get; set; }
    public decimal CustomerLiability { get; set; }
    public decimal UnassignedLiability { get; set; }
    public decimal CarrierLiability { get; set; }
    // Planned withholding from the linked refund; recovered only on refund success.
    public decimal CustomerRecoveryAmount { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? ActorAccountId { get; set; }
    public string Cause { get; set; } = "";
    public Guid? CaseId { get; set; }
    public string CaseType { get; set; } = "";
    public string EvidenceReference { get; set; } = "";
    public string DetailsJson { get; set; } = "{}";
}
