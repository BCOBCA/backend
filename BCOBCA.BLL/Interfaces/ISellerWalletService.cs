using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;

namespace BCOBCA.BLL.Interfaces;

public interface ISellerWalletService
{
    Task<SellerWalletDto> WalletAsync(Guid accountId, Guid storeId, CatalogQuery query, CancellationToken ct);
    Task<PageResult<SellerReturnDto>> ReturnsAsync(Guid accountId, Guid storeId, Guid? orderId, CatalogQuery query, CancellationToken ct);
    Task<ReturnWindowDto> BuyerReturnWindowAsync(Guid userId, Guid orderId, CancellationToken ct);
    Task<ReturnWindowDto> SellerReturnWindowAsync(Guid accountId, Guid storeId, Guid orderId, CancellationToken ct);
}
