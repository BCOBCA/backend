using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCOBCA.API.Controllers;

[ApiController,Authorize(Roles="Admin,SuperAdmin"),Route("api/admin/marketplace-finance")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class CarrierCodController(MarketplaceLedgerService ledger,AdminFinanceService reports) : ControllerBase
{
    private Guid Actor=>Guid.Parse(User.FindFirst("sub")!.Value);
    [HttpGet("carrier-monthly-position")]
    public async Task<IActionResult> MonthlyPosition(CancellationToken ct)=>Ok(ApiResponse<CarrierMonthlyPositionDto>.Ok(await reports.CarrierMonthlyPositionAsync(Actor,ct)));
    [HttpPost("carrier-monthly-closings")]
    public async Task<IActionResult> CloseMonth(CloseCarrierMonthInput input,CancellationToken ct){await ledger.CloseCarrierMonthAsync(Actor,input,ct);return Ok(ApiResponse<object>.Ok(new{input.Month}));}
    [HttpPost("carrier-period-receipts")]
    public async Task<IActionResult> PeriodReceipt(CarrierPeriodReceiptInput input,CancellationToken ct)=>StatusCode(201,ApiResponse<ResourceIdDto>.Ok(new(await ledger.RecordPeriodCodReceiptAsync(Actor,input,ct))));
    [HttpPost("carrier-period-fee-payments"),RequestSizeLimit(8*1024*1024)]
    public async Task<IActionResult> PeriodFees(CarrierPeriodFeeInput input,CancellationToken ct)=>StatusCode(201,ApiResponse<ResourceIdDto>.Ok(new(await ledger.RecordPeriodFeePaymentAsync(Actor,input,ct))));
    [HttpPost("cod-receipts")]
    public async Task<IActionResult> Receipt(CarrierCodReceiptInput input,CancellationToken ct)=>StatusCode(201,ApiResponse<ResourceIdDto>.Ok(new(await ledger.RecordCodReceiptAsync(Actor,input,ct))));
    [HttpPost("carrier-fee-payments"),RequestSizeLimit(8*1024*1024)]
    public async Task<IActionResult> PayFees(CarrierFeePaymentInput input,CancellationToken ct)=>StatusCode(201,ApiResponse<ResourceIdDto>.Ok(new(await ledger.RecordFeePaymentAsync(Actor,input,ct))));
    [HttpGet("carrier-fee-payments/{id:guid}")]
    public async Task<IActionResult> FeePayment(Guid id,CancellationToken ct)=>Ok(ApiResponse<CarrierFeePaymentDetail>.Ok(await ledger.FeePaymentAsync(Actor,id,ct)));
    [HttpGet("carrier-fee-payments/{id:guid}/evidence")]
    public async Task<IActionResult> FeeEvidence(Guid id,CancellationToken ct)
    {
        var proof=await ledger.FeePaymentEvidenceAsync(Actor,id,ct);Response.Headers["X-Content-Type-Options"]="nosniff";
        return Ok(ApiResponse<object>.Ok(new{proof.FileName,proof.ContentType,content=Convert.ToBase64String(proof.Content)}));
    }
    [HttpGet("carrier-bank-account")]
    public async Task<IActionResult> Bank(CancellationToken ct)=>Ok(ApiResponse<CarrierBankDto>.Ok(await ledger.CarrierBankAsync(Actor,ct)));
    [HttpPut("carrier-bank-account")]
    public async Task<IActionResult> Bank(CarrierBankInput input,CancellationToken ct){await ledger.ConfigureCarrierBankAsync(Actor,input,ct);return Ok(ApiResponse<object>.Ok(new{}));}
    [HttpGet("carrier-period")]
    public async Task<IActionResult> Period([FromQuery]FinancePeriod query,CancellationToken ct)=>Ok(ApiResponse<CarrierPeriodDto>.Ok(await reports.CarrierPeriodAsync(Actor,query,ct)));
    [HttpPost("cod-transfers")]
    public async Task<IActionResult> Create(CarrierCodCreate input,CancellationToken ct)=>StatusCode(201,ApiResponse<ResourceIdDto>.Ok(new(await ledger.CreateCodAsync(Actor,input,ct))));
    [HttpGet("cod-transfers/{id:guid}")]
    public async Task<IActionResult> Detail(Guid id,CancellationToken ct)=>Ok(ApiResponse<CarrierCodDetail>.Ok(await ledger.CodAsync(Actor,id,ct)));
    [HttpPost("cod-transfers/{id:guid}/evidence"),RequestSizeLimit(8*1024*1024)]
    public async Task<IActionResult> Evidence(Guid id,CarrierCodEvidenceInput input,CancellationToken ct){await ledger.AddCodEvidenceAsync(Actor,id,input,ct);return Ok(ApiResponse<object>.Ok(new{}));}
    [HttpGet("cod-transfers/{id:guid}/evidence/{evidence:guid}")]
    public async Task<IActionResult> Evidence(Guid id,Guid evidence,CancellationToken ct)
    {
        var file=await ledger.CodEvidenceAsync(Actor,id,evidence,ct);
        Response.Headers["X-Content-Type-Options"]="nosniff";
        return Ok(ApiResponse<object>.Ok(new{file.FileName,file.ContentType,content=Convert.ToBase64String(file.Content)}));
    }
    [HttpPost("cod-transfers/{id:guid}/export-qr")]
    public async Task<IActionResult> Export(Guid id,CancellationToken ct){await ledger.ExportCodQrAsync(Actor,id,ct);return Ok(ApiResponse<object>.Ok(new{}));}
    [HttpPost("cod-transfers/{id:guid}/confirm")]
    public async Task<IActionResult> Confirm(Guid id,CarrierCodConfirm input,CancellationToken ct){await ledger.ConfirmCodAsync(Actor,id,input,ct);return Ok(ApiResponse<object>.Ok(new{}));}
    [HttpPost("cod-transfers/{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id,CarrierCodCancel input,CancellationToken ct){await ledger.CancelCodAsync(Actor,id,input,ct);return Ok(ApiResponse<object>.Ok(new{}));}
}
