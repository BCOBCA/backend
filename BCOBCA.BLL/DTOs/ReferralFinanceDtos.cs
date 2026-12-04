using BCOBCA.BLL.Common;

namespace BCOBCA.BLL.DTOs;

public sealed record ReferralFinanceTotalsDto(int IssuedCount, decimal IssuedFaceValue, decimal UsedSubsidy,
    decimal RefundedSubsidy, decimal NetExpense, int ExpiredUnusedCount, decimal ExpiredUnusedFaceValue,
    int OutstandingCount, decimal OutstandingFaceValue, decimal UnallocatedExpense, int HeldUnusedCount, decimal HeldUnusedFaceValue);
public sealed record ReferralFinanceRowDto(string Id, string Type, DateTimeOffset OccurredAt, string Month,
    Guid PeriodId, Guid GrantId, string RewardType, Guid VoucherId, string VoucherCode, decimal FaceValue,
    decimal ExpenseAmount, Guid? OrderId, string? OrderCode, string SourceReference, string PeriodType = "LEGACY_MONTHLY");
public sealed record ReferralFinanceReportDto(DateOnly From, DateOnly To, DateTimeOffset AsOf,
    ReferralFinanceTotalsDto Totals, PageResult<ReferralFinanceRowDto> Rows, IReadOnlyList<string> Warnings);
