using BCOBCA.API.Services;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BCOBCA.API.Controllers;

[ApiController, Authorize, Route("api/chat")]
public sealed class ChatController(ChatService chat, CloudinaryChatMedia media) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirst("sub")!.Value);
    [HttpGet("messages/{id:guid}/attachments/{attachmentId:guid}")]
    public async Task<IActionResult> Attachment(Guid id, Guid attachmentId, CancellationToken ct) { Response.Headers.CacheControl = "no-store"; return Redirect((await chat.AttachmentAsync(Actor, id, attachmentId, ct)).Url); }
    [HttpPost("conversations")]
    public async Task<IActionResult> Open(ChatOpenInput input, CancellationToken ct) => Ok(ApiResponse<ChatConversationDto>.Ok(await chat.OpenAsync(Actor, input.StoreId, ct)));
    [HttpGet("conversations")]
    public async Task<IActionResult> Inbox([FromQuery] ChatInboxQuery query, CancellationToken ct) { Response.Headers.CacheControl = "no-store"; return Ok(ApiResponse<ChatInboxDto>.Ok(await chat.InboxAsync(Actor, query, ct))); }
    [HttpGet("conversations/{id:guid}")]
    public async Task<IActionResult> Conversation(Guid id, CancellationToken ct) { Response.Headers.CacheControl = "no-store"; return Ok(ApiResponse<ChatConversationDto>.Ok(await chat.ConversationAsync(Actor, id, ct))); }
    [HttpGet("conversations/{id:guid}/messages")]
    public async Task<IActionResult> Messages(Guid id, [FromQuery] ChatMessagesQuery query, CancellationToken ct) { Response.Headers.CacheControl = "no-store"; return Ok(ApiResponse<ChatMessagesDto>.Ok(await chat.MessagesAsync(Actor, id, query, ct))); }
    [HttpGet("conversations/{id:guid}/context")]
    public async Task<IActionResult> Choices(Guid id, [FromQuery] string type, [FromQuery] CatalogQuery query, CancellationToken ct) { Response.Headers.CacheControl = "no-store"; return Ok(ApiResponse<PageResult<ChatContextDto>>.Ok(await chat.ChoicesAsync(Actor, id, type, query, ct))); }
    [HttpPost("conversations/{id:guid}/messages"), EnableRateLimiting("chat-send")]
    public async Task<IActionResult> Send(Guid id, ChatSendInput input, CancellationToken ct) => Ok(ApiResponse<ChatMessageDto>.Ok(await chat.SendAsync(Actor, id, input, ct)));
    [HttpPut("conversations/{id:guid}/read")]
    public async Task<IActionResult> Read(Guid id, ChatReadInput input, CancellationToken ct) { await chat.ReadAsync(Actor, id, input, ct); return Ok(ApiResponse<object>.Ok(new { })); }
    [HttpPost("conversations/{id:guid}/uploads"), Consumes("multipart/form-data"), EnableRateLimiting("image-upload")]
    [RequestSizeLimit(26 * 1024 * 1024), RequestFormLimits(MultipartBodyLengthLimit = 26 * 1024 * 1024)]
    public async Task<IActionResult> Upload(Guid id, [FromForm] Guid clientMessageId, [FromForm] IFormFile file, CancellationToken ct)
    {
        await chat.RequireSendAccessAsync(Actor, id, ct);
        return Ok(ApiResponse<ChatUploadDto>.Ok(await media.UploadAsync(Actor, id, clientMessageId, file, ct)));
    }
}
