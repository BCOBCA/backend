using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class ReferralService
{
    public async Task<PageResult<ReferralRewardTemplateDto>> SearchRewardTemplatesAsync(Guid actor, CatalogQuery query, bool privateOnly, CancellationToken ct)
    {
        await RequireAdmin(actor, ct);
        var search = query.Search?.Trim() ?? "";
        if (search.Length > 120) throw new BusinessException("Từ khóa tìm voucher tối đa 120 ký tự.");
        var page = Math.Clamp(query.Page, 1, 100000); var size = Math.Clamp(query.PageSize, 1, 50); var now = DateTimeOffset.UtcNow;
        var source = store.Set<Voucher>().AsNoTracking().Where(v => v.StoreId == null && v.RewardOwnerUserId == null && v.ReferralRewardGrantId == null
            && (v.Status == ReferralRewardDefaults.TemplateStatus || !privateOnly && (v.Status == "ACTIVE" || v.Status == "MEMBER_OFFER") && v.StartsAt <= now && v.ExpiresAt > now)
            && (v.DiscountType == "FIXED" || v.DiscountType == "SHIPPING" || v.DiscountType == "PERCENT" && v.MaxDiscount > 0));
        if (search.Length > 0)
        {
            var pattern = "%" + search.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            source = source.Where(v => EF.Functions.ILike(v.Code, pattern, "\\") || EF.Functions.ILike(v.Description, pattern, "\\"));
        }
        var total = await source.CountAsync(ct);
        var rows = await source.OrderByDescending(v => v.Status == ReferralRewardDefaults.TemplateStatus).ThenByDescending(v => v.UpdatedAt).ThenBy(v => v.Id)
            .Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        var ids = rows.Select(v => v.Id).ToArray();
        var targets = await store.Set<VoucherTarget>().AsNoTracking().Where(t => ids.Contains(t.VoucherId)).ToArrayAsync(ct);
        return new(rows.Select(v => TemplateDto(v, targets.Where(t => t.VoucherId == v.Id))).ToArray(), page, size, total);
    }
}
