using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class ChatService
{
    public async Task<PageResult<ChatContextDto>> ChoicesAsync(Guid actor, Guid id, string type, CatalogQuery query, CancellationToken ct)
    {
        var access = await GetAccess(actor, id, ct);
        if (query.Search?.Length > 100 || query.Page is < 1 or > 100000 || query.PageSize is < 1 or > 50) throw new BusinessException("Bộ lọc nội dung không hợp lệ");
        var search = (query.Search ?? "").Trim();
        IQueryable<ChatContextDto> source;
        if (type == "product") {
            source = ProductCatalogScope.Available(store).Where(p => p.StoreId == access.StoreId && !p.IsDeleted && (search == "" || p.Name.ToLower().Contains(search.ToLower())))
                .OrderBy(p => p.Name).ThenBy(p => p.Id)
                .Select(p => new ChatContextDto("product", p.Id, p.Name,
                    store.Set<ProductImage>().Where(i => i.ProductId == p.Id).OrderByDescending(i => i.IsPrimary).ThenBy(i => i.SortOrder).Select(i => i.ImageUrl).FirstOrDefault() ?? "",
                    store.Set<ProductVariant>().Where(v => v.ProductId == p.Id && v.IsActive).Select(v => (decimal?)(v.SalePrice ?? v.Price)).Min() ?? p.SalePrice ?? p.BasePrice, p.BasePrice, null, null));
        } else if (type == "order") {
            source = store.Set<Order>().AsNoTracking().Where(o => o.UserId == access.BuyerUserId && (search == "" || o.OrderCode.ToLower().Contains(search.ToLower()))
                && store.Set<OrderItem>().Any(i => i.OrderId == o.Id && i.StoreId == access.StoreId))
                .OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id)
                .Select(o => new ChatContextDto("order", o.Id, "Đơn hàng " + o.OrderCode, "", o.TotalAmount, null, o.OrderCode, o.Status));
        } else if (type == "voucher") {
            var now = DateTimeOffset.UtcNow;
            source = store.Set<Voucher>().AsNoTracking().Where(v => v.StoreId == access.StoreId && v.RewardOwnerUserId == null && v.ReferralRewardGrantId == null
                && v.Status == "ACTIVE" && v.StartsAt <= now && v.ExpiresAt > now && (search == "" || v.Code.ToLower().Contains(search.ToLower())))
                .OrderBy(v => v.ExpiresAt).ThenBy(v => v.Id).Select(v => new ChatContextDto("voucher", v.Id, "Voucher " + v.Code, "", null, null, v.Code, null));
        } else throw new BusinessException("Loại nội dung không hợp lệ");
        var total = await source.CountAsync(ct);
        var items = await source.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(ct);
        return new(items, query.Page, query.PageSize, total);
    }
}
