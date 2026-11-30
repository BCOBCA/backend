namespace BCOBCA.DAL.Entities;

public sealed class CarrierCompensation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ShipmentId { get; set; }
    public string Reference { get; set; } = "";
    public decimal ClaimedAmount { get; set; }
    public decimal? ApprovedAmount { get; set; }
    public string Status { get; set; } = "OPEN";
    public string Reason { get; set; } = "";
    public string Resolution { get; set; } = "";
    public string BankReference { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ResolvedAt { get; set; }
    public DateTimeOffset? ReceivedAt { get; set; }
    public decimal? ReceivedCashAmount { get; set; }
    public decimal? RoundingDifference { get; set; }
    public Guid ActorAccountId { get; set; }
    public uint Version { get; set; }
}
