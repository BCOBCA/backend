using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCOBCA.API.Controllers;

[ApiController,Authorize,Route("api/marketplace/bank-accounts"),ResponseCache(NoStore=true,Location=ResponseCacheLocation.None),RequestSizeLimit(8388608)]
public sealed class MarketplaceBankingController(MarketplaceBankingService banking):ControllerBase
{
    private Guid Actor=>Guid.Parse(User.FindFirst("sub")!.Value);
    [HttpGet("/api/admin/marketplace-finance/evidence/{type}/{id:guid}"),Authorize(Roles="Admin,SuperAdmin")]
    public async Task<IActionResult> Evidence(string type,Guid id,CancellationToken ct)
        =>Ok(ApiResponse<Guid[]>.Ok(await banking.EvidenceAsync(Actor,type,id,ct)));
    [HttpGet]
    public async Task<IActionResult> Accounts([FromQuery]Guid? ownerAccountId,CancellationToken ct)
        =>Ok(ApiResponse<MarketplaceBankView[]>.Ok(await banking.AccountsAsync(Actor,ownerAccountId,ct)));
    [HttpPost]
    public async Task<IActionResult> Create(MarketplaceBankInput input,CancellationToken ct)
        =>Ok(ApiResponse<Guid>.Ok(await banking.CreateAsync(Actor,input,ct)));
    [HttpGet("{id:guid}/details")]
    public async Task<IActionResult> Details(Guid id,CancellationToken ct)
        =>Ok(ApiResponse<BankDetailsDto>.Ok(await banking.DetailsAsync(Actor,id,ct)));
    [HttpGet("{id:guid}/history")]
    public async Task<IActionResult> History(Guid id,CancellationToken ct)
        =>Ok(ApiResponse<FinancialActionHistory[]>.Ok(await banking.HistoryAsync(Actor,id,ct)));
    [HttpPut("{id:guid}/verification"),Authorize(Roles="Admin,SuperAdmin")]
    public async Task<IActionResult> Review(Guid id,BankVerificationInput input,CancellationToken ct)
        =>Ok(ApiResponse<MarketplaceBankView>.Ok(await banking.ReviewAsync(Actor,id,input,ct)));
    [HttpPost("from-withdrawal/{id:guid}"),Authorize(Roles="Admin,SuperAdmin")]
    public async Task<IActionResult> FromWithdrawal(Guid id,CancellationToken ct)
        =>Ok(ApiResponse<MarketplaceBankView>.Ok(await banking.RegisterWithdrawalBankAsync(Actor,id,ct)));
    [HttpGet("/api/marketplace/financial-proofs/{id:guid}")]
    public async Task<IActionResult> Proof(Guid id,CancellationToken ct)
        =>Ok(ApiResponse<FinancialProofFile>.Ok(await banking.ProofAsync(Actor,id,ct)));
    [HttpGet("/api/marketplace/financial-proofs/{id:guid}/download")]
    public async Task<IActionResult> DownloadProof(Guid id,CancellationToken ct)
    {
        var proof=await banking.ProofAsync(Actor,id,ct);return File(proof.Content,proof.ContentType,proof.FileName);
    }
}
