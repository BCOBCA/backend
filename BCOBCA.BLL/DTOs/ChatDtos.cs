using System.ComponentModel.DataAnnotations;

namespace BCOBCA.BLL.DTOs;

public sealed record ChatOpenInput(Guid StoreId);
public sealed record ChatReadInput(Guid MessageId);
public sealed record ChatContextInput(string Type, Guid Id);
public sealed record ChatSendInput(Guid ClientMessageId, string Text, IReadOnlyList<string>? AttachmentTokens = null, ChatContextInput? Context = null);
public sealed record ChatInboxQuery(Guid? StoreId = null, string? Cursor = null, [StringLength(100)] string? Search = null, [Range(1, 50)] int Limit = 20);
public sealed record ChatMessagesQuery(Guid? BeforeId = null, Guid? AfterId = null, [Range(1, 100)] int Limit = 30);
public sealed record ChatConversationDto
{
    public Guid Id { get; init; }
    public Guid BuyerUserId { get; init; }
    public Guid StoreId { get; init; }
    public string BuyerName { get; init; } = "";
    public string BuyerAvatarUrl { get; init; } = "";
    public string StoreName { get; init; } = "";
    public string StoreSlug { get; init; } = "";
    public string StoreLogoUrl { get; init; } = "";
    public bool IsVerified { get; init; }
    public string Side { get; init; } = "";
    public bool CanSend { get; init; }
    public string LastMessageText { get; init; } = "";
    public DateTimeOffset LastMessageAt { get; init; }
    public int UnreadCount { get; init; }
    public Guid? OtherLastReadMessageId { get; init; }
    public DateTimeOffset? OtherLastReadAt { get; init; }
}
public sealed record ChatInboxDto(IReadOnlyList<ChatConversationDto> Items, string? NextCursor);
public sealed record ChatContextDto(string Type, Guid Id, string Name, string ImageUrl, decimal? Price, decimal? OriginalPrice, string? Code = null, string? Status = null);
public sealed record ChatAttachmentDto(Guid Id, string Type, string Url, string? ThumbnailUrl, string MimeType, string FileName,
    long SizeBytes, int Width, int Height, long? DurationMs);
public sealed record ChatMessageDto(Guid Id, Guid ConversationId, string SenderSide, Guid ClientMessageId, string Text,
    IReadOnlyList<ChatAttachmentDto> Attachments, ChatContextDto? Context, DateTimeOffset CreatedAt);
public sealed record ChatMessagesDto(IReadOnlyList<ChatMessageDto> Items, Guid? NextBeforeId, bool HasMore);
public sealed record ChatUploadDto(string Token, ChatAttachmentDto Attachment);

// Persistence only: storage identifiers and request hash never leave the authenticated service boundary.
public sealed record ChatStoredAttachment(Guid Id, string Type, string StorageKey, string Format, string MimeType, string FileName,
    long SizeBytes, int Width, int Height, long? DurationMs, string Url = "", string? ThumbnailUrl = null);
public sealed record ChatStoredData(int Version, IReadOnlyList<ChatStoredAttachment> Attachments, ChatContextDto? Context, string RequestHash);
