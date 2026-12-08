using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BCOBCA.DAL.Configurations;

public sealed class ChatConversationConfiguration : IEntityTypeConfiguration<ChatConversation>
{
    public void Configure(EntityTypeBuilder<ChatConversation> b)
    {
        b.ToTable("ChatConversations"); b.HasKey(x => x.Id);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.BuyerUserId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ChatMessage>().WithMany().HasForeignKey(x => x.BuyerLastReadMessageId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ChatMessage>().WithMany().HasForeignKey(x => x.ShopLastReadMessageId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.BuyerUserId, x.StoreId }).IsUnique();
    }
}
public sealed class ChatMessageConfiguration : IEntityTypeConfiguration<ChatMessage>
{
    public void Configure(EntityTypeBuilder<ChatMessage> b)
    {
        b.ToTable("ChatMessages", table => {
            table.HasCheckConstraint("CK_ChatMessages_SenderSide", "\"SenderSide\" IN ('BUYER', 'SHOP')");
            table.HasCheckConstraint("CK_ChatMessages_Data", "jsonb_typeof(\"Data\") = 'object' AND jsonb_typeof(\"Data\"->'attachments') = 'array'");
        });
        b.HasKey(x => x.Id);
        b.HasOne<ChatConversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Account>().WithMany().HasForeignKey(x => x.SenderAccountId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.SenderSide).HasMaxLength(10).IsRequired();
        b.Property(x => x.Text).HasColumnType("text").IsRequired();
        b.Property(x => x.Data).HasColumnType("jsonb").IsRequired();
        b.HasIndex(x => new { x.ConversationId, x.CreatedAt, x.Id }).IsDescending(false, true, true).IncludeProperties(x => x.SenderSide);
        b.HasIndex(x => new { x.ConversationId, x.SenderAccountId, x.ClientMessageId }).IsUnique();
    }
}
