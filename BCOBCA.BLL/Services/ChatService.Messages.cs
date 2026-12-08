using System.Security.Cryptography;
using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.DAL.Entities;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class ChatService
{
    public async Task<ChatAttachmentDto> AttachmentAsync(Guid actor, Guid messageId, Guid attachmentId, CancellationToken ct)
    {
        var conversation = await store.Set<ChatMessage>().Where(m => m.Id == messageId).Select(m => (Guid?)m.ConversationId).SingleOrDefaultAsync(ct)
            ?? throw new BusinessException("Không tìm thấy tệp", 404);
        await GetAccess(actor, conversation, ct);
        var message = await Messages(conversation).SingleAsync(m => m.Id == messageId, ct);
        var data = JsonSerializer.Deserialize<ChatStoredData>(message.Data, Json)!;
        var attachment = data.Attachments.SingleOrDefault(a => a.Id == attachmentId) ?? throw new BusinessException("Không tìm thấy tệp", 404);
        return media.Display(attachment);
    }
    public async Task<ChatMessagesDto> MessagesAsync(Guid actor, Guid id, ChatMessagesQuery query, CancellationToken ct)
    {
        await GetAccess(actor, id, ct);
        if (query.Limit is < 1 or > 100 || query.BeforeId != null && query.AfterId != null) throw new BusinessException("Mốc tin nhắn không hợp lệ");
        var source = Messages(id);
        if ((query.BeforeId ?? query.AfterId) is Guid anchor) {
            var cursor = await Messages(id).SingleOrDefaultAsync(m => m.Id == anchor, ct) ?? throw new BusinessException("Không tìm thấy tin nhắn mốc", 404);
            source = query.BeforeId != null
                ? source.Where(m => EF.Functions.LessThan(ValueTuple.Create(m.CreatedAt, m.Id), ValueTuple.Create(cursor.CreatedAt, cursor.Id)))
                : source.Where(m => EF.Functions.GreaterThan(ValueTuple.Create(m.CreatedAt, m.Id), ValueTuple.Create(cursor.CreatedAt, cursor.Id)));
        }
        var rows = query.AfterId != null
            ? await source.OrderBy(m => m.CreatedAt).ThenBy(m => m.Id).Take(query.Limit + 1).ToListAsync(ct)
            : await source.OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id).Take(query.Limit + 1).ToListAsync(ct);
        var more = rows.Count > query.Limit;
        var items = rows.Take(query.Limit).ToArray();
        if (query.AfterId == null) Array.Reverse(items);
        return new(items.Select(Display).ToArray(), more && query.AfterId == null ? items[0].Id : null, more);
    }

    public async Task<ChatMessageDto> SendAsync(Guid actor, Guid id, ChatSendInput input, CancellationToken ct)
    {
        var access = await GetAccess(actor, id, ct);
        if (input.ClientMessageId == Guid.Empty || input.Text is null || input.Text.Length > 4000 || input.AttachmentTokens?.Count > 6
            || input.AttachmentTokens?.Any(t => t is null || t.Length > 16000) == true) throw new BusinessException("Nội dung tin nhắn không hợp lệ");
        var text = input.Text.Trim();
        var tokens = input.AttachmentTokens?.ToArray() ?? [];
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { text, tokens, input.Context }, Json)));
        await using var tx = await store.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);
        await store.Set<ChatConversation>().FromSqlInterpolated($"SELECT * FROM \"ChatConversations\" WHERE \"Id\" = {id} FOR UPDATE").SingleAsync(ct);
        var existing = await Messages(id).SingleOrDefaultAsync(m => m.SenderAccountId == actor && m.ClientMessageId == input.ClientMessageId, ct);
        if (existing is not null) {
            var previous = JsonSerializer.Deserialize<ChatStoredData>(existing.Data, Json)!;
            if (previous.RequestHash != hash) throw new BusinessException("Mã gửi này đã được dùng cho nội dung khác", 409);
            await tx.CommitAsync(ct); return Display(existing);
        }
        // Retries above remain readable even if the shop stopped accepting new messages.
        await RequireSendAccessAsync(actor, id, ct);
        var attachments = tokens.Select(t => media.Verify(t, actor, id, input.ClientMessageId)).ToArray();
        if (attachments.Select(a => a.Id).Distinct().Count() != attachments.Length) throw new BusinessException("Tệp đính kèm bị trùng");
        var context = await ContextAsync(access, input.Context, ct);
        if (text.Length == 0 && attachments.Length == 0 && context is null) throw new BusinessException("Nhập tin nhắn hoặc chọn nội dung gửi");
        var last = await Messages(id).OrderByDescending(m => m.CreatedAt).Select(m => (DateTimeOffset?)m.CreatedAt).FirstOrDefaultAsync(ct);
        // PostgreSQL stores microseconds. Allocate the time after taking the row lock so cursor reads cannot miss a late commit.
        var now = DateTimeOffset.UtcNow; now = new DateTimeOffset(now.Ticks - now.Ticks % 10, TimeSpan.Zero);
        if (last >= now) now = last.Value.AddTicks(10);
        var message = new ChatMessage { ConversationId = id, SenderAccountId = actor, SenderSide = access.Side, ClientMessageId = input.ClientMessageId, Text = text, CreatedAt = now };
        attachments = attachments.Select(a => a with { Url = $"/api/chat/messages/{message.Id}/attachments/{a.Id}" }).ToArray();
        message.Data = JsonSerializer.Serialize(new ChatStoredData(1, attachments, context, hash), Json);
        store.Set<ChatMessage>().Add(message); await store.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Display(message);
    }

    public async Task ReadAsync(Guid actor, Guid id, ChatReadInput input, CancellationToken ct)
    {
        var access = await GetAccess(actor, id, ct);
        var target = await Messages(id).SingleOrDefaultAsync(m => m.Id == input.MessageId, ct) ?? throw new BusinessException("Không tìm thấy tin nhắn", 404);
        await using var tx = await store.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);
        var conversation = await store.Set<ChatConversation>().FromSqlInterpolated($"SELECT * FROM \"ChatConversations\" WHERE \"Id\" = {id} FOR UPDATE").SingleAsync(ct);
        // A prior call may have left this entity tracked; refresh its read pointers under the lock.
        await store.ReloadAsync(conversation, ct);
        var previousId = access.Side == "BUYER" ? conversation.BuyerLastReadMessageId : conversation.ShopLastReadMessageId;
        var newer = previousId == null || await Messages(id).AnyAsync(m => m.Id == previousId && EF.Functions.LessThan(ValueTuple.Create(m.CreatedAt, m.Id), ValueTuple.Create(target.CreatedAt, target.Id)), ct);
        if (newer) {
            if (access.Side == "BUYER") conversation.BuyerLastReadMessageId = target.Id; else conversation.ShopLastReadMessageId = target.Id;
            await store.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
    }

    private async Task<ChatContextDto?> ContextAsync(Access access, ChatContextInput? input, CancellationToken ct)
    {
        if (input is null) return null;
        if (input.Type == "product") {
            var product = await ProductCatalogScope.Available(store).Where(p => p.Id == input.Id && p.StoreId == access.StoreId && !p.IsDeleted)
                .Select(p => new ChatContextDto("product", p.Id, p.Name,
                    store.Set<ProductImage>().Where(i => i.ProductId == p.Id).OrderByDescending(i => i.IsPrimary).ThenBy(i => i.SortOrder).Select(i => i.ImageUrl).FirstOrDefault() ?? "",
                    store.Set<ProductVariant>().Where(v => v.ProductId == p.Id && v.IsActive).Select(v => (decimal?)(v.SalePrice ?? v.Price)).Min() ?? p.SalePrice ?? p.BasePrice, p.BasePrice, null, null)).SingleOrDefaultAsync(ct);
            return product ?? throw new BusinessException("Sản phẩm không thuộc cửa hàng hoặc không còn hiển thị");
        }
        if (input.Type == "order") {
            var order = await store.Set<Order>().AsNoTracking().Where(o => o.Id == input.Id && o.UserId == access.BuyerUserId
                && store.Set<OrderItem>().Any(i => i.OrderId == o.Id && i.StoreId == access.StoreId))
                .Select(o => new ChatContextDto("order", o.Id, "Đơn hàng " + o.OrderCode, "", o.TotalAmount, null, o.OrderCode, o.Status)).SingleOrDefaultAsync(ct);
            return order ?? throw new BusinessException("Đơn hàng không thuộc khách hàng và cửa hàng này");
        }
        if (input.Type == "voucher") {
            var now = DateTimeOffset.UtcNow;
            var voucher = await store.Set<Voucher>().Where(v => v.Id == input.Id && v.StoreId == access.StoreId && v.RewardOwnerUserId == null && v.ReferralRewardGrantId == null
                && v.Status == "ACTIVE" && v.StartsAt <= now && v.ExpiresAt > now)
                .Select(v => new ChatContextDto("voucher", v.Id, "Voucher " + v.Code, "", null, null, v.Code, null)).SingleOrDefaultAsync(ct);
            return voucher ?? throw new BusinessException("Voucher không thuộc cửa hàng hoặc không còn hiển thị");
        }
        throw new BusinessException("Loại nội dung gửi không hợp lệ");
    }
}
