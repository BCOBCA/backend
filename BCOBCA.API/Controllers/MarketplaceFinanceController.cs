using System.Text;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCOBCA.API.Controllers;

[ApiController,Authorize(Roles = "Admin,SuperAdmin"),Route("api/admin/marketplace-finance"),ResponseCache(NoStore=true,Location=ResponseCacheLocation.None),RequestSizeLimit(8388608)]
public sealed class MarketplaceFinanceController(AdminFinanceService reports,MarketplaceLedgerService ledger,AfterSalesService cases) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirst("sub")!.Value);
    [HttpGet("refunds/{id:guid}/financial-breakdown")]
    public async Task<IActionResult> RefundFinancials(Guid id,CancellationToken ct)
        => Ok(ApiResponse<FinanceRefundBreakdownDto>.Ok(await reports.RefundBreakdownAsync(Actor,id,ct)));
    [HttpGet("insights")]
    public async Task<IActionResult> Insights([FromQuery]FinancePeriod query,CancellationToken ct)
        => Ok(ApiResponse<FinanceInsightsDto>.Ok(await reports.InsightsAsync(Actor,query,ct)));
    [HttpGet("shops/portfolio")]
    public async Task<IActionResult> Portfolio([FromQuery]FinancePeriod query,CancellationToken ct)
        => Ok(ApiResponse<PageResult<FinanceShopPortfolioDto>>.Ok(await reports.PortfolioAsync(Actor,query,ct)));
    [HttpGet("reports/{section}")]
    public async Task<IActionResult> ReportRows(string section,[FromQuery]FinancePeriod query,CancellationToken ct)
        => Ok(ApiResponse<PageResult<FinanceRecordDto>>.Ok(section is "SUMMARY" or "OPERATIONS"?await reports.SummaryReportAsync(Actor,query,ct):await reports.RecordsAsync(Actor,section,query,ct)));
    [HttpGet("reports/{section}/workbook")]
    public async Task<IActionResult> Workbook(string section,[FromQuery]FinancePeriod query,CancellationToken ct)
        => Ok(ApiResponse<FinanceWorkbookDto>.Ok(new($"tai-chinh-{section}-{query.From:yyyyMMdd}-{query.To:yyyyMMdd}.xlsx","application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",Convert.ToBase64String(await reports.WorkbookAsync(Actor,section,query,ct)))));
    [HttpGet("settlements/{id:guid}")]
    public async Task<IActionResult> SettlementDetail(Guid id,CancellationToken ct)
        => Ok(ApiResponse<FinanceSettlementDetail>.Ok(await reports.SettlementDetailAsync(Actor,id,ct)));
    [HttpGet("shops/{id:guid}/history")]
    public async Task<IActionResult> ShopHistory(Guid id,[FromQuery]FinancePeriod query,CancellationToken ct)
        => Ok(ApiResponse<PageResult<CaseEventDto>>.Ok(await reports.ShopHistoryAsync(Actor,id,query,ct)));
    [HttpGet("execution-summary/{type}")]
    public async Task<IActionResult> ExecutionSummary(string type,[FromQuery]FinancePeriod query,CancellationToken ct)
        => Ok(ApiResponse<FinanceExecutionSummary>.Ok(await reports.ExecutionSummaryAsync(Actor,type,query,ct)));
    [HttpGet("cash-flow/summary")]
    public async Task<IActionResult> CashSummary([FromQuery]FinancePeriod query,CancellationToken ct)
    {Response.Headers.CacheControl="no-store";return Ok(ApiResponse<FinanceCashSummary>.Ok(await reports.CashSummaryAsync(Actor,query,ct)));}
    [HttpGet("orders/{id:guid}/funding-review")]
    public async Task<IActionResult> Funding(Guid id,CancellationToken ct) => Ok(ApiResponse<FundingReviewDto>.Ok(await ledger.FundingAsync(Actor,id,ct)));
    [HttpPut("orders/{id:guid}/funding-review")]
    public async Task<IActionResult> ReviewFunding(Guid id,FundingReviewInput input,CancellationToken ct) { await ledger.ReviewFundingAsync(Actor,id,input,ct);return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpGet("overview")]
    public async Task<IActionResult> Overview([FromQuery] FinancePeriod query,CancellationToken ct)
    { Response.Headers.CacheControl = "no-store";return Ok(ApiResponse<FinanceOverviewDto>.Ok(await reports.OverviewAsync(Actor,query,ct))); }
    [HttpGet("records/{section}")]
    public async Task<IActionResult> Records(string section,[FromQuery] FinancePeriod query,CancellationToken ct)
    { Response.Headers.CacheControl = "no-store";return Ok(ApiResponse<PageResult<FinanceRecordDto>>.Ok(await reports.RecordsAsync(Actor,section,query,ct))); }
    [HttpGet("shops/{id:guid}")]
    public async Task<IActionResult> Shop(Guid id,[FromQuery] FinancePeriod query,CancellationToken ct)
        => Ok(ApiResponse<FinanceShopBalanceDto>.Ok(await reports.ShopAsync(Actor,id,query,ct)));
    [HttpGet("export/{section}")]
    public async Task<IActionResult> Export(string section,[FromQuery] FinancePeriod query,CancellationToken ct)
    { Response.Headers.CacheControl = "no-store";return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(await reports.ExportAsync(Actor,section,query,ct))).ToArray(),"text/csv; charset=utf-8",$"finance-{section}-{query.From:yyyyMMdd}-{query.To:yyyyMMdd}.csv"); }
    [HttpGet("report/{section}")]
    public async Task<IActionResult> Report(string section,[FromQuery] FinancePeriod query,CancellationToken ct)
    { Response.Headers.CacheControl = "no-store";return Ok(ApiResponse<object>.Ok(new { fileName = $"tai-chinh-{section}-{query.From:yyyyMMdd}-{query.To:yyyyMMdd}.csv",content = await reports.ExportAsync(Actor,section,query,ct) })); }
    [HttpGet("configuration")]
    public async Task<IActionResult> Configuration(CancellationToken ct)
    { await ledger.RequireAdminAsync(Actor,ct);return Ok(ApiResponse<FinanceSettingsDto>.Ok(await ledger.SettingsAsync(ct))); }
    [HttpPut("configuration")]
    public async Task<IActionResult> Configure(FinanceSettingsInput input,CancellationToken ct) => Ok(ApiResponse<FinanceSettingsDto>.Ok(await ledger.ConfigureAsync(Actor,input,ct)));
    [HttpPost("carrier-reconciliations")]
    public IActionResult Reconcile(CarrierBatchInput input,CancellationToken ct) => throw new BusinessException("Tạo giao dịch nhận COD, đính kèm chứng từ và xác nhận tiền vào ngân hàng tại mục Nhận COD.",409);
    [HttpGet("carrier-reconciliations/{id:guid}")]
    public async Task<IActionResult> CarrierBatch(Guid id,CancellationToken ct) => Ok(ApiResponse<CarrierBatchDetailDto>.Ok(await ledger.CarrierBatchAsync(Actor,id,ct)));
    [HttpPost("shipping-charges")]
    public async Task<IActionResult> Charge(ShippingChargeInput input,CancellationToken ct) => StatusCode(201,ApiResponse<ResourceIdDto>.Ok(new(await ledger.RecordChargeAsync(Actor,input,ct))));
    [HttpPost("shipping-charges/{id:guid}/invoice-adjustments")]
    public async Task<IActionResult> ShippingInvoice(Guid id,ShippingInvoiceAdjustmentInput input,CancellationToken ct)
    {await ledger.AdjustShippingInvoiceAsync(Actor,id,input,ct);return Ok(ApiResponse<object>.Ok(new{}));}
    [HttpPost("shipping-charges/{id:guid}/liability")]
    public async Task<IActionResult> ShippingLiability(Guid id,ShippingLiabilityInput input,CancellationToken ct)
    {await ledger.DecideShippingLiabilityAsync(Actor,id,input,ct);return Ok(ApiResponse<object>.Ok(new{}));}
    [HttpPost("shipping-charges/{id:guid}/customer-deduction")]
    public async Task<IActionResult> ShippingDeduction(Guid id,ShippingDeductionInput input,CancellationToken ct)
    {await ledger.DeductCustomerReturnFeeAsync(Actor,id,input,ct);return Ok(ApiResponse<object>.Ok(new{}));}
    [HttpPost("shipping-charges/{id:guid}/customer-deduction-release")]
    public async Task<IActionResult> ReleaseShippingDeduction(Guid id,ShippingDeductionInput input,CancellationToken ct)
    {await ledger.ReleaseCustomerReturnDeductionAsync(Actor,id,input,ct);return Ok(ApiResponse<object>.Ok(new{}));}
    [HttpGet("shipping-charges/{id:guid}/history")]
    public async Task<IActionResult> ShippingHistory(Guid id,CancellationToken ct)
    {Response.Headers.CacheControl="no-store";return Ok(ApiResponse<ShippingChargeHistoryDto[]>.Ok(await ledger.ShippingHistoryAsync(Actor,id,ct)));}
    [HttpGet("shipping-charges/{id:guid}")]
    public async Task<IActionResult> ShippingDetail(Guid id,CancellationToken ct)
    {Response.Headers.CacheControl="no-store";return Ok(ApiResponse<ShippingChargeDetailDto>.Ok(await ledger.ShippingDetailAsync(Actor,id,ct)));}
    [HttpGet("closed-periods")]
    public async Task<IActionResult> ClosedPeriods(CancellationToken ct)=>Ok(ApiResponse<ClosedFinancePeriodDto[]>.Ok(await ledger.ClosedPeriodsAsync(Actor,ct)));
    [HttpPost("closed-periods")]
    public async Task<IActionResult> ClosePeriod(CloseFinancePeriodInput input,CancellationToken ct)
    {await ledger.ClosePeriodAsync(Actor,input,ct);return Ok(ApiResponse<object>.Ok(new{}));}
    [HttpPost("carrier-claims")]
    public async Task<IActionResult> Claim(CarrierClaimInput input,CancellationToken ct) => StatusCode(201,ApiResponse<ResourceIdDto>.Ok(new(await ledger.ClaimAsync(Actor,input,ct))));
    [HttpPut("carrier-claims/{id:guid}/status")]
    public async Task<IActionResult> ClaimDecision(Guid id,CarrierClaimDecision input,CancellationToken ct) { await ledger.DecideClaimAsync(Actor,id,input,ct);return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpPost("shipping-charges/{id:guid}/payment")]
    public IActionResult ChargePayment(Guid id,ChargePaymentInput input,CancellationToken ct) => throw new BusinessException("Ghi nhận thanh toán phí GHN theo kỳ kèm ảnh chứng từ tại mục Thanh toán phí GHN.",409);
    [HttpPut("withdrawals/{id:guid}/status")]
    public async Task<IActionResult> Withdrawal(Guid id,ShopWithdrawalDecision input,CancellationToken ct)
    {
        if(input.Status is "PAID" or "FAILED")throw new BusinessException("Cần xử lý qua lần chuyển tiền có đối chiếu kết quả ngân hàng và chứng từ.",409);
        await ledger.DecideWithdrawalAsync(Actor,id,input,ct);return Ok(ApiResponse<object>.Ok(new { }));
    }
    [HttpGet("withdrawals/{id:guid}/bank-details")]
    public async Task<IActionResult> Bank(Guid id,CancellationToken ct)
    { Response.Headers.CacheControl = "no-store";return Ok(ApiResponse<BankDetailsDto>.Ok(await ledger.BankDetailsAsync(Actor,id,ct))); }
    [HttpGet("returns/{id:guid}")]
    public async Task<IActionResult> Return(Guid id,CancellationToken ct) => Ok(ApiResponse<ReturnCaseDto>.Ok(await cases.DetailAsync(Actor,id,null,true,ct)));
    [HttpPost("orders/{id:guid}/exception-refund")]
    public async Task<IActionResult> ExceptionRefund(Guid id,ReturnCaseInput input,CancellationToken ct)
        => StatusCode(201,ApiResponse<ResourceIdDto>.Ok(new(await cases.ExceptionAsync(Actor,id,Request.Headers["Idempotency-Key"].ToString(),input,ct))));
    [HttpPost("returns/{id:guid}/messages")]
    public async Task<IActionResult> Message(Guid id,AfterSalesMessageInput input,CancellationToken ct)
    { await cases.MessageAsync(Actor,id,null,true,input,ct);return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpGet("complaints/{id:guid}")]
    public async Task<IActionResult> ComplaintDetail(Guid id,CancellationToken ct) => Ok(ApiResponse<ComplaintDetailDto>.Ok(await cases.ComplaintDetailAsync(Actor,id,null,true,ct)));
    [HttpPut("returns/{id:guid}/decision")]
    public async Task<IActionResult> DecideReturn(Guid id,ShopReturnDecision input,CancellationToken ct) { await cases.AdminDecisionAsync(Actor,id,input,ct);return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpPut("complaints/{id:guid}/decision")]
    public async Task<IActionResult> Complaint(Guid id,ComplaintDecision input,CancellationToken ct) { await cases.ResolveComplaintAsync(Actor,id,input,ct);return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpGet("shipping-conclusions/{caseType}/{id:guid}")]
    public async Task<IActionResult> ShippingConclusion(string caseType,Guid id,CancellationToken ct)
        =>Ok(ApiResponse<ShippingConclusionDto?>.Ok(await ledger.ShippingConclusionAsync(Actor,caseType,id,ct)));
    [HttpPost("shipping-conclusions/{caseType}/{id:guid}")]
    public async Task<IActionResult> ConcludeShipping(string caseType,Guid id,ShippingConclusionInput input,CancellationToken ct)
    {await ledger.RecordShippingConclusionAsync(Actor,caseType,id,input,ct);return Ok(ApiResponse<object>.Ok(new { }));}
}
