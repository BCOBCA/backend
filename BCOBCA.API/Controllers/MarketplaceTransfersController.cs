using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCOBCA.API.Controllers;

[ApiController,Authorize(Roles="Admin,SuperAdmin"),Route("api/admin/marketplace-finance/transfers"),ResponseCache(NoStore=true,Location=ResponseCacheLocation.None),RequestSizeLimit(8388608)]
public sealed class MarketplaceTransfersController(MarketplaceTransferService transfers):ControllerBase
{
    private Guid Actor=>Guid.Parse(User.FindFirst("sub")!.Value);
    [HttpGet("context/{type}/{id:guid}")]
    public async Task<IActionResult> Context(string type,Guid id,CancellationToken ct)=>Ok(ApiResponse<TransferContext>.Ok(await transfers.ContextAsync(Actor,type,id,ct)));
    [HttpGet("history/{type}/{id:guid}")]
    public async Task<IActionResult> History(string type,Guid id,CancellationToken ct)=>Ok(ApiResponse<MarketplaceTransferView[]>.Ok(await transfers.HistoryAsync(Actor,type,id,ct)));
    [HttpGet("{id:guid}/history")]
    public async Task<IActionResult> Events(Guid id,CancellationToken ct)=>Ok(ApiResponse<FinancialActionHistory[]>.Ok(await transfers.EventsAsync(Actor,id,ct)));
    [HttpPost]
    public async Task<IActionResult> Start(StartTransferInput input,CancellationToken ct)=>Ok(ApiResponse<MarketplaceTransferView>.Ok(await transfers.StartAsync(Actor,input,ct)));
    [HttpPut("{id:guid}/outcome")]
    public async Task<IActionResult> Outcome(Guid id,TransferOutcomeInput input,CancellationToken ct)=>Ok(ApiResponse<MarketplaceTransferView>.Ok(await transfers.RecordOutcomeAsync(Actor,id,input,ct)));
    [HttpPut("non-cash-refunds/{id:guid}")]
    public async Task<IActionResult> NonCash(Guid id,NonCashRefundInput input,CancellationToken ct)
    {await transfers.CompleteNonCashRefundAsync(Actor,id,input,ct);return Ok(ApiResponse<object>.Ok(new{}));}
}
