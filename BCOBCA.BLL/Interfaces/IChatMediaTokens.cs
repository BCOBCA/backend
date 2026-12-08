using BCOBCA.BLL.DTOs;

namespace BCOBCA.BLL.Interfaces;

public interface IChatMediaTokens
{
    ChatStoredAttachment Verify(string token, Guid accountId, Guid conversationId, Guid clientMessageId);
    ChatAttachmentDto Display(ChatStoredAttachment attachment);
}
