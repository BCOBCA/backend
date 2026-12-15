using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Text.Json;
using BCOBCA.BLL.Common;
using BCOBCA.BLL.Interfaces;
using Microsoft.Extensions.Configuration;

namespace BCOBCA.BLL.Services;

public sealed partial class AccountEmailSender(HttpClient client, IConfiguration config) : IAccountEmailSender
{
    private bool Gmail => string.Equals(config["Email:Provider"], "Gmail", StringComparison.OrdinalIgnoreCase);
    private bool Resend => string.Equals(config["Email:Provider"], "Resend", StringComparison.OrdinalIgnoreCase);
    public void RequireConfiguration()
    {
        if (Gmail)
        {
            if (!MailAddress.TryCreate(config["Email:From"], out _) || config["Email:From"]!.Any(char.IsControl)
                || string.IsNullOrWhiteSpace(config["Email:Gmail:ClientId"]) || string.IsNullOrWhiteSpace(config["Email:Gmail:ClientSecret"])
                || string.IsNullOrWhiteSpace(config["Email:Gmail:RefreshToken"]))
                throw new BusinessException("Dịch vụ email chưa được cấu hình", 503);
        }
        else if (Resend)
        {
            if (string.IsNullOrWhiteSpace(config["Email:ResendApiKey"]) || !MailAddress.TryCreate(config["Email:From"], out _)
                || config["Email:From"]!.Any(char.IsControl))
                throw new BusinessException("Dịch vụ email chưa được cấu hình", 503);
        }
        else if ((!string.IsNullOrEmpty(config["Email:Provider"]) && !string.Equals(config["Email:Provider"], "Smtp", StringComparison.OrdinalIgnoreCase))
            || string.IsNullOrWhiteSpace(config["Smtp:Host"]) || !MailAddress.TryCreate(config["Smtp:From"], out _) || config.GetValue<int>("Smtp:Port") is <= 0 or > 65535)
            throw new BusinessException("Dịch vụ email chưa được cấu hình", 503);
    }

    public async Task SendAsync(string recipient, string subject, string body, CancellationToken ct)
    {
        RequireConfiguration();
        try
        {
            if (Gmail) { await SendGmailAsync(recipient, subject, body, ct); return; }
            if (Resend)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.resend.com/emails");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config["Email:ResendApiKey"]);
                request.Content = JsonContent.Create(new { from = config["Email:From"], to = new[] { recipient }, subject, text = body });
                using var response = await client.SendAsync(request, ct);
                if (!response.IsSuccessStatusCode) throw new BusinessException("Không thể gửi email lúc này. Vui lòng thử lại sau", 503);
                using var data = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
                if (data.RootElement.ValueKind != JsonValueKind.Object || !data.RootElement.TryGetProperty("id", out var id)
                    || id.ValueKind != JsonValueKind.String || !Guid.TryParse(id.GetString(), out _))
                    throw new BusinessException("Không thể xác nhận email đã gửi. Vui lòng thử lại sau", 503);
                return;
            }
            using var mail = new MailMessage(config["Smtp:From"]!, recipient) { Subject = subject, Body = body, IsBodyHtml = false };
            using var smtp = new SmtpClient(config["Smtp:Host"], config.GetValue<int>("Smtp:Port")) { EnableSsl = config.GetValue<bool>("Smtp:EnableSsl") };
            if (!string.IsNullOrWhiteSpace(config["Smtp:Username"])) smtp.Credentials = new NetworkCredential(config["Smtp:Username"], config["Smtp:Password"]);
            await smtp.SendMailAsync(mail, ct);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new BusinessException("Gửi email quá thời gian chờ. Vui lòng thử lại sau", 503); }
        catch (Exception ex) when (ex is SmtpException or HttpRequestException or JsonException)
        { throw new BusinessException("Không thể gửi email lúc này. Vui lòng thử lại sau", 503); }
    }
}
