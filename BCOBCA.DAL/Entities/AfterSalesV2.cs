namespace BCOBCA.DAL.Entities;

public sealed class AfterSalesAttachment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UploaderAccountId { get; set; }
    public string Url { get; set; } = "";
    public string MediaType { get; set; } = "";
    public string FileName { get; set; } = "";
    public long SizeBytes { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ReturnShipment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RefundId { get; set; }
    public int AttemptNumber { get; set; } = 1;
    public Guid StoreId { get; set; }
    public Guid RequestedByAccountId { get; set; }
    public string ClientReference { get; set; } = "";
    public string Carrier { get; set; } = "GHN";
    public int GhnShopId { get; set; }
    public string RequestJson { get; set; } = "{}";
    public string TrackingCode { get; set; } = "";
    public string Status { get; set; } = "PENDING";
    public int CreationAttempts { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public DateTimeOffset? ProviderUpdatedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DeliveredAt { get; set; }
    public string FailureReason { get; set; } = "";
}
