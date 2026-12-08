namespace BCOBCA.DAL.Entities;

public sealed class ChatConversation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BuyerUserId { get; set; }
    public Guid StoreId { get; set; }
    public Guid? BuyerLastReadMessageId { get; set; }
    public Guid? ShopLastReadMessageId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
