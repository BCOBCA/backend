using BCOBCA.API.Services;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.API.Controllers;

[ApiController,Authorize,Route("api/after-sales/attachments")]
public sealed class AfterSalesAttachmentsController(CloudinaryImageService media,ApplicationDbContext db) : ControllerBase
{
    [HttpPost,Consumes("multipart/form-data"),EnableRateLimiting("image-upload")]
    [RequestSizeLimit(CloudinaryImageService.MaxEvidenceRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = CloudinaryImageService.MaxEvidenceRequestBytes)]
    public async Task<IActionResult> Upload([FromForm] IFormFile file,CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value,out var actor) || !await db.Accounts.AnyAsync(a => a.Id == actor && a.Status == 1,ct)) return Unauthorized();
        var uploaded = await media.UploadAfterSalesEvidenceAsync(file,ct);
        db.Set<AfterSalesAttachment>().Add(new() { UploaderAccountId = actor,Url = uploaded.Url,MediaType = file.ContentType.ToLowerInvariant(),FileName = Path.GetFileName(file.FileName)[..Math.Min(Path.GetFileName(file.FileName).Length,255)],SizeBytes = file.Length });
        await db.SaveChangesAsync(ct);
        return Ok(ApiResponse<ImageUploadDto>.Ok(uploaded));
    }
}
