using YazioExport.Import.Models;

namespace YazioExport.Import;

public interface IYazioService
{
    Task<YazioTokenResponse> LoginAsync(string email, string password, CancellationToken ct = default);

    Task<YazioTokenResponse> RefreshTokenAsync(string refreshToken, CancellationToken ct = default);

    void SetSavedToken(YazioTokenResponse token);

    Task<List<DiaryExportRow>> GetParsedDiaryForDateAsync(DateOnly date, CancellationToken ct = default);
}