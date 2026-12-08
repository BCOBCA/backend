using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;
using BCOBCA.BLL.Services;
using BCOBCA.DAL.Context;
using BCOBCA.DAL.Entities;
using BCOBCA.DAL.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BCOBCA.Tests;

public sealed class ShopChatTests
{
    private sealed class NoMedia : IChatMediaTokens
    {
        public ChatStoredAttachment Verify(string token, Guid actor, Guid conversation, Guid client) => throw new BusinessException("Invalid upload");
        public ChatAttachmentDto Display(ChatStoredAttachment value) => throw new InvalidOperationException();
    }
    [Fact]
    public async Task MessagingPersistsWithoutSequencesAndEnforcesOwnershipRetriesReadPointersAndCursors()
    {
        await SellerVerificationTests.WithDatabase(async options => {
            await using var db = new ApplicationDbContext(options);
            var buyer = new Account { Email = "chat-buyer@example.test", Role = "Customer", Status = 1 };
            var owner = new Account { Email = "chat-owner@example.test", Role = "Seller", Status = 1 };
            var stranger = new Account { Email = "chat-other@example.test", Role = "Customer", Status = 1 };
            var user = new User { AccountId = buyer.Id, FullName = "Buyer", ReferralCode = "CHATTEST", DateOfBirth = new(2000, 1, 1) };
            var shop = new Store { OwnerAccountId = owner.Id, Name = "Chat shop", Slug = "chat-shop", Status = 1, StoreType = 1 };
            db.AddRange(buyer, owner, stranger, user, shop, new StoreSettings { StoreId = shop.Id, AllowMessages = true });
            await db.SaveChangesAsync();
            var service = new ChatService(new CommerceStore(db), new NoMedia());
            async Task<Guid> ConcurrentOpen() {
                await using var context = new ApplicationDbContext(options);
                return (await new ChatService(new CommerceStore(context), new NoMedia()).OpenAsync(buyer.Id, shop.Id, default)).Id;
            }
            var concurrentOpens = await Task.WhenAll(ConcurrentOpen(), ConcurrentOpen());
            Assert.Single(concurrentOpens.Distinct());
            var opened = await service.OpenAsync(buyer.Id, shop.Id, default);
            Assert.Equal(opened.Id, (await service.OpenAsync(buyer.Id, shop.Id, default)).Id);
            Assert.Single(await db.Set<ChatConversation>().ToListAsync());
            var brand = new Brand { OwnerAccountId = owner.Id, Name = "Chat brand", Slug = "chat-brand", Status = 1 };
            var category = new Category { Name = "Chat category", Slug = "chat-category", IsActive = true };
            var otherShop = new Store { OwnerAccountId = owner.Id, Name = "Other shop", Slug = "other-shop", Status = 1, StoreType = 1 };
            var product = new Product { BrandId = brand.Id, CategoryId = category.Id, StoreId = shop.Id, Name = "Canvas bag", Slug = "canvas-bag", SKU = "CHAT1", Status = 1, BasePrice = 199000, SalePrice = 159000 };
            var foreignProduct = new Product { BrandId = brand.Id, CategoryId = category.Id, StoreId = otherShop.Id, Name = "Foreign bag", Slug = "foreign-bag", SKU = "CHAT2", Status = 1, BasePrice = 99000 };
            db.AddRange(brand, category, otherShop, product, foreignProduct, new StoreSettings { StoreId = otherShop.Id, AllowMessages = true });
            await db.SaveChangesAsync();
            var choices = await service.ChoicesAsync(buyer.Id, opened.Id, "product", new(PageSize: 1), default);
            Assert.Equal(product.Id, Assert.Single(choices.Items).Id);
            Assert.Equal(159000, choices.Items[0].Price);
            Assert.Empty((await service.ChoicesAsync(owner.Id, opened.Id, "product", new(Search: "Foreign"), default)).Items);
            Assert.Empty((await service.ChoicesAsync(buyer.Id, opened.Id, "order", new(), default)).Items);
            Assert.Empty((await service.ChoicesAsync(buyer.Id, opened.Id, "voucher", new(), default)).Items);
            await Assert.ThrowsAsync<BusinessException>(() => service.ChoicesAsync(stranger.Id, opened.Id, "product", new(), default));
            await Assert.ThrowsAsync<BusinessException>(() => service.ChoicesAsync(buyer.Id, opened.Id, "invalid", new(), default));
            await Assert.ThrowsAsync<BusinessException>(() => service.SendAsync(buyer.Id, opened.Id, new(Guid.NewGuid(), "", Context: new("product", foreignProduct.Id)), default));
            var input = new ChatSendInput(Guid.NewGuid(), "Xin chào shop");
            var first = await service.SendAsync(buyer.Id, opened.Id, input, default);
            Assert.Equal(first.Id, (await service.SendAsync(buyer.Id, opened.Id, input, default)).Id);
            Assert.Equal(409, (await Assert.ThrowsAsync<BusinessException>(() => service.SendAsync(buyer.Id, opened.Id, input with { Text = "Khác" }, default))).StatusCode);
            var reply = await service.SendAsync(owner.Id, opened.Id, new(Guid.NewGuid(), "Chào bạn"), default);
            var third = await service.SendAsync(buyer.Id, opened.Id, new(Guid.NewGuid(), "Tư vấn giúp mình"), default);
            Assert.True(first.CreatedAt < reply.CreatedAt && reply.CreatedAt < third.CreatedAt);
            var inbox = await service.InboxAsync(owner.Id, new(StoreId: shop.Id, Limit: 1), default);
            Assert.Equal(2, Assert.Single(inbox.Items).UnreadCount);
            Assert.Equal("Tư vấn giúp mình", inbox.Items[0].LastMessageText);
            Assert.Equal(1, (await service.InboxAsync(buyer.Id, new(), default)).Items[0].UnreadCount);
            var last = await service.MessagesAsync(buyer.Id, opened.Id, new(Limit: 2), default);
            Assert.Equal(new[] { reply.Id, third.Id }, last.Items.Select(m => m.Id)); Assert.True(last.HasMore);
            var older = await service.MessagesAsync(buyer.Id, opened.Id, new(BeforeId: reply.Id, Limit: 2), default);
            Assert.Equal(first.Id, Assert.Single(older.Items).Id); Assert.False(older.HasMore);
            var after = await service.MessagesAsync(buyer.Id, opened.Id, new(AfterId: first.Id), default);
            Assert.Equal(new[] { reply.Id, third.Id }, after.Items.Select(m => m.Id));
            await service.ReadAsync(owner.Id, opened.Id, new(third.Id), default);
            await service.ReadAsync(owner.Id, opened.Id, new(first.Id), default);
            Assert.Equal(0, (await service.InboxAsync(owner.Id, new(StoreId: shop.Id), default)).Items[0].UnreadCount);
            Assert.Equal(third.Id, (await service.ConversationAsync(buyer.Id, opened.Id, default)).OtherLastReadMessageId);
            Assert.Equal(404, (await Assert.ThrowsAsync<BusinessException>(() => service.MessagesAsync(stranger.Id, opened.Id, new(), default))).StatusCode);
            Assert.Equal(404, (await Assert.ThrowsAsync<BusinessException>(() => service.SendAsync(stranger.Id, opened.Id, new(Guid.NewGuid(), "No"), default))).StatusCode);
            Assert.Equal(404, (await Assert.ThrowsAsync<BusinessException>(() => service.InboxAsync(stranger.Id, new(StoreId: shop.Id), default))).StatusCode);
            Assert.Equal(422, (await Assert.ThrowsAsync<BusinessException>(() => service.SendAsync(buyer.Id, opened.Id, new(Guid.NewGuid(), " "), default))).StatusCode);
            var settings = await db.StoreSettings.SingleAsync(s => s.StoreId == shop.Id); settings.AllowMessages = false; await db.SaveChangesAsync();
            Assert.False((await service.ConversationAsync(buyer.Id, opened.Id, default)).CanSend);
            Assert.Equal(409, (await Assert.ThrowsAsync<BusinessException>(() => service.SendAsync(buyer.Id, opened.Id, new(Guid.NewGuid(), "Disabled"), default))).StatusCode);
            Assert.Equal(3, (await service.MessagesAsync(buyer.Id, opened.Id, new(), default)).Items.Count);
            settings.AllowMessages = true; await db.SaveChangesAsync();
            async Task<ChatMessageDto> ConcurrentSend(Guid clientId) {
                await using var context = new ApplicationDbContext(options);
                return await new ChatService(new CommerceStore(context), new NoMedia()).SendAsync(buyer.Id, opened.Id, new(clientId, "Concurrent"), default);
            }
            var retryKey = Guid.NewGuid();
            var retries = await Task.WhenAll(ConcurrentSend(retryKey), ConcurrentSend(retryKey));
            Assert.Equal(retries[0].Id, retries[1].Id);
            var parallel = await Task.WhenAll(ConcurrentSend(Guid.NewGuid()), ConcurrentSend(Guid.NewGuid()));
            Assert.Equal(2, parallel.Select(m => m.CreatedAt).Distinct().Count());
            Assert.Equal(6, await db.Set<ChatMessage>().CountAsync(m => m.ConversationId == opened.Id));
            var shared = await service.SendAsync(buyer.Id, opened.Id, new(Guid.NewGuid(), "", Context: new("product", product.Id)), default);
            Assert.Equal(product.Name, shared.Context!.Name);
            var foreignConversation = await service.OpenAsync(buyer.Id, otherShop.Id, default);
            var foreignMessage = await service.SendAsync(buyer.Id, foreignConversation.Id, new(Guid.NewGuid(), "Other conversation"), default);
            await Assert.ThrowsAsync<BusinessException>(() => service.ReadAsync(buyer.Id, opened.Id, new(foreignMessage.Id), default));
            await Assert.ThrowsAsync<BusinessException>(() => service.MessagesAsync(buyer.Id, opened.Id, new(BeforeId: foreignMessage.Id), default));
            var tied = DateTimeOffset.UtcNow.AddDays(-1);
            await db.Set<ChatMessage>().Where(m => m.ConversationId == opened.Id).ExecuteUpdateAsync(s => s.SetProperty(m => m.CreatedAt, tied));
            var ties = await service.MessagesAsync(buyer.Id, opened.Id, new(Limit: 3), default);
            var tieOlder = await service.MessagesAsync(buyer.Id, opened.Id, new(BeforeId: ties.Items[0].Id, Limit: 100), default);
            Assert.Equal(7, ties.Items.Concat(tieOlder.Items).Select(m => m.Id).Distinct().Count());
            Assert.DoesNotContain(db.Model.FindEntityType(typeof(ChatMessage))!.GetProperties(), p => p.Name == "Sequence");
            Assert.Equal("jsonb", db.Model.FindEntityType(typeof(ChatMessage))!.FindProperty("Data")!.GetColumnType());
        });
    }
}
