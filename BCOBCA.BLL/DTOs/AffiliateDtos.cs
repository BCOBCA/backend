namespace BCOBCA.BLL.DTOs;

public sealed record AffiliateLinkRequest(Guid ProductId, string? Program = null);
public sealed record AffiliateLinkDto(Guid Id, Guid ProductId, string Code, string Url, int Clicks);
public sealed record AffiliateVisitRequest(string Code, string? PreviousToken = null);
public sealed record AffiliateVisitDto(string Token, DateTimeOffset ExpiresAt);
public sealed record AffiliateInvitationDto(string Code, string Url, int TotalInvites, int SuccessfulInvites);
public sealed record ProductAffiliatePolicyRequest(bool Enabled = true, decimal? MaxRate = null, decimal? Budget = null);
public sealed record AffiliateProductDto(Guid Id, string Name, string ImageUrl, decimal? Price, decimal? SalePrice, Guid? VariantId, int AvailableStock, double? Rating, int ReviewCount, decimal CommissionRate, decimal EstimatedCommission, Guid? StoreId = null, string StoreName = "", decimal ShopCommissionRate = 0, decimal PlatformCommissionRate = 0, bool IsAdded = false, string AffiliateStatus = "ACTIVE", string? SponsorshipName = null);
