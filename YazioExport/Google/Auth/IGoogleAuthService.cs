namespace YazioExport.Google.Auth;

public interface IGoogleAuthService
{
    Task<string> GetAccessTokenAsync(CancellationToken ct = default);
    Task<string> InteractiveLoginAsync(CancellationToken ct = default);
    Task SignOutAsync(CancellationToken ct = default);
}
