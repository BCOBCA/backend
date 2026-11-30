namespace BCOBCA.BLL.Interfaces;

public interface IShipmentCancellationService
{
    // Return only after the carrier confirms cancellation; rejection/unknown outcomes must throw.
    Task CancelAsync(int shopId, string trackingCode, CancellationToken ct);
}
