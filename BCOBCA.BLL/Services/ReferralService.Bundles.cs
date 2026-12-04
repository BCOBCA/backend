using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class ReferralService
{
    private static IReadOnlyList<ReferralRewardDto> GrantRewards(ReferralRewardGrant grant)
    {
        using var document = JsonDocument.Parse(grant.RewardJson);
        return document.RootElement.ValueKind == JsonValueKind.Array ? Read<ReferralRewardDto[]>(grant.RewardJson) : [Read<ReferralRewardDto>(grant.RewardJson)];
    }
    private static decimal RewardValue(IEnumerable<ReferralRewardDto> rewards) => rewards.Sum(r => r.Value * r.Quantity);
    private async Task<ReferralConfigurationDto> NewDefaults(string periodType, CancellationToken ct)
    {
        var ids = new Dictionary<decimal, Guid>();
        var monthly = periodType == ReferralProgramRules.MonthlyTop;
        foreach (var value in monthly ? ReferralRewardDefaults.MonthlyDenominations : ReferralRewardDefaults.Denominations)
        {
            var code = (monthly ? "REFERRAL-TOP-TEMPLATE-" : "REFERRAL-TEMPLATE-") + value.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
            var voucher = await store.Set<Voucher>().SingleOrDefaultAsync(v => v.Code == code, ct);
            if (voucher is null)
            {
                voucher = new Voucher { Code = code, Description = ReferralRewardDefaults.VoucherName(value), DiscountType = "FIXED", DiscountValue = value,
                    MinOrderAmount = monthly ? 0 : value * 5, PerUserLimit = 1, StartsAt = DateTimeOffset.UtcNow, ExpiresAt = DateTimeOffset.UtcNow.AddYears(10), Status = ReferralRewardDefaults.TemplateStatus };
                store.Set<Voucher>().Add(voucher);
            }
            if (voucher.Status != ReferralRewardDefaults.TemplateStatus || voucher.StoreId != null || voucher.RewardOwnerUserId != null) throw new BusinessException("Mã mẫu thưởng mặc định đang bị dùng cho voucher khác; cần đối chiếu cấu hình", 409);
            ids[value] = voucher.Id;
        }
        return periodType == ReferralProgramRules.AnnualRank ? ReferralRewardDefaults.Annual(value => ids[value]) : ReferralRewardDefaults.Monthly(value => ids[value]);
    }
    public async Task<IReadOnlyList<ReferralRewardTemplateDto>> RewardTemplatesAsync(Guid actor, CancellationToken ct)
    {
        await RequireAdmin(actor, ct);
        var rows = await store.Set<Voucher>().AsNoTracking().Where(v => v.StoreId == null && v.RewardOwnerUserId == null
            && (v.Status == "ACTIVE" || v.Status == "MEMBER_OFFER" || v.Status == ReferralRewardDefaults.TemplateStatus)
            && (v.DiscountType == "FIXED" || v.DiscountType == "SHIPPING" || v.DiscountType == "PERCENT" && v.MaxDiscount > 0))
            .OrderByDescending(v => v.Status == ReferralRewardDefaults.TemplateStatus).ThenBy(v => v.DiscountValue).ThenBy(v => v.Id).Take(1000).ToArrayAsync(ct);
        var ids = rows.Select(v => v.Id).ToArray();
        var targets = await store.Set<VoucherTarget>().AsNoTracking().Where(t => ids.Contains(t.VoucherId)).ToArrayAsync(ct);
        return rows.Select(v => TemplateDto(v, targets.Where(t => t.VoucherId == v.Id))).ToArray();
    }
    private static ReferralRewardTemplateDto TemplateDto(Voucher v, IEnumerable<VoucherTarget> targets) => new(v.Id,v.Code,v.Description == "" ? v.Code : v.Description,v.Description,v.DiscountType,v.DiscountValue,v.MaxDiscount,v.MinOrderAmount,v.MinLevel,v.DiscountType == "PERCENT" ? v.MaxDiscount!.Value : v.DiscountValue,v.Status == ReferralRewardDefaults.TemplateStatus,targets.Select(t => new VoucherTargetInput(t.BrandId,t.CategoryId,t.ProductId)).ToArray(),v.UpdatedAt);

    public async Task<ReferralRewardTemplateDto> SaveRewardTemplateAsync(Guid actor, Guid? id, ReferralRewardTemplateRequest input, CancellationToken ct)
    {
        await RequireAdmin(actor, ct);
        static bool Money(decimal value) => value >= 0 && value <= 999999999999m && decimal.Round(value, 2) == value;
        if (string.IsNullOrWhiteSpace(input.Code) || input.Code.Length > 50 || string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 1000
            || input.DiscountType is not ("FIXED" or "PERCENT" or "SHIPPING") || !Money(input.DiscountValue) || input.DiscountValue == 0 || !Money(input.MinOrderAmount)
            || input.DiscountType == "PERCENT" && (input.DiscountValue > 100 || input.MaxDiscount is null or <= 0 || !Money(input.MaxDiscount.Value))
            || input.MinLevel is < 1 or > 10 || input.Targets is null || input.Targets.Count > 100 || input.Targets.Any(t => t is null)) throw new BusinessException("Cấu hình mẫu voucher thưởng không hợp lệ");
        var code = input.Code.Trim().ToUpperInvariant();
        await using var tx = await store.BeginTransactionAsync(ct);
        if (await store.Set<Voucher>().AnyAsync(v => v.Code == code && (id == null || v.Id != id), ct)) throw new BusinessException("Mã mẫu voucher đã tồn tại", 409);
        var voucher = id is null ? new Voucher() : await store.Set<Voucher>().SingleOrDefaultAsync(v => v.Id == id && v.Status == ReferralRewardDefaults.TemplateStatus && v.StoreId == null && v.RewardOwnerUserId == null, ct) ?? throw new BusinessException("Chỉ chỉnh sửa mẫu voucher thưởng riêng", 404);
        if (id is not null && (input.ExpectedUpdatedAt is null || input.ExpectedUpdatedAt != voucher.UpdatedAt)) throw new BusinessException("Mẫu voucher đã thay đổi, vui lòng tải lại", 409);
        var previous = new { voucher.Code, voucher.Description, voucher.DiscountType, voucher.DiscountValue, voucher.MaxDiscount, voucher.MinOrderAmount, voucher.MinLevel, voucher.UpdatedAt };
        var targets = new List<VoucherTarget>();
        foreach (var target in input.Targets)
        {
            if ((target.BrandId is not null ? 1 : 0) + (target.CategoryId is not null ? 1 : 0) + (target.ProductId is not null ? 1 : 0) != 1) throw new BusinessException("Mỗi phạm vi mẫu voucher chỉ chọn một đối tượng");
            if (target.BrandId is { } brand && !await store.Set<Brand>().AnyAsync(b => b.Id == brand && b.Status == 1 && !b.IsDeleted, ct)
                || target.CategoryId is { } category && !await store.Set<Category>().AnyAsync(c => c.Id == category && c.IsActive, ct)
                || target.ProductId is { } product && !await store.Set<Product>().AnyAsync(p => p.Id == product && p.Status == 1 && !p.IsDeleted, ct)) throw new BusinessException("Đối tượng áp dụng không còn hợp lệ", 409);
            targets.Add(new() { VoucherId = voucher.Id, BrandId = target.BrandId, CategoryId = target.CategoryId, ProductId = target.ProductId });
        }
        if (targets.Select(t => (t.BrandId,t.CategoryId,t.ProductId)).Distinct().Count() != targets.Count) throw new BusinessException("Không chọn trùng đối tượng áp dụng");
        voucher.Code = code; voucher.Description = input.Name.Trim(); voucher.DiscountType = input.DiscountType; voucher.DiscountValue = input.DiscountValue; voucher.MaxDiscount = input.DiscountType == "PERCENT" ? input.MaxDiscount : null;
        voucher.MinOrderAmount = input.MinOrderAmount; voucher.MinLevel = input.MinLevel; voucher.PerUserLimit = 1; voucher.UsageLimit = 1; voucher.PointCost = 0; voucher.Status = ReferralRewardDefaults.TemplateStatus;
        voucher.StartsAt = DateTimeOffset.UtcNow; voucher.ExpiresAt = voucher.StartsAt.AddYears(10);
        var updatedAt = DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        voucher.UpdatedAt = id is not null && updatedAt <= voucher.UpdatedAt ? voucher.UpdatedAt.AddMilliseconds(1) : updatedAt;
        if (id is null) store.Set<Voucher>().Add(voucher);
        store.Set<VoucherTarget>().RemoveRange(await store.Set<VoucherTarget>().Where(t => t.VoucherId == voucher.Id).ToArrayAsync(ct));
        store.Set<VoucherTarget>().AddRange(targets);
        store.Set<AuditLog>().Add(new() { AccountId = actor, EntityType = "Voucher", EntityId = voucher.Id, Action = id is null ? "CREATE_REFERRAL_TEMPLATE" : "UPDATE_REFERRAL_TEMPLATE", Details = Write(new { Previous = previous, Current = TemplateDto(voucher, targets) }), CreatedAt = DateTimeOffset.UtcNow });
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct); return TemplateDto(voucher, targets);
    }
}
