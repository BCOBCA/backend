namespace BCOBCA.BLL.Interfaces;

public sealed record GoogleIdentity(string Subject, string Email, string Name, string Picture);

public interface IGoogleIdentityVerifier
{
    Task<GoogleIdentity> VerifyAsync(string idToken, CancellationToken ct);
}
