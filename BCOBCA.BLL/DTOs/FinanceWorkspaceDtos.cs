namespace BCOBCA.BLL.DTOs;

public sealed record FinancePerformanceDto(decimal RevenueRecognized,decimal RevenueAdjustments,decimal RevenueNet,decimal ShopEarnings,decimal VoucherCost,decimal ShippingCost,decimal AffiliateCost,decimal? PaymentFees,decimal? OtherCost,decimal TotalRecordedCost,decimal OperatingResult,decimal? CostRevenueRatio);
public sealed record FinanceAnalyticDay(string Date,decimal Revenue,decimal Cost,decimal CodOutstanding,decimal Online,decimal Cod);
public sealed record FinanceAlertDto(string Key,string Label,decimal Amount,int Count,string Section,string Status,string Severity);
public sealed record FinanceInsightsDto(FinanceOverviewDto Overview,FinancePerformanceDto Performance,FinanceAnalyticDay[] Daily,FinanceAlertDto[] Alerts,string[] Limitations);
public sealed record FinanceWorkbookDto(string FileName,string ContentType,string ContentBase64);
public sealed record FinanceShopPortfolioDto(Guid StoreId,string StoreName,string LogoUrl,decimal Sales,decimal ShopDiscount,decimal PlatformFee,decimal Entitlement,decimal Pending,decimal Available,decimal Frozen,decimal Reserved,decimal Paid,decimal Debt,DateTimeOffset AsOf)
{
    public decimal SettledInPeriod { get; init; }
    public decimal PaidInPeriod { get; init; }
}
public sealed record FinanceFeeBreakdownDto(string Kind,string Payer,decimal Amount,decimal Paid,decimal PlatformCost,decimal CustomerCost);
public sealed record FinanceRefundBreakdownDto(Guid Id,string OrderCode,string CustomerName,string PaymentMethod,decimal Merchandise,decimal ShopVoucher,decimal PlatformVoucher,decimal CustomerPaid,decimal RefundAmount,decimal FeeAdjustment,decimal VoucherAdjustment,decimal ShopAdjustment,decimal CurrentShopDebt,decimal ShippingFee,decimal? OriginalFeeRate,FinanceFeeBreakdownDto[] Fees);
