namespace BCOBCA.DAL.Entities;

public sealed class CarrierFeePayment
{
    public bool IsPeriodPayment { get; set; }
    public Guid Id { get; set; }
    public string RequestHash { get; set; } = "";
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public decimal Amount { get; set; }
    public string BankReference { get; set; } = "";
    public DateTimeOffset PaidAt { get; set; }
    public string Reason { get; set; } = "";
    public string AllocationsJson { get; set; } = "";
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public byte[] Content { get; set; } = [];
    public Guid ActorAccountId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
