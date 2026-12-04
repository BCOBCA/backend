using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace BCOBCA.BLL.Services;

public sealed class AffiliateSelectionService(ICommerceStore store, IConfiguration? config = null)
{
    private void RequireActive()
    {
        if (config is not null && !AffiliateV2Rules.Active(config, DateTimeOffset.UtcNow))
            throw new BusinessException("Chương trình Affiliate sản phẩm mới chưa được kích hoạt.", 503);
    }
    public async Task SetAsync(Guid userId, Guid productId, bool selected, CancellationToken ct)
    {
        if (selected) RequireActive();
        await using var tx = await store.BeginTransactionAsync(ct);
        var profile = await store.Set<AffiliateProfile>().SingleOrDefaultAsync(p => p.UserId == userId && p.Status == "ACTIVE", ct) ?? throw new BusinessException("Affiliate chưa hoạt động.", 409);
        if (selected && !await ProductAffiliateScope.Available(store).AnyAsync(p => p.Id == productId, ct))
            throw new BusinessException("Sản phẩm chưa tham gia hoặc đã ngừng Affiliate.", 409);
        var record = await store.Set<AffiliateSelection>().SingleOrDefaultAsync(s => s.AffiliateProfileId == profile.Id && s.ProductId == productId, ct);
        if (record is null && selected) store.Set<AffiliateSelection>().Add(new() { AffiliateProfileId = profile.Id, ProductId = productId, AddedAt = DateTimeOffset.UtcNow });
        else if (record is not null) { record.RemovedAt = selected ? null : record.RemovedAt ?? DateTimeOffset.UtcNow; }
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    public async Task<PageResult<AffiliateProductDto>> ListAsync(Guid userId, CatalogQuery query, CancellationToken ct)
    {
        RequireActive();
        var profile = await store.Set<AffiliateProfile>().SingleOrDefaultAsync(p => p.UserId == userId && p.Status == "ACTIVE", ct) ?? throw new BusinessException("Affiliate chưa hoạt động.", 409);
        var source = from selection in store.Set<AffiliateSelection>() join product in store.Set<Product>() on selection.ProductId equals product.Id
            where selection.AffiliateProfileId == profile.Id && selection.RemovedAt == null select product;
        if (query.CategoryId is { } cat) source = source.Where(p => p.CategoryId == cat);
        if (!string.IsNullOrWhiteSpace(query.Search)) { var term = query.Search.Trim().ToLowerInvariant(); source = source.Where(p => p.Name.ToLower().Contains(term)); }
        var activeIds = ProductAffiliateScope.Available(store).Select(p => p.Id);
        if (query.Status == "ACTIVE") source = source.Where(p => activeIds.Contains(p.Id));
        if (query.Status == "STOPPED") source = source.Where(p => !activeIds.Contains(p.Id));
        source = await AffiliateProductProjection.FilterRatesAsync(store, source, query, ct);
        var (page, size) = CatalogService.Paging(query); var total = await source.CountAsync(ct);
        var products = await source.AsNoTracking().OrderBy(p => p.Name).ThenBy(p => p.Id).Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        var result = new List<AffiliateProductDto>();
        foreach (var p in products) result.Add(await AffiliateProductProjection.ProjectAsync(store, p, true, ct));
        return new(result, page, size, total);
    }
}

internal static class AffiliateProductProjection
{
    public static async Task<IQueryable<Product>> FilterRatesAsync(ICommerceStore store, IQueryable<Product> source, CatalogQuery query, CancellationToken ct)
    {
        if (query.MinCommissionRate < 0 || query.MaxCommissionRate > .25m || query.MinCommissionRate > query.MaxCommissionRate)
            throw new BusinessException("Khoảng tỷ lệ hoa hồng không hợp lệ.");
        if (query.MinCommissionRate is null && query.MaxCommissionRate is null && query.WithSponsorship is null) return source;
        // Sponsor eligibility depends on the current price, cap and uncommitted budget.
        // Resolve the exact quote before pagination so counts and page membership agree.
        var matches = new List<Guid>();
        foreach (var p in await source.AsNoTracking().ToArrayAsync(ct))
        {
            var active = await ProductAffiliateScope.Available(store).AnyAsync(x => x.Id == p.Id, ct);
            var price = await store.Set<ProductVariant>().Where(v => v.ProductId == p.Id && v.IsActive).Select(v => (decimal?)(v.SalePrice ?? v.Price)).MinAsync(ct) ?? p.SalePrice ?? p.BasePrice;
            var sponsor = active ? await AffiliateSponsorshipBudget.QuoteAsync(store, p, price, DateTimeOffset.UtcNow, ct) : null;
            var rate = active ? (p.AffiliateShopRate ?? 0) + (sponsor?.Rate ?? 0) : 0;
            if ((query.MinCommissionRate is null || rate >= query.MinCommissionRate) && (query.MaxCommissionRate is null || rate <= query.MaxCommissionRate)
                && (query.WithSponsorship is null || query.WithSponsorship == (sponsor is not null))) matches.Add(p.Id);
        }
        return source.Where(p => matches.Contains(p.Id));
    }

    public static async Task<AffiliateProductDto> ProjectAsync(ICommerceStore store, Product p, bool selected, CancellationToken ct)
    {
        var active = await ProductAffiliateScope.Available(store).AnyAsync(x => x.Id == p.Id, ct);
        var variant = await store.Set<ProductVariant>().Where(v => v.ProductId == p.Id && v.IsActive).OrderBy(v => v.SalePrice ?? v.Price).ThenBy(v => v.Id).FirstOrDefaultAsync(ct);
        var price = variant?.Price ?? p.BasePrice; var sale = variant?.SalePrice ?? p.SalePrice;
        var sponsor = active ? await AffiliateSponsorshipBudget.QuoteAsync(store, p, sale ?? price, DateTimeOffset.UtcNow, ct) : null;
        var rate = active ? p.AffiliateShopRate ?? 0 : 0;
        var estimate = active ? AffiliateV2Rules.Calculate(sale ?? price, 0, rate, sponsor?.Rate ?? 0, sponsor?.PerOrderCap).TotalAmount : 0;
        var image = await store.Set<ProductImage>().Where(i => i.ProductId == p.Id).OrderByDescending(i => i.IsPrimary).ThenBy(i => i.SortOrder).Select(i => i.ImageUrl).FirstOrDefaultAsync(ct) ?? "";
        var rating = await store.Set<ProductReview>().Where(r => r.ProductId == p.Id && r.Status == 1).Select(r => (double?)r.Rating).AverageAsync(ct);
        var reviews = await store.Set<ProductReview>().CountAsync(r => r.ProductId == p.Id && r.Status == 1, ct);
        var shop = await store.Set<Store>().Where(s => s.Id == p.StoreId).Select(s => s.Name).FirstOrDefaultAsync(ct) ?? "";
        return new(p.Id, p.Name, image, price, sale, variant?.Id, Math.Max(0, (variant?.StockQuantity ?? 0) - (variant?.ReservedQuantity ?? 0)), rating, reviews,
            rate + (sponsor?.Rate ?? 0), estimate, p.StoreId, shop, rate, sponsor?.Rate ?? 0, selected, active ? "ACTIVE" : "STOPPED", sponsor?.Name);
    }
}
