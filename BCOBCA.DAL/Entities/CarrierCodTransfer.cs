namespace BCOBCA.DAL.Entities;

public sealed class CarrierCodCollection
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ShipmentId { get; set; }
    public decimal Amount { get; set; }
    public DateTimeOffset CollectedAt { get; set; }
}

public sealed class CarrierCodTransfer
{
    public bool IsPeriodReceipt { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public string RequestHash { get; set; } = "";
    public string Code { get; set; } = "";
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public decimal Amount { get; set; }
    public string BankBin { get; set; } = "";
    public string BankName { get; set; } = "";
    public string AccountNumber { get; set; } = "";
    public string AccountHolder { get; set; } = "";
    public string QrPayload { get; set; } = "";
    public string Status { get; set; } = "PENDING";
    public string Note { get; set; } = "";
    public string BankReference { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReceivedAt { get; set; }
    public Guid CreatedBy { get; set; }
    public Guid Revision { get; set; } = Guid.NewGuid();
}
public sealed class CarrierCodLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TransferId { get; set; }
    public Guid ShipmentId { get; set; }
    public decimal Amount { get; set; }
}
public sealed class CarrierCodEvidence
{
    public Guid Id { get; set; }
    public Guid TransferId { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public byte[] Content { get; set; } = [];
    public string Sha256 { get; set; } = "";
    public Guid UploadedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
public sealed class CarrierCodEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TransferId { get; set; }
    public Guid ActorAccountId { get; set; }
    public string Action { get; set; } = "";
    public string Reason { get; set; } = "";
    public Guid? EvidenceId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
