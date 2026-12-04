namespace BCOBCA.BLL.DTOs;

public sealed record AffiliateTargetDto(Guid Id, string Name, bool Suspended = false, string SuspensionReason = "", int Revision = 0);

public sealed record AffiliateEnrollmentRequest(bool Enabled, decimal ShopCommissionRate, int ExpectedRevision);
public sealed record AffiliateBulkEnrollmentRequest(IReadOnlyList<Guid> ProductIds, bool Enabled, decimal ShopCommissionRate);
public sealed record AffiliateSuspensionRequest(bool Suspended, string Reason, int ExpectedRevision);
public sealed record AffiliateProductHistoryDto(Guid Id, DateTimeOffset CreatedAt, string ActorDisplayName, string Action,
    bool? OldEnabled, bool? NewEnabled, decimal? OldShopCommissionRate, decimal? NewShopCommissionRate,
    int? OldRevision, int? NewRevision, string? Reason, bool IsBulk);
public sealed record ManagedAffiliateProductDto(Guid Id, string Name, string ImageUrl, string CategoryName, Guid? StoreId, string StoreName, decimal Price,
    bool Enabled, decimal ShopCommissionRate, decimal PlatformCommissionRate, decimal CommissionRate, bool Suspended, string SuspensionReason, int Revision,
    int OrderCount, decimal ShopCommissionAmount, decimal PlatformFeeRate, decimal EstimatedShopNet);
public sealed record AffiliateManagementSummaryDto(int ProductCount, int OrderCount, decimal Sales, decimal PendingShopCommission,
    decimal SettledShopCommission, decimal PlatformCommission = 0, int ShopCount = 0, int CollaboratorCount = 0);
public sealed record ManagedAffiliateOrderDto(Guid Id, Guid OrderId, string OrderCode, Guid ProductId, string ProductName, Guid? StoreId, string StoreName,
    int Quantity, decimal BaseAmount, decimal ShopCommissionRate, decimal PlatformCommissionRate, decimal ShopCommissionAmount,
    decimal PlatformCommissionAmount, decimal CommissionAmount, string OrderStatus, string Status, DateTimeOffset CreatedAt, DateTimeOffset? ExpectedSettlementAt,
    decimal ReversedShopAmount, decimal ReversedPlatformAmount);
public sealed record AffiliateSponsorshipRequest(string Name, string Description, string Status, string Scope, decimal Rate, decimal Budget,
    decimal? PerOrderCap, int Priority, DateTimeOffset StartsAt, DateTimeOffset EndsAt, IReadOnlyList<Guid> TargetIds, int ExpectedRevision = 0);
public sealed record AffiliateSponsorshipDto(Guid Id, string Name, string Description, string Status, string Scope, decimal Rate, decimal Budget,
    decimal CommittedAmount, decimal SettledAmount, decimal RemainingAmount, decimal ReleasedAmount, decimal? PerOrderCap, int Priority,
    DateTimeOffset StartsAt, DateTimeOffset EndsAt, IReadOnlyList<Guid> TargetIds, int Revision);
