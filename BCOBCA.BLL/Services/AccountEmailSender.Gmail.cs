using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using BCOBCA.BLL.Common;

namespace BCOBCA.BLL.Services;

public sealed partial class AccountEmailSender
{
    private async Task SendGmailAsync(string recipient, string subject, string body, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(recipient) || recipient.Any(char.IsControl) || !MailAddress.TryCreate(recipient, out var to)
            || string.IsNullOrWhiteSpace(subject) || subject.Length > 998 || subject.Any(char.IsControl))
            throw new BusinessException("Thông tin gửi email không hợp lệ", 400);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        var token = deadline.Token;

        using var authorization = new HttpRequestMessage(HttpMethod.Post, "https://oauth2.googleapis.com/token")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> {
                ["client_id"] = config["Email:Gmail:ClientId"]!, ["client_secret"] = config["Email:Gmail:ClientSecret"]!,
                ["refresh_token"] = config["Email:Gmail:RefreshToken"]!, ["grant_type"] = "refresh_token"
            })
        };
        using var authorizationResponse = await client.SendAsync(authorization, token);
        if (!authorizationResponse.IsSuccessStatusCode) throw new BusinessException("Không thể gửi email lúc này. Vui lòng thử lại sau", 503);
        using var authorizationData = await JsonDocument.ParseAsync(await authorizationResponse.Content.ReadAsStreamAsync(token), cancellationToken: token);
        var payload = authorizationData.RootElement;
        if (payload.ValueKind != JsonValueKind.Object || !payload.TryGetProperty("access_token", out var access) || access.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(access.GetString()) || access.GetString()!.Length > 16384 || access.GetString()!.Any(c => c <= 32 || c >= 127)
            || !payload.TryGetProperty("token_type", out var tokenType) || tokenType.ValueKind != JsonValueKind.String
            || !string.Equals(tokenType.GetString(), "Bearer", StringComparison.OrdinalIgnoreCase))
            throw new BusinessException("Không thể xác nhận quyền gửi email. Vui lòng thử lại sau", 503);

        var from = new MailAddress(config["Email:From"]!);
        var sender = string.IsNullOrEmpty(from.DisplayName) ? from.Address : $"{GmailHeader(from.DisplayName)} <{from.Address}>";
        var mime = $"From: {sender}\r\nTo: {to.Address}\r\nDate: {DateTimeOffset.UtcNow.ToString("ddd, dd MMM yyyy HH:mm:ss +0000", CultureInfo.InvariantCulture)}\r\n"
            + $"Subject: {GmailHeader(subject)}\r\nMIME-Version: 1.0\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Transfer-Encoding: base64\r\n\r\n"
            + Convert.ToBase64String(Encoding.UTF8.GetBytes(body), Base64FormattingOptions.InsertLineBreaks);
        var raw = Convert.ToBase64String(Encoding.UTF8.GetBytes(mime)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://gmail.googleapis.com/gmail/v1/users/me/messages/send");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access.GetString());
        request.Content = JsonContent.Create(new { raw });
        using var response = await client.SendAsync(request, token);
        if (!response.IsSuccessStatusCode) throw new BusinessException("Không thể gửi email lúc này. Vui lòng thử lại sau", 503);
        using var data = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(token), cancellationToken: token);
        if (data.RootElement.ValueKind != JsonValueKind.Object || !data.RootElement.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(id.GetString()) || id.GetString()!.Length > 256 || id.GetString()!.Any(char.IsControl))
            throw new BusinessException("Không thể xác nhận email đã gửi. Vui lòng thử lại sau", 503);
    }

    private static string GmailHeader(string value)
    {
        // RFC 2047 encoded words must fit 75 characters without splitting UTF-8 codepoints.
        var words = new List<string>(); var part = new StringBuilder(); var bytes = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            if (bytes + rune.Utf8SequenceLength > 42)
            {
                words.Add("=?UTF-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(part.ToString())) + "?=");
                part.Clear(); bytes = 0;
            }
            part.Append(rune); bytes += rune.Utf8SequenceLength;
        }
        if (part.Length > 0) words.Add("=?UTF-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(part.ToString())) + "?=");
        return string.Join("\r\n ", words);
    }
}
