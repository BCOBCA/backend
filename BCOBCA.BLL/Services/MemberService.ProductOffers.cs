using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class MemberService
{
    private IQueryable<Product> OfferProducts(Guid voucherId, Guid storeId) => ProductCatalogScope.Available(store)
        .Where(p => !p.IsDeleted && p.StoreId == storeId
            && store.Set<VoucherTarget>().Any(t => t.VoucherId == voucherId && t.ProductId == p.Id
                && (t.BrandId == null || t.BrandId == p.BrandId) && (t.CategoryId == null || t.CategoryId == p.CategoryId))
            && store.Set<ProductVariant>().Any(v => v.ProductId == p.Id && v.IsActive
                && v.StockQuantity > v.ReservedQuantity && v.Price >= 0 && (v.SalePrice == null || v.SalePrice >= 0)));

    private IQueryable<Voucher> ProductOfferVouchers(Guid? userId) => AvailableVouchers(userId, new(), DateTimeOffset.UtcNow)
        .Where(v => v.StoreId != null && (v.DiscountType == "FIXED" || v.DiscountType == "PERCENT") && v.DiscountValue > 0
            && !store.Set<VoucherTarget>().Any(t => t.VoucherId == v.Id && t.ProductId == null)
            && ProductCatalogScope.Available(store).Any(p => !p.IsDeleted && p.StoreId == v.StoreId
                && store.Set<VoucherTarget>().Any(t => t.VoucherId == v.Id && t.ProductId == p.Id
                    && (t.BrandId == null || t.BrandId == p.BrandId) && (t.CategoryId == null || t.CategoryId == p.CategoryId))
                && store.Set<ProductVariant>().Any(pv => pv.ProductId == p.Id && pv.IsActive
                    && pv.StockQuantity > pv.ReservedQuantity && pv.Price >= 0 && (pv.SalePrice == null || pv.SalePrice >= 0))));

    private async Task<VoucherDto> OfferVoucherDto(Voucher voucher, Guid? userId, string shopName, CancellationToken ct) => new(
        voucher.Id, voucher.Code, voucher.Code, voucher.Description, voucher.DiscountType, voucher.DiscountValue,
        voucher.MaxDiscount, voucher.MinOrderAmount, voucher.ExpiresAt,
        await store.Set<UserVoucher>().AnyAsync(c => c.VoucherId == voucher.Id && c.UserId == userId, ct),
        voucher.PointCost, voucher.MinLevel, voucher.IsFlashSale, voucher.StoreId, shopName);

    private async Task<IReadOnlyList<VoucherOfferProductDto>> OfferProductPage(Voucher voucher, int skip, int take, CancellationToken ct)
    {
        var rows = await OfferProducts(voucher.Id, voucher.StoreId!.Value).OrderBy(p => p.Name).ThenBy(p => p.Id)
            .Skip(skip).Take(take).Select(p => new {
                p.Id, p.Name,
                ImageUrl = store.Set<ProductImage>().Where(i => i.ProductId == p.Id).OrderByDescending(i => i.IsPrimary).ThenBy(i => i.SortOrder).ThenBy(i => i.Id).Select(i => i.ImageUrl).FirstOrDefault() ?? "",
                Variant = store.Set<ProductVariant>().Where(v => v.ProductId == p.Id && v.IsActive && v.StockQuantity > v.ReservedQuantity
                    && v.Price >= 0 && (v.SalePrice == null || v.SalePrice >= 0))
                    .OrderBy(v => v.SalePrice ?? v.Price).ThenBy(v => v.Id).Select(v => new { v.Id, v.Price, v.SalePrice }).First()
            }).ToListAsync(ct);
        return rows.Select(p => {
            var price = p.Variant.SalePrice ?? p.Variant.Price;
            var missing = Math.Max(0, voucher.MinOrderAmount - price);
            decimal? after = missing == 0 ? price - CommerceRules.Discount(price, voucher.DiscountType, voucher.DiscountValue, voucher.MaxDiscount) : null;
            return new VoucherOfferProductDto(p.Id, p.Name, p.ImageUrl, p.Variant.Id, price, p.Variant.Price, after, missing);
        }).ToArray();
    }

    public async Task<PageResult<ShopProductVoucherDto>> ProductOffersAsync(Guid? userId, VoucherOffersQuery query, CancellationToken ct)
    {
        ValidateOfferPage(query.Page, query.PageSize, 12);
        var source = ProductOfferVouchers(userId);
        var total = await source.CountAsync(ct);
        var vouchers = await source.OrderBy(v => v.ExpiresAt).ThenBy(v => v.Id).Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(ct);
        var items = new List<ShopProductVoucherDto>();
        // All queries are bounded by at most 12 vouchers and three preview products each.
        foreach (var voucher in vouchers)
        {
            var shop = await store.Set<Store>().AsNoTracking().SingleAsync(s => s.Id == voucher.StoreId, ct);
            items.Add(new(await OfferVoucherDto(voucher, userId, shop.Name, ct), shop.Slug, shop.LogoUrl,
                await OfferProducts(voucher.Id, shop.Id).CountAsync(ct), await OfferProductPage(voucher, 0, 3, ct)));
        }
        return new(items, query.Page, query.PageSize, total);
    }

    public async Task<VoucherProductsDto> VoucherProductsAsync(Guid? userId, Guid id, VoucherProductsQuery query, CancellationToken ct)
    {
        ValidateOfferPage(query.Page, query.PageSize, 50);
        var voucher = await ProductOfferVouchers(userId).SingleOrDefaultAsync(v => v.Id == id, ct)
            ?? throw new BusinessException("Không tìm thấy ưu đãi sản phẩm", 404);
        var shop = await store.Set<Store>().AsNoTracking().SingleAsync(s => s.Id == voucher.StoreId, ct);
        var count = await OfferProducts(id, shop.Id).CountAsync(ct);
        return new(await OfferVoucherDto(voucher, userId, shop.Name, ct), shop.Slug, shop.LogoUrl,
            new(await OfferProductPage(voucher, (query.Page - 1) * query.PageSize, query.PageSize, ct), query.Page, query.PageSize, count));
    }

    private static void ValidateOfferPage(int page, int size, int max)
    {
        if (page is < 1 or > 100000 || size < 1 || size > max) throw new BusinessException("Phân trang không hợp lệ", 400);
    }
}
