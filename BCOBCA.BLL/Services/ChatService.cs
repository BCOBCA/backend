using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BCOBCA.BLL.Services;

public sealed partial class ChatService(ICommerceStore store, IChatMediaTokens media)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private IQueryable<ChatMessage> Messages(Guid id) => store.Set<ChatMessage>().AsNoTracking().Where(m => m.ConversationId == id);
    private sealed record Access(Guid Id, Guid StoreId, Guid BuyerUserId, string Side, bool CanSend);

    private async Task ActiveAccount(Guid actor, CancellationToken ct)
    {
        if (!await store.Set<Account>().AnyAsync(a => a.Id == actor && a.Status == 1 && !a.IsDeleted, ct))
            throw new BusinessException("Tài khoản không hoạt động", 403);
    }
    private async Task<Access> GetAccess(Guid actor, Guid id, CancellationToken ct)
    {
        await ActiveAccount(actor, ct);
        return await (from c in store.Set<ChatConversation>().AsNoTracking()
            join u in store.Set<User>().IgnoreQueryFilters() on c.BuyerUserId equals u.Id
            join s in store.Set<Store>().IgnoreQueryFilters() on c.StoreId equals s.Id
            where c.Id == id && (u.AccountId == actor && !u.IsDeleted || s.OwnerAccountId == actor)
            select new Access(c.Id, s.Id, u.Id, s.OwnerAccountId == actor ? "SHOP" : "BUYER",
                s.Status == 1 && s.DeletedAt == null && !u.IsDeleted
                && store.Set<Account>().Any(a => a.Id == u.AccountId && a.Status == 1 && !a.IsDeleted)
                && store.Set<StoreSettings>().Any(settings => settings.StoreId == s.Id && settings.AllowMessages)))
            .SingleOrDefaultAsync(ct) ?? throw new BusinessException("Không tìm thấy cuộc trò chuyện", 404);
    }
    public async Task RequireSendAccessAsync(Guid actor, Guid id, CancellationToken ct)
    {
        if (!(await GetAccess(actor, id, ct)).CanSend) throw new BusinessException("Shop hiện không nhận tin nhắn", 409);
    }
    public async Task<ChatConversationDto> OpenAsync(Guid actor, Guid storeId, CancellationToken ct)
    {
        await ActiveAccount(actor, ct);
        var buyer = await store.Set<User>().Where(u => u.AccountId == actor && !u.IsDeleted).Select(u => (Guid?)u.Id).SingleOrDefaultAsync(ct)
            ?? throw new BusinessException("Không tìm thấy hồ sơ khách hàng", 404);
        var shop = await store.Set<Store>().AsNoTracking().SingleOrDefaultAsync(s => s.Id == storeId && s.StoreType == 1 && s.DeletedAt == null && s.Status == 1, ct)
            ?? throw new BusinessException("Không tìm thấy cửa hàng", 404);
        if (shop.OwnerAccountId == actor) throw new BusinessException("Không thể nhắn tin với cửa hàng của chính mình");
        if (!await store.Set<StoreSettings>().AnyAsync(s => s.StoreId == storeId && s.AllowMessages, ct)) throw new BusinessException("Shop hiện không nhận tin nhắn", 409);
        // Serialize only concurrent opens by this buyer, including opens from another device.
        await using var tx = await store.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);
        await store.Set<User>().FromSqlInterpolated($"SELECT * FROM \"Users\" WHERE \"Id\" = {buyer} FOR UPDATE").SingleAsync(ct);
        var conversation = await store.Set<ChatConversation>().SingleOrDefaultAsync(c => c.BuyerUserId == buyer && c.StoreId == storeId, ct);
        if (conversation is null) { conversation = new() { BuyerUserId = buyer, StoreId = storeId }; store.Set<ChatConversation>().Add(conversation); await store.SaveChangesAsync(ct); }
        await tx.CommitAsync(ct);
        return await ConversationAsync(actor, conversation.Id, ct);
    }

    private IQueryable<ChatConversationDto> InboxQuery(Guid actor, Guid? shopId)
    {
        var side = shopId.HasValue ? "SHOP" : "BUYER";
        return from c in store.Set<ChatConversation>().AsNoTracking()
            join u in store.Set<User>().IgnoreQueryFilters() on c.BuyerUserId equals u.Id
            join s in store.Set<Store>().IgnoreQueryFilters() on c.StoreId equals s.Id
            where shopId != null ? c.StoreId == shopId && s.OwnerAccountId == actor : u.AccountId == actor && !u.IsDeleted
            select new ChatConversationDto {
                Id = c.Id, BuyerUserId = u.Id, StoreId = s.Id, BuyerName = u.FullName, BuyerAvatarUrl = u.AvatarUrl,
                StoreName = s.Name, StoreSlug = s.Slug, StoreLogoUrl = s.LogoUrl, IsVerified = s.IsVerified, Side = side,
                CanSend = s.Status == 1 && s.DeletedAt == null && !u.IsDeleted
                    && store.Set<Account>().Any(a => a.Id == u.AccountId && a.Status == 1 && !a.IsDeleted)
                    && store.Set<StoreSettings>().Any(settings => settings.StoreId == s.Id && settings.AllowMessages),
                LastMessageText = store.Set<ChatMessage>().Where(m => m.ConversationId == c.Id).OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id)
                    .Select(m => m.Text != "" ? m.Text : "Đã gửi nội dung đính kèm").FirstOrDefault() ?? "",
                LastMessageAt = store.Set<ChatMessage>().Where(m => m.ConversationId == c.Id).Select(m => (DateTimeOffset?)m.CreatedAt).Max() ?? c.CreatedAt,
                UnreadCount = store.Set<ChatMessage>().Count(m => m.ConversationId == c.Id && m.SenderSide != side
                    && ((shopId != null ? c.ShopLastReadMessageId : c.BuyerLastReadMessageId) == null
                        || store.Set<ChatMessage>().Any(r => r.Id == (shopId != null ? c.ShopLastReadMessageId : c.BuyerLastReadMessageId)
                            && EF.Functions.GreaterThan(ValueTuple.Create(m.CreatedAt, m.Id), ValueTuple.Create(r.CreatedAt, r.Id))))),
                OtherLastReadMessageId = shopId != null ? c.BuyerLastReadMessageId : c.ShopLastReadMessageId,
                OtherLastReadAt = store.Set<ChatMessage>().Where(m => m.Id == (shopId != null ? c.BuyerLastReadMessageId : c.ShopLastReadMessageId)).Select(m => (DateTimeOffset?)m.CreatedAt).FirstOrDefault()
            };
    }
    public async Task<ChatConversationDto> ConversationAsync(Guid actor, Guid id, CancellationToken ct)
    {
        var access = await GetAccess(actor, id, ct);
        return await InboxQuery(actor, access.Side == "SHOP" ? access.StoreId : null).SingleAsync(c => c.Id == id, ct);
    }
    private sealed record InboxCursor(DateTimeOffset At, Guid Id);
    public async Task<ChatInboxDto> InboxAsync(Guid actor, ChatInboxQuery query, CancellationToken ct)
    {
        await ActiveAccount(actor, ct);
        if (query.Limit is < 1 or > 50 || query.Search?.Length > 100) throw new BusinessException("Bộ lọc cuộc trò chuyện không hợp lệ");
        if (query.StoreId is Guid shop && !await store.Set<Store>().AnyAsync(s => s.Id == shop && s.OwnerAccountId == actor, ct)) throw new BusinessException("Không tìm thấy cửa hàng", 404);
        var source = InboxQuery(actor, query.StoreId);
        if (!string.IsNullOrWhiteSpace(query.Search)) {
            var search = "%" + query.Search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            source = source.Where(c => EF.Functions.ILike(query.StoreId.HasValue ? c.BuyerName : c.StoreName, search));
        }
        if (query.Cursor is not null) {
            InboxCursor cursor;
            try { if (query.Cursor.Length > 512) throw new FormatException(); cursor = JsonSerializer.Deserialize<InboxCursor>(Convert.FromBase64String(query.Cursor), Json) ?? throw new FormatException(); }
            catch (Exception e) when (e is JsonException or FormatException) { throw new BusinessException("Mốc phân trang không hợp lệ"); }
            source = source.Where(c => EF.Functions.LessThan(ValueTuple.Create(c.LastMessageAt, c.Id), ValueTuple.Create(cursor.At, cursor.Id)));
        }
        var rows = await source.OrderByDescending(c => c.LastMessageAt).ThenByDescending(c => c.Id).Take(query.Limit + 1).ToListAsync(ct);
        var items = rows.Take(query.Limit).ToArray();
        var next = rows.Count > query.Limit ? Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(new InboxCursor(items[^1].LastMessageAt, items[^1].Id), Json)) : null;
        return new(items, next);
    }

    private ChatMessageDto Display(ChatMessage message)
    {
        var data = JsonSerializer.Deserialize<ChatStoredData>(message.Data, Json) ?? throw new InvalidOperationException("Invalid stored chat data");
        return new(message.Id, message.ConversationId, message.SenderSide, message.ClientMessageId, message.Text,
            data.Attachments.Select(media.Display).ToArray(), data.Context, message.CreatedAt);
    }
}
