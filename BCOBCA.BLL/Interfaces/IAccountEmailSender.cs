namespace BCOBCA.BLL.Interfaces;

public interface IAccountEmailSender
{
    void RequireConfiguration();
    Task SendAsync(string recipient, string subject, string body, CancellationToken ct);
}
