using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using BCOBCA.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCOBCA.API.Controllers;

[ApiController,Authorize,Route("api")]
public sealed class AfterSalesController(AfterSalesService cases,IAuthService auth) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirst("sub")!.Value);
    [HttpGet("orders/{id:guid}/returns")]
    public async Task<IActionResult> Returns(Guid id,CancellationToken ct) => Ok(ApiResponse<ReturnCaseDto[]>.Ok(await cases.BuyerCasesAsync(Actor,id,ct)));
    [HttpGet("orders/{id:guid}/returnable-items")]
    public async Task<IActionResult> Returnable(Guid id,CancellationToken ct) => Ok(ApiResponse<ReturnableItemDto[]>.Ok(await cases.ReturnableItemsAsync(Actor,id,ct)));
    [HttpGet("returns/{id:guid}")]
    public async Task<IActionResult> Return(Guid id,CancellationToken ct) => Ok(ApiResponse<ReturnCaseDto>.Ok(await cases.DetailAsync(Actor,id,null,false,ct)));
    [HttpPost("returns/{id:guid}/messages")]
    public async Task<IActionResult> Message(Guid id,AfterSalesMessageInput input,CancellationToken ct)
    { await cases.MessageAsync(Actor,id,null,false,input,ct);return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpGet("orders/{id:guid}/complaints")]
    public async Task<IActionResult> Complaints(Guid id,CancellationToken ct) => Ok(ApiResponse<ComplaintDto[]>.Ok(await cases.BuyerComplaintsAsync(Actor,id,ct)));
    [HttpGet("complaints/{id:guid}")]
    public async Task<IActionResult> ComplaintDetail(Guid id,CancellationToken ct) => Ok(ApiResponse<ComplaintDetailDto>.Ok(await cases.ComplaintDetailAsync(Actor,id,null,false,ct)));
    [HttpPut("returns/{id:guid}/shipment")]
    public async Task<IActionResult> Shipment(Guid id,ReturnShipmentInput input,CancellationToken ct)
    { await cases.ShipmentAsync(await auth.GetUserIdAsync(Actor,ct),id,input,ct);return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpPost("orders/{id:guid}/complaints")]
    public async Task<IActionResult> Complaint(Guid id,ComplaintInput input,CancellationToken ct)
        => StatusCode(201,ApiResponse<ResourceIdDto>.Ok(new(await cases.ComplainAsync(await auth.GetUserIdAsync(Actor,ct),id,input,ct))));
}
