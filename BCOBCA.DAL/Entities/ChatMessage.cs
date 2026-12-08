namespace BCOBCA.DAL.Entities;

public sealed class ChatMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConversationId { get; set; }
    public Guid SenderAccountId { get; set; }
    public string SenderSide { get; set; } = "";
    public Guid ClientMessageId { get; set; }
    public string Text { get; set; } = "";
    public string Data { get; set; } = "{\"version\":1,\"attachments\":[],\"context\":null}";
    public DateTimeOffset CreatedAt { get; set; }
}
