using System.ComponentModel.DataAnnotations;
using BCOBCA.BLL.Common;

namespace BCOBCA.BLL.DTOs;

public sealed record VoucherOffersQuery([Range(1, 100000)] int Page = 1, [Range(1, 12)] int PageSize = 4);
public sealed record VoucherProductsQuery([Range(1, 100000)] int Page = 1, [Range(1, 50)] int PageSize = 20);
public sealed record VoucherOfferProductDto(Guid Id, string Name, string ImageUrl, Guid VariantId,
    decimal Price, decimal OriginalPrice, decimal? PriceAfterVoucher, decimal MissingAmount);
public sealed record ShopProductVoucherDto(VoucherDto Voucher, string StoreSlug, string StoreLogoUrl,
    int ProductCount, IReadOnlyList<VoucherOfferProductDto> Products);
public sealed record VoucherProductsDto(VoucherDto Voucher, string StoreSlug, string StoreLogoUrl,
    PageResult<VoucherOfferProductDto> Products);
