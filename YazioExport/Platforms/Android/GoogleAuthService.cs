using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using YazioExport.Google.Auth;
using YazioExport.Google.Auth.Models;

namespace YazioExport.Platforms.Android;

internal class GoogleAuthService : IGoogleAuthService
{
    // Подставьте ваш Client ID для Android из Google Cloud Console
    private const string RedirectUri = $"{Constants.NamespacedFullClientId}:/oauth2redirect";
    private const string GoogleAccountsHost = "accounts.google.com";
    private const string GoogleOAuthHost = "oauth2.googleapis.com";
    private const string GoogleApisHost = "www.googleapis.com";
    private const string AuthEndpoint = $"https://{GoogleAccountsHost}/o/oauth2/v2/auth";
    private const string TokenEndpoint = $"https://{GoogleOAuthHost}/token";
    private const string RevokeEndpoint = $"https://{GoogleOAuthHost}/revoke";

    private const string Scope = $"https://{GoogleApisHost}/auth/drive.file";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    private readonly HttpClient _http = new();

    public async Task<string> GetAccessTokenAsync(CancellationToken ct = default)
    {
        var accessToken = await SecureStorage.Default.GetAsync("google_access_token");
        var expiresAtStr = await SecureStorage.Default.GetAsync("google_token_expires_at");

        if (!string.IsNullOrEmpty(accessToken) &&
            DateTimeOffset.TryParse(expiresAtStr, out var expiresAt) &&
            expiresAt > DateTimeOffset.UtcNow.AddMinutes(2))
        {
            return accessToken;
        }

        var refreshToken = await SecureStorage.Default.GetAsync("google_refresh_token");
        if (!string.IsNullOrEmpty(refreshToken))
        {
            var refreshed = await RefreshAccessTokenAsync(refreshToken, ct);
            if (refreshed is not null)
                return refreshed;
        }

        return await InteractiveLoginAsync(ct);
    }

    public async Task<string> InteractiveLoginAsync(CancellationToken ct = default)
    {
        // Генерируем PKCE code_verifier и code_challenge
        var codeVerifier = GenerateCodeVerifier();
        var codeChallenge = GenerateCodeChallenge(codeVerifier);

        var authUrl = $"{AuthEndpoint}" +
                         $"?client_id={Uri.EscapeDataString(Constants.FullClientId)}" +
                         $"&redirect_uri={Uri.EscapeDataString(RedirectUri)}" +
                         $"&response_type=code" +
                         $"&scope={Uri.EscapeDataString(Scope)}" +
                         $"&code_challenge={codeChallenge}" +
                         $"&code_challenge_method=S256" +
                         $"&access_type=offline" +
                         $"&prompt=consent";

        var authResult = await WebAuthenticator.Default.AuthenticateAsync(
            new Uri(authUrl),
            new Uri(RedirectUri));

        if (!authResult.Properties.TryGetValue("code", out var authCode) || string.IsNullOrEmpty(authCode))
            throw new InvalidOperationException("Google не вернул код авторизации.");

        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = Constants.FullClientId,
            ["code"] = authCode,
            ["code_verifier"] = codeVerifier,
            ["grant_type"] = "authorization_code",
            ["redirect_uri"] = RedirectUri
        });

        using var response = await _http.PostAsync(TokenEndpoint, form, ct);
        response.EnsureSuccessStatusCode();

        var token = await response.Content.ReadFromJsonAsync<GoogleTokenResponse>(JsonOptions, ct)
                    ?? throw new InvalidOperationException("Пустой ответ от Google OAuth.");

        await SaveTokensAsync(token);
        return token.AccessToken;
    }

    public async Task SignOutAsync(CancellationToken ct = default)
    {
        try
        {
            // Предпочтительно отзывать refresh_token — это автоматически аннулирует и связанный access_token
            var tokenToRevoke = await SecureStorage.Default.GetAsync("google_refresh_token")
                ?? await SecureStorage.Default.GetAsync("google_access_token");

            if (!string.IsNullOrEmpty(tokenToRevoke))
            {
                var form = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["token"] = tokenToRevoke
                });

                // Игнорируем ошибку сети при отзыве, чтобы локальный выход сработал даже офлайн
                using var _ = await _http.PostAsync(RevokeEndpoint, form, ct);
            }
        }
        catch
        {
            // Локальная очистка выполнится в любом случае
        }
        finally
        {
            SecureStorage.Default.Remove("google_access_token");
            SecureStorage.Default.Remove("google_refresh_token");
            SecureStorage.Default.Remove("google_token_expires_at");
        }
    }

    private async Task<string?> RefreshAccessTokenAsync(string refreshToken, CancellationToken ct)
    {
        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = Constants.FullClientId,
            ["refresh_token"] = refreshToken,
            ["grant_type"] = "refresh_token"
        });

        using var response = await _http.PostAsync(TokenEndpoint, form, ct);
        if (!response.IsSuccessStatusCode)
            return null;

        var token = await response.Content.ReadFromJsonAsync<GoogleTokenResponse>(JsonOptions, ct);
        if (token is null)
            return null;

        await SaveTokensAsync(token);
        return token.AccessToken;
    }

    private static async Task SaveTokensAsync(GoogleTokenResponse token)
    {
        await SecureStorage.Default.SetAsync("google_access_token", token.AccessToken);
        await SecureStorage.Default.SetAsync("google_token_expires_at",
            DateTimeOffset.UtcNow.AddSeconds(token.ExpiresIn).ToString("O"));

        if (!string.IsNullOrEmpty(token.RefreshToken))
            await SecureStorage.Default.SetAsync("google_refresh_token", token.RefreshToken);
    }

    private static string GenerateCodeVerifier()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static string GenerateCodeChallenge(string verifier)
    {
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(verifier));
        return Convert.ToBase64String(hash).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
