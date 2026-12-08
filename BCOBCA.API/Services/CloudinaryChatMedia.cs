using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.DTOs;
using BCOBCA.BLL.Interfaces;

namespace BCOBCA.API.Services;

public sealed class CloudinaryChatMedia(HttpClient http, IConfiguration configuration) : IChatMediaTokens
{
    public const long MaxVideoBytes = 25 * 1024 * 1024;
    public const long MaxImageBytes = 5 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private sealed record Ticket(Guid Actor, Guid Conversation, Guid Client, long Expires, ChatStoredAttachment Attachment);
    private (string Cloud, string Key, string Secret) Settings()
    {
        var cloud = configuration["Cloudinary:CloudName"]; var key = configuration["Cloudinary:ApiKey"]; var secret = configuration["Cloudinary:ApiSecret"];
        if (cloud is null || !Regex.IsMatch(cloud, "^[A-Za-z0-9_-]{1,100}$") || string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(secret))
            throw new BusinessException("Dịch vụ gửi ảnh/video chưa được cấu hình", 503);
        return (cloud, key, secret);
    }
    private byte[] TokenKey()
    {
        var value = configuration["Jwt:SigningKey"];
        if (string.IsNullOrEmpty(value) || Encoding.UTF8.GetByteCount(value) < 32) throw new BusinessException("Dịch vụ tệp chưa sẵn sàng", 503);
        return Encoding.UTF8.GetBytes(value);
    }
    private byte[] Mac(string payload) => HMACSHA256.HashData(TokenKey(), Encoding.UTF8.GetBytes("chat-upload-v1|" + payload));
    public ChatStoredAttachment Verify(string token, Guid accountId, Guid conversationId, Guid clientMessageId)
    {
        try {
            if (token.Length > 16000) throw new FormatException();
            var parts = token.Split('.');
            if (parts.Length != 2 || !CryptographicOperations.FixedTimeEquals(Mac(parts[0]), Convert.FromBase64String(parts[1]))) throw new FormatException();
            var ticket = JsonSerializer.Deserialize<Ticket>(Convert.FromBase64String(parts[0]), Json) ?? throw new FormatException();
            if (ticket.Actor != accountId || ticket.Conversation != conversationId || ticket.Client != clientMessageId || ticket.Expires < DateTimeOffset.UtcNow.ToUnixTimeSeconds()) throw new FormatException();
            return ticket.Attachment;
        }
        catch (Exception e) when (e is FormatException or JsonException or ArgumentException) { throw new BusinessException("Tệp không hợp lệ hoặc đã hết hạn. Vui lòng chọn lại ảnh/video."); }
    }
    public ChatAttachmentDto Display(ChatStoredAttachment attachment)
    {
        var (cloud, key, secret) = Settings();
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var fields = new SortedDictionary<string, string>(StringComparer.Ordinal) {
            ["public_id"] = attachment.StorageKey, ["format"] = attachment.Format, ["type"] = "authenticated",
            ["timestamp"] = now.ToString(System.Globalization.CultureInfo.InvariantCulture), ["expires_at"] = (now + 3600).ToString(System.Globalization.CultureInfo.InvariantCulture)
        };
        // Cloudinary's private_download_url signs sorted parameters with the API secret.
        var signature = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(string.Join("&", fields.Select(p => p.Key + "=" + p.Value)) + secret))).ToLowerInvariant();
        fields["api_key"] = key; fields["signature"] = signature;
        var url = $"https://api.cloudinary.com/v1_1/{cloud}/{attachment.Type}/download?" + string.Join("&", fields.Select(p => Uri.EscapeDataString(p.Key) + "=" + Uri.EscapeDataString(p.Value)));
        return new(attachment.Id, attachment.Type, url, null, attachment.MimeType, attachment.FileName, attachment.SizeBytes, attachment.Width, attachment.Height, attachment.DurationMs);
    }
    private static (string Type, string Mime, string Format)? Detect(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) return ("image", "image/png", "png");
        if (bytes.StartsWith(new byte[] { 255, 216, 255 })) return ("image", "image/jpeg", "jpg");
        if (bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes.Slice(8, 4).SequenceEqual("WEBP"u8)) return ("image", "image/webp", "webp");
        if (bytes.Length >= 12 && bytes.Slice(4, 4).SequenceEqual("ftyp"u8)) return bytes.Slice(8, 4).SequenceEqual("qt  "u8) ? ("video", "video/quicktime", "mov") : ("video", "video/mp4", "mp4");
        if (bytes.StartsWith(new byte[] { 0x1a, 0x45, 0xdf, 0xa3 })) return ("video", "video/webm", "webm");
        return null;
    }
    public async Task<ChatUploadDto> UploadAsync(Guid actor, Guid conversation, Guid client, IFormFile file, CancellationToken ct)
    {
        if (client == Guid.Empty || file.Length <= 0) throw new BusinessException("Chọn ảnh hoặc video hợp lệ");
        if (file.Length > MaxVideoBytes) throw new BusinessException("Video tối đa 25 MB, ảnh tối đa 5 MB", 413);
        await using var buffer = new MemoryStream((int)file.Length);
        await file.CopyToAsync(buffer, ct);
        if (buffer.Length != file.Length) throw new BusinessException("Tệp tải lên không đầy đủ");
        var detected = Detect(buffer.GetBuffer().AsSpan(0, (int)buffer.Length)) ?? throw new BusinessException("Chỉ hỗ trợ ảnh JPG, PNG, WebP và video MP4, WebM");
        if (detected.Mime != file.ContentType || detected.Type == "image" && buffer.Length > MaxImageBytes) throw new BusinessException("Định dạng hoặc dung lượng tệp không hợp lệ");
        var (cloud, key, secret) = Settings();
        var attachmentId = Guid.NewGuid(); var publicId = $"bcobca/chat/{conversation:N}/{actor:N}/{attachmentId:N}";
        buffer.Position = 0;
        using var form = new MultipartFormDataContent(); using var content = new StreamContent(buffer);
        content.Headers.ContentType = new MediaTypeHeaderValue(detected.Mime);
        form.Add(content, "file", "media." + detected.Format); form.Add(new StringContent(publicId), "public_id"); form.Add(new StringContent("authenticated"), "type");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://api.cloudinary.com/v1_1/{cloud}/{detected.Type}/upload") { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(key + ":" + secret)));
        try {
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) throw new BusinessException("Chưa tải được ảnh/video, vui lòng thử lại", 502);
            using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var root = document.RootElement;
            if (root.GetProperty("public_id").GetString() != publicId || root.GetProperty("type").GetString() != "authenticated" || root.GetProperty("resource_type").GetString() != detected.Type)
                throw new JsonException();
            var format = root.GetProperty("format").GetString();
            if (format != detected.Format && !(detected.Format == "jpg" && format == "jpeg")) throw new JsonException();
            var width = root.GetProperty("width").GetInt32(); var height = root.GetProperty("height").GetInt32();
            if (width <= 0 || height <= 0 || (long)width * height > 100000000) throw new BusinessException("Kích thước ảnh/video không hợp lệ");
            long? duration = null;
            if (detected.Type == "video") {
                var seconds = root.GetProperty("duration").GetDouble();
                if (!double.IsFinite(seconds) || seconds <= 0 || seconds > 120) throw new BusinessException("Video phải ngắn hơn 2 phút");
                duration = (long)Math.Round(seconds * 1000);
            }
            var name = new string(Path.GetFileName(file.FileName).Where(c => !char.IsControl(c)).Take(150).ToArray());
            var attachment = new ChatStoredAttachment(attachmentId, detected.Type, publicId, format!, detected.Mime, name, buffer.Length, width, height, duration);
            var ticket = new Ticket(actor, conversation, client, DateTimeOffset.UtcNow.AddMinutes(30).ToUnixTimeSeconds(), attachment);
            var payload = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(ticket, Json));
            return new(payload + "." + Convert.ToBase64String(Mac(payload)), Display(attachment));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new BusinessException("Tải ảnh/video quá thời gian chờ, vui lòng thử lại", 504); }
        catch (HttpRequestException) { throw new BusinessException("Không kết nối được kho ảnh/video", 502); }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { throw new BusinessException("Kho media trả dữ liệu không hợp lệ", 502); }
    }
}
