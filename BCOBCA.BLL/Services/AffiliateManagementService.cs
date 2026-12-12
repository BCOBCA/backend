using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed class AffiliateManagementService(ICommerceStore store)
{
    public async Task<PageResult<AffiliateTargetDto>> TargetsAsync(Guid actor, string scope, CatalogQuery query, CancellationToken ct)
    {
        await ScopeAsync(actor, null, true, ct);
        var source = scope switch
        {
            "PRODUCT" => store.Set<Product>().AsNoTracking().Where(p => !p.IsDeleted && p.Status == 1)
                .Select(p => new { p.Id, p.Name, Suspended = p.AffiliateSuspended, SuspensionReason = p.AffiliateSuspensionReason, Revision = p.AffiliateRevision }),
            "STORE" => store.Set<Store>().AsNoTracking().Where(s => s.StoreType == 1 && s.DeletedAt == null)
                .Select(s => new { s.Id, s.Name, Suspended = s.AffiliateSuspended, SuspensionReason = s.AffiliateSuspensionReason, Revision = s.AffiliateRevision }),
            "CATEGORY" => store.Set<Category>().AsNoTracking().Where(c => c.IsActive)
                .Select(c => new { c.Id, c.Name, Suspended = false, SuspensionReason = "", Revision = 0 }),
            _ => throw new BusinessException("Phạm vi tìm kiếm không hợp lệ.")
        };
        if (!string.IsNullOrWhiteSpace(query.Search)) { var term = query.Search.Trim().ToLowerInvariant(); source = source.Where(t => t.Name.ToLower().Contains(term)); }
        var (page, size) = CatalogService.Paging(query);
        var total = await source.CountAsync(ct);
        var items = await source.OrderBy(t => t.Name).ThenBy(t => t.Id).Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        return new(items.Select(t => new AffiliateTargetDto(t.Id, t.Name, t.Suspended, t.SuspensionReason, t.Revision)).ToArray(), page, size, total);
    }
    private async Task ScopeAsync(Guid actor, Guid? shop, bool admin, CancellationToken ct)
    {
        if (!await store.Set<Account>().AnyAsync(a => a.Id == actor && a.Status == 1 && (!admin || a.Role == "Admin" || a.Role == "SuperAdmin"), ct))
            throw new BusinessException("Không có quyền quản lý Affiliate.", 403);
        if (!admin && (shop is null || !await store.Set<Store>().AnyAsync(s => s.Id == shop && s.OwnerAccountId == actor && s.StoreType == 1 && s.DeletedAt == null, ct)))
            throw new BusinessException("Không tìm thấy cửa hàng của bạn.", 404);
    }
    private void Audit(Guid actor, string action, Guid id, object details) => store.Set<AuditLog>().Add(new()
    { AccountId = actor, Action = action, EntityType = "AffiliateProductProgram", EntityId = id, Details = JsonSerializer.Serialize(details), CreatedAt = DateTimeOffset.UtcNow });

    public async Task<PageResult<ManagedAffiliateProductDto>> ProductsAsync(Guid actor, CatalogQuery query, bool admin, CancellationToken ct)
    {
        await ScopeAsync(actor, query.StoreId, admin, ct);
        var source = store.Set<Product>().AsNoTracking().Where(p => !p.IsDeleted && (query.StoreId == null || p.StoreId == query.StoreId));
        if (query.CategoryId is { } cat) source = source.Where(p => p.CategoryId == cat);
        if (!string.IsNullOrWhiteSpace(query.Search)) { var term = query.Search.Trim().ToLowerInvariant(); source = source.Where(p => p.Name.ToLower().Contains(term) || p.SKU.ToLower().Contains(term)); }
        var activeIds = ProductAffiliateScope.Available(store).Select(p => p.Id);
        if (query.Status == "ACTIVE") source = source.Where(p => activeIds.Contains(p.Id));
        if (query.Status == "DISABLED") source = source.Where(p => !p.AffiliateV2Enabled);
        if (query.Status == "SUSPENDED") source = source.Where(p => p.AffiliateSuspended);
        source = await AffiliateProductProjection.FilterRatesAsync(store, source, query, ct);
        var (page, size) = CatalogService.Paging(query); var total = await source.CountAsync(ct);
        var priced = source.Select(p => new { Product = p, Price = store.Set<ProductVariant>().Where(v => v.ProductId == p.Id && v.IsActive).Select(v => (decimal?)(v.SalePrice ?? v.Price)).Min() ?? p.SalePrice ?? p.BasePrice });
        var ordered = query.Sort switch
        {
            "name" => priced.OrderBy(p => p.Product.Name).ThenBy(p => p.Product.Id),
            "price-asc" => priced.OrderBy(p => p.Price).ThenBy(p => p.Product.Id),
            "price-desc" => priced.OrderByDescending(p => p.Price).ThenBy(p => p.Product.Id),
            _ => priced.OrderByDescending(p => p.Product.AffiliateJoinedAt).ThenBy(p => p.Product.Id)
        };
        var products = await ordered.Select(p => p.Product).Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        var result = new List<ManagedAffiliateProductDto>();
        var fee = await store.Set<PlatformFeeConfiguration>().Where(f => f.Id == PlatformFeeConfiguration.SingletonId).Select(f => f.PlatformFeeRate).SingleAsync(ct);
        foreach (var p in products)
        {
            var price = await store.Set<ProductVariant>().Where(v => v.ProductId == p.Id && v.IsActive).Select(v => (decimal?)(v.SalePrice ?? v.Price)).MinAsync(ct) ?? p.SalePrice ?? p.BasePrice;
            var active = await ProductAffiliateScope.Available(store).AnyAsync(x => x.Id == p.Id, ct);
            var sponsor = active ? await AffiliateSponsorshipBudget.QuoteAsync(store, p, price, DateTimeOffset.UtcNow, ct) : null;
            var rate = p.AffiliateShopRate ?? 0;
            result.Add(new(p.Id, p.Name, await store.Set<ProductImage>().Where(i => i.ProductId == p.Id).OrderByDescending(i => i.IsPrimary).ThenBy(i => i.SortOrder).Select(i => i.ImageUrl).FirstOrDefaultAsync(ct) ?? "",
                await store.Set<Category>().Where(c => c.Id == p.CategoryId).Select(c => c.Name).SingleAsync(ct), p.StoreId,
                await store.Set<Store>().Where(s => s.Id == p.StoreId).Select(s => s.Name).FirstOrDefaultAsync(ct) ?? "", price, p.AffiliateV2Enabled, rate, sponsor?.Rate ?? 0, rate + (sponsor?.Rate ?? 0),
                p.AffiliateSuspended, p.AffiliateSuspensionReason, p.AffiliateRevision,
                await store.Set<OrderItem>().CountAsync(i => i.ProductId == p.Id && i.AffiliateProfileIdSnapshot != null, ct),
                await store.Set<OrderItem>().Where(i => i.ProductId == p.Id).SumAsync(i => i.AffiliateShopAmountSnapshot, ct), fee, AffiliateV2Rules.Money(price * (1 - fee - rate))));
        }
        return new(result, page, size, total);
    }

    public async Task EnrollAsync(Guid actor, Guid productId, AffiliateEnrollmentRequest input, CancellationToken ct)
    {
        await using var tx = await store.BeginTransactionAsync(ct);
        var product = await store.Set<Product>().SingleOrDefaultAsync(p => p.Id == productId && !p.IsDeleted, ct) ?? throw new BusinessException("Không tìm thấy sản phẩm.", 404);
        await ScopeAsync(actor, product.StoreId, false, ct);
        if (product.AffiliateRevision != input.ExpectedRevision) throw new BusinessException("Cấu hình Affiliate vừa thay đổi. Vui lòng tải lại.", 409);
        await EnrollCoreAsync(actor, product, input.Enabled, input.ShopCommissionRate, ct);
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    private async Task EnrollCoreAsync(Guid actor, Product product, bool enabled, decimal rate, CancellationToken ct, bool isBulk = false)
    {
        if (enabled)
        {
            AffiliateV2Rules.ValidateRate(rate);
            if (!await ProductCatalogScope.Available(store).AnyAsync(p => p.Id == product.Id, ct)) throw new BusinessException("Chỉ sản phẩm đang được phép kinh doanh mới tham gia Affiliate.", 409);
            if (product.AffiliateSuspended) throw new BusinessException("Sản phẩm đang bị đình chỉ Affiliate.", 409);
            if (await store.Set<Store>().AnyAsync(s => s.Id == product.StoreId && s.AffiliateSuspended, ct)) throw new BusinessException("Cửa hàng đang bị đình chỉ Affiliate.", 409);
        }
        var before = new { Enabled = product.AffiliateV2Enabled, ShopCommissionRate = product.AffiliateShopRate, Revision = product.AffiliateRevision };
        product.AffiliateV2Enabled = enabled;
        if (enabled) { product.AffiliateShopRate = rate; product.AffiliateJoinedAt ??= DateTimeOffset.UtcNow; }
        product.AffiliateRevision++;
        Audit(actor, "SELLER_AFFILIATE_CONFIGURATION", product.Id, new { enabled, ShopCommissionRate = product.AffiliateShopRate, product.AffiliateRevision,
            Before = before, After = new { Enabled = product.AffiliateV2Enabled, ShopCommissionRate = product.AffiliateShopRate, Revision = product.AffiliateRevision }, IsBulk = isBulk });
    }
    public async Task BulkEnrollAsync(Guid actor, AffiliateBulkEnrollmentRequest input, CancellationToken ct)
    {
        if (input.ProductIds.Count is < 1 or > 100 || input.ProductIds.Distinct().Count() != input.ProductIds.Count) throw new BusinessException("Chọn từ 1 đến 100 sản phẩm khác nhau.");
        await using var tx = await store.BeginTransactionAsync(ct);
        var products = await store.Set<Product>().Where(p => input.ProductIds.Contains(p.Id) && !p.IsDeleted).ToArrayAsync(ct);
        if (products.Length != input.ProductIds.Count) throw new BusinessException("Sản phẩm không tồn tại.", 404);
        foreach (var product in products) { await ScopeAsync(actor, product.StoreId, false, ct); await EnrollCoreAsync(actor, product, input.Enabled, input.ShopCommissionRate, ct, true); }
        await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    public async Task<PageResult<AffiliateProductHistoryDto>> ProductHistoryAsync(Guid actor, Guid productId, CatalogQuery query, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct)
    {
        var product = await store.Set<Product>().AsNoTracking().SingleOrDefaultAsync(p => p.Id == productId, ct) ?? throw new BusinessException("Không tìm thấy sản phẩm.", 404);
        await ScopeAsync(actor, product.StoreId, false, ct);
        if (from > to || query.Status is not (null or "" or "SELLER_AFFILIATE_CONFIGURATION" or "ADMIN_AFFILIATE_SUSPENSION")) throw new BusinessException("Bộ lọc lịch sử Affiliate không hợp lệ.");
        var source = from entry in store.Set<AuditLog>().AsNoTracking()
            join account in store.Set<Account>() on entry.AccountId equals (Guid?)account.Id into accounts from account in accounts.DefaultIfEmpty()
            join user in store.Set<User>() on entry.AccountId equals (Guid?)user.AccountId into users from user in users.DefaultIfEmpty()
            where entry.EntityType == "AffiliateProductProgram" && entry.EntityId == productId
                && (entry.Action == "SELLER_AFFILIATE_CONFIGURATION" || entry.Action == "ADMIN_AFFILIATE_SUSPENSION")
            select new { Entry = entry, Actor = user != null && user.Nickname != "" ? user.Nickname : user != null && user.FullName != "" ? user.FullName : account == null ? "Hệ thống" : account.Role == "Admin" || account.Role == "SuperAdmin" ? "Quản trị viên" : "Tài khoản cửa hàng" };
        if (from is { } start) source = source.Where(x => x.Entry.CreatedAt >= start);
        if (to is { } end) source = source.Where(x => x.Entry.CreatedAt < end);
        if (!string.IsNullOrWhiteSpace(query.Status)) source = source.Where(x => x.Entry.Action == query.Status);
        if (!string.IsNullOrWhiteSpace(query.Search)) { var term = query.Search.Trim().ToLowerInvariant(); source = source.Where(x => x.Actor.ToLower().Contains(term) || x.Entry.Details != null && x.Entry.Details.ToLower().Contains(term)); }
        var (page, size) = CatalogService.Paging(query); var total = await source.CountAsync(ct);
        var rows = await source.OrderByDescending(x => x.Entry.CreatedAt).ThenByDescending(x => x.Entry.Id).Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        return new(rows.Select(x => ReadProductHistory(x.Entry, x.Actor)).ToArray(), page, size, total);
    }

    private static AffiliateProductHistoryDto ReadProductHistory(AuditLog entry, string actor)
    {
        static JsonElement? Property(JsonElement? value, string key)
            => value is { ValueKind: JsonValueKind.Object } obj ? obj.EnumerateObject().Where(x => x.Name.Equals(key, StringComparison.OrdinalIgnoreCase)).Select(x => (JsonElement?)x.Value).FirstOrDefault() : null;
        static bool? Flag(JsonElement? value) => value?.ValueKind is JsonValueKind.True ? true : value?.ValueKind is JsonValueKind.False ? false : null;
        static decimal? Amount(JsonElement? value) => value is { ValueKind: JsonValueKind.Number } number && number.TryGetDecimal(out var amount) ? amount : null;
        static int? Revision(JsonElement? value) => value is { ValueKind: JsonValueKind.Number } number && number.TryGetInt32(out var revision) ? revision : null;
        try
        {
            using var document = JsonDocument.Parse(entry.Details ?? "{}"); var root = document.RootElement;
            var before = Property(root, "Before"); var after = Property(root, "After");
            return new(entry.Id, entry.CreatedAt, actor, entry.Action,
                Flag(Property(before, "Enabled")), Flag(Property(after, "Enabled") ?? Property(root, "enabled")),
                Amount(Property(before, "ShopCommissionRate")), Amount(Property(after, "ShopCommissionRate") ?? Property(root, "ShopCommissionRate")),
                Revision(Property(before, "Revision")), Revision(Property(after, "Revision") ?? Property(root, "AffiliateRevision")),
                Property(root, "Reason") is { ValueKind: JsonValueKind.String } reason ? reason.GetString() : null, Flag(Property(root, "IsBulk")) ?? false);
        }
        catch (JsonException) { return new(entry.Id, entry.CreatedAt, actor, entry.Action, null, null, null, null, null, null, null, false); }
    }
    public async Task SuspendAsync(Guid actor, Guid id, AffiliateSuspensionRequest input, CancellationToken ct)
    {
        await using var tx = await store.BeginTransactionAsync(ct); await ScopeAsync(actor, null, true, ct);
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000) throw new BusinessException("Cần lý do xử lý (tối đa 1000 ký tự).");
        var product = await store.Set<Product>().SingleOrDefaultAsync(p => p.Id == id, ct) ?? throw new BusinessException("Không tìm thấy sản phẩm.", 404);
        if (product.AffiliateRevision != input.ExpectedRevision) throw new BusinessException("Cấu hình vừa thay đổi.", 409);
        product.AffiliateSuspended = input.Suspended; product.AffiliateSuspensionReason = input.Reason.Trim(); product.AffiliateRevision++;
        Audit(actor, "ADMIN_AFFILIATE_SUSPENSION", id, input); await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    public async Task SuspendStoreAsync(Guid actor, Guid id, AffiliateSuspensionRequest input, CancellationToken ct)
    {
        await using var tx = await store.BeginTransactionAsync(ct); await ScopeAsync(actor, null, true, ct);
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 1000) throw new BusinessException("Cần lý do đình chỉ hoặc khôi phục.");
        var shop = await store.Set<Store>().SingleOrDefaultAsync(s => s.Id == id && s.StoreType == 1 && s.DeletedAt == null, ct) ?? throw new BusinessException("Không tìm thấy cửa hàng.", 404);
        if (shop.AffiliateRevision != input.ExpectedRevision) throw new BusinessException("Trạng thái cửa hàng vừa thay đổi.", 409);
        shop.AffiliateSuspended = input.Suspended; shop.AffiliateSuspensionReason = input.Reason.Trim(); shop.AffiliateRevision++;
        Audit(actor, "ADMIN_AFFILIATE_STORE_SUSPENSION", id, input); await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    public async Task<PageResult<ManagedAffiliateOrderDto>> OrdersAsync(Guid actor, CatalogQuery query, bool admin, CancellationToken ct)
    {
        await ScopeAsync(actor, query.StoreId, admin, ct);
        return await OrderPageAsync(query, null, ct);
    }
    public async Task<PageResult<ManagedAffiliateOrderDto>> UserOrdersAsync(Guid userId, CatalogQuery query, CancellationToken ct)
    {
        var profile = await store.Set<AffiliateProfile>().SingleOrDefaultAsync(p => p.UserId == userId && p.Status == "ACTIVE", ct) ?? throw new BusinessException("Affiliate chưa hoạt động.", 409);
        return await OrderPageAsync(query, profile.Id, ct);
    }
    private async Task<PageResult<ManagedAffiliateOrderDto>> OrderPageAsync(CatalogQuery query, Guid? profileId, CancellationToken ct)
    {
        var source = from line in store.Set<OrderItem>() join order in store.Set<Order>() on line.OrderId equals order.Id
            where line.AffiliatePolicyVersion == AffiliateV2Rules.Policy && line.AffiliateProfileIdSnapshot != null && (query.StoreId == null || line.StoreId == query.StoreId)
                && (profileId == null || line.AffiliateProfileIdSnapshot == profileId)
            join commission in store.Set<AffiliateCommission>() on line.Id equals commission.OrderItemId into commissions from commission in commissions.DefaultIfEmpty()
            select new { Id = line.Id, OrderId = order.Id, order.OrderCode, line.ProductId, line.ProductName, line.StoreId,
                StoreName = store.Set<Store>().Where(s => s.Id == line.StoreId).Select(s => s.Name).FirstOrDefault() ?? "", line.Quantity,
                BaseAmount = line.AffiliateBaseSnapshot, ShopCommissionRate = line.AffiliateShopRateSnapshot, PlatformCommissionRate = line.AffiliatePlatformRateSnapshot,
                ShopCommissionAmount = line.AffiliateShopAmountSnapshot, PlatformCommissionAmount = line.AffiliatePlatformAmountSnapshot,
                CommissionAmount = line.AffiliateCommissionAmountSnapshot ?? 0, OrderStatus = order.Status,
                Status = commission != null ? commission.Status : order.Status == "CANCELLED" ? "CANCELLED" : order.PaymentStatus == "UNPAID" ? "AWAITING_PAYMENT" : "AWAITING_DELIVERY",
                order.CreatedAt, ExpectedSettlementAt = order.ProtectionExpiresAt,
                ReversedShopAmount = commission != null ? commission.ReversedShopAmount : 0, ReversedPlatformAmount = commission != null ? commission.ReversedPlatformAmount : 0 };
        if (!string.IsNullOrWhiteSpace(query.Status)) source = source.Where(x => x.Status == query.Status);
        if (!string.IsNullOrWhiteSpace(query.Search)) { var term = query.Search.Trim().ToLowerInvariant(); source = source.Where(x => x.OrderCode.ToLower().Contains(term) || x.ProductName.ToLower().Contains(term)); }
        var (page, size) = CatalogService.Paging(query);
        var total = await source.CountAsync(ct);
        var items = await source.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        return new(items.Select(x => new ManagedAffiliateOrderDto(x.Id, x.OrderId, x.OrderCode, x.ProductId, x.ProductName, x.StoreId, x.StoreName,
            x.Quantity, x.BaseAmount, x.ShopCommissionRate, x.PlatformCommissionRate, x.ShopCommissionAmount, x.PlatformCommissionAmount,
            x.CommissionAmount, x.OrderStatus, x.Status, x.CreatedAt, x.ExpectedSettlementAt, x.ReversedShopAmount, x.ReversedPlatformAmount)).ToArray(), page, size, total);
    }
    public async Task<AffiliateManagementSummaryDto> SummaryAsync(Guid actor, Guid? shop, bool admin, CancellationToken ct)
    {
        await ScopeAsync(actor, shop, admin, ct);
        var lines = store.Set<OrderItem>().Where(i => i.AffiliatePolicyVersion == AffiliateV2Rules.Policy && i.AffiliateProfileIdSnapshot != null && (shop == null || i.StoreId == shop));
        var commissions = from c in store.Set<AffiliateCommission>() join i in lines on c.OrderItemId equals i.Id select c;
        return new(await store.Set<Product>().CountAsync(p => p.AffiliateV2Enabled && !p.AffiliateSuspended && (shop == null || p.StoreId == shop), ct),
            await lines.Select(i => i.OrderId).Distinct().CountAsync(ct), await lines.SumAsync(i => i.AffiliateBaseSnapshot, ct),
            await commissions.Where(c => c.Status == "PENDING").SumAsync(c => c.ShopCommissionAmount - c.ReversedShopAmount, ct),
            await commissions.Where(c => c.Status == "APPROVED" || c.Status == "PAID").SumAsync(c => c.ShopCommissionAmount - c.ReversedShopAmount, ct),
            await commissions.SumAsync(c => c.PlatformCommissionAmount - c.ReversedPlatformAmount, ct), await lines.Select(i => i.StoreId).Distinct().CountAsync(ct),
            await lines.Select(i => i.AffiliateProfileIdSnapshot).Distinct().CountAsync(ct));
    }

    public async Task<PageResult<AffiliateSponsorshipDto>> SponsorshipsAsync(Guid actor, CatalogQuery query, CancellationToken ct)
    {
        await ScopeAsync(actor, null, true, ct);
        var source = store.Set<AffiliateSponsorship>().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search)) { var term = query.Search.Trim().ToLowerInvariant(); source = source.Where(s => s.Name.ToLower().Contains(term)); }
        var now = DateTimeOffset.UtcNow;
        if (!string.IsNullOrWhiteSpace(query.Status)) source = query.Status switch
        {
            "SCHEDULED" => source.Where(s => s.Status == "ACTIVE" && s.StartsAt > now),
            "ENDED" => source.Where(s => s.Status == "ACTIVE" && s.EndsAt <= now),
            "EXHAUSTED" => source.Where(s => s.Status == "ACTIVE" && s.StartsAt <= now && s.EndsAt > now && s.Budget <= s.CommittedAmount + s.SettledAmount),
            "ACTIVE" => source.Where(s => s.Status == "ACTIVE" && s.StartsAt <= now && s.EndsAt > now && s.Budget > s.CommittedAmount + s.SettledAmount),
            _ => source.Where(s => s.Status == query.Status)
        };
        var (page, size) = CatalogService.Paging(query); var items = await source.OrderByDescending(s => s.CreatedAt).ThenBy(s => s.Id).Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        var result = new List<AffiliateSponsorshipDto>();
        foreach (var s in items)
        {
            var targets = await store.Set<AffiliateSponsorshipTarget>().Where(t => t.SponsorshipId == s.Id).Select(t => (t.ProductId ?? t.StoreId ?? t.CategoryId)!.Value).ToArrayAsync(ct);
            var status = s.Status == "ACTIVE" ? s.EndsAt <= DateTimeOffset.UtcNow ? "ENDED" : s.StartsAt > DateTimeOffset.UtcNow ? "SCHEDULED" : s.Budget <= s.CommittedAmount + s.SettledAmount ? "EXHAUSTED" : "ACTIVE" : s.Status;
            result.Add(new(s.Id, s.Name, s.Description, status, s.Scope, s.Rate, s.Budget, s.CommittedAmount, s.SettledAmount,
                s.Budget - s.CommittedAmount - s.SettledAmount, s.ReleasedAmount, s.PerOrderCap, s.Priority, s.StartsAt, s.EndsAt, targets, s.Revision));
        }
        return new(result, page, size, await source.CountAsync(ct));
    }
    public async Task<Guid> SaveSponsorshipAsync(Guid actor, Guid? id, AffiliateSponsorshipRequest input, CancellationToken ct)
    {
        await using var tx = await store.BeginTransactionAsync(ct); await ScopeAsync(actor, null, true, ct);
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 200 || input.Description.Length > 2000 || input.Rate <= 0 || input.Rate > .10m
            || decimal.Round(input.Rate, 4) != input.Rate || input.Budget <= 0 || input.Budget > 9999999999999999.99m || AffiliateV2Rules.Money(input.Budget) != input.Budget
            || input.EndsAt <= input.StartsAt || input.PerOrderCap < 0 || input.PerOrderCap is { } cap && AffiliateV2Rules.Money(cap) != cap
            || input.Status is not ("DRAFT" or "ACTIVE" or "PAUSED") || input.Scope is not ("ALL" or "PRODUCT" or "STORE" or "CATEGORY")
            || input.TargetIds.Count > 1000 || input.TargetIds.Distinct().Count() != input.TargetIds.Count || input.Scope != "ALL" && input.TargetIds.Count == 0 || input.Scope == "ALL" && input.TargetIds.Count != 0)
            throw new BusinessException("Cấu hình tài trợ không hợp lệ: kiểm tra tỷ lệ tối đa 10%, ngân sách, thời gian và phạm vi.");
        var s = id is null ? new AffiliateSponsorship { CreatedAt = DateTimeOffset.UtcNow } : await store.Set<AffiliateSponsorship>().SingleOrDefaultAsync(s => s.Id == id, ct) ?? throw new BusinessException("Không tìm thấy chương trình.", 404);
        if (id is not null && s.Revision != input.ExpectedRevision) throw new BusinessException("Chương trình vừa thay đổi.", 409);
        if (input.Budget < s.CommittedAmount + s.SettledAmount) throw new BusinessException("Ngân sách không thể thấp hơn số đã cam kết và quyết toán.", 409);
        if (id is not null && s.Status != "DRAFT" && (s.Rate != input.Rate || s.Scope != input.Scope || s.PerOrderCap != input.PerOrderCap || s.StartsAt != input.StartsAt))
            throw new BusinessException("Chương trình đã công bố chỉ được đổi trạng thái, gia hạn và tăng ngân sách; tạo chương trình mới để đổi điều kiện.", 409);
        if (id is not null && s.Status != "DRAFT" && (input.Budget < s.Budget || input.EndsAt < s.EndsAt)) throw new BusinessException("Không giảm quyền lợi chương trình đã công bố.", 409);
        var targetCount = input.Scope switch { "PRODUCT" => await store.Set<Product>().CountAsync(p => input.TargetIds.Contains(p.Id), ct), "STORE" => await store.Set<Store>().CountAsync(p => input.TargetIds.Contains(p.Id), ct), "CATEGORY" => await store.Set<Category>().CountAsync(p => input.TargetIds.Contains(p.Id), ct), _ => input.TargetIds.Count };
        if (targetCount != input.TargetIds.Count) throw new BusinessException("Phạm vi tài trợ có dữ liệu không tồn tại.");
        var existing = await store.Set<AffiliateSponsorshipTarget>().Where(t => t.SponsorshipId == s.Id).ToArrayAsync(ct);
        var existingIds = existing.Select(t => t.ProductId ?? t.StoreId ?? t.CategoryId).OrderBy(x => x).ToArray();
        if (id is not null && s.Status != "DRAFT" && !existingIds.SequenceEqual(input.TargetIds.Select(x => (Guid?)x).OrderBy(x => x))) throw new BusinessException("Không sửa phạm vi chương trình đã công bố.", 409);
        var editableTargets = id is null || s.Status == "DRAFT";
        s.Name = input.Name.Trim(); s.Description = input.Description.Trim(); s.Status = input.Status; s.Scope = input.Scope; s.Rate = input.Rate;
        s.Budget = input.Budget; s.PerOrderCap = input.PerOrderCap; s.Priority = input.Priority; s.StartsAt = input.StartsAt.ToUniversalTime(); s.EndsAt = input.EndsAt.ToUniversalTime(); s.Revision++;
        if (id is null) store.Set<AffiliateSponsorship>().Add(s);
        if (editableTargets)
        {
            store.Set<AffiliateSponsorshipTarget>().RemoveRange(existing);
            foreach (var target in input.TargetIds) store.Set<AffiliateSponsorshipTarget>().Add(new() { SponsorshipId = s.Id, ProductId = input.Scope == "PRODUCT" ? target : null, StoreId = input.Scope == "STORE" ? target : null, CategoryId = input.Scope == "CATEGORY" ? target : null });
        }
        if (s.Status != "DRAFT") await new PlatformWalletService(store).FundAffiliateAsync(actor,s,ct);
        Audit(actor, "ADMIN_AFFILIATE_SPONSORSHIP", s.Id, input); await store.SaveChangesAsync(ct); await tx.CommitAsync(ct); return s.Id;
    }
}
