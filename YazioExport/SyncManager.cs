using System.Net;
using YazioExport.Google;
using YazioExport.Import;
using YazioExport.Import.Models;

namespace YazioExport;

internal sealed class SyncManager(IYazioService yazioService, IGoogleSheetsDirectService sheetsDirectService) : ISyncManager
{
    private readonly IYazioService _yazioService = yazioService;
    private readonly IGoogleSheetsDirectService _sheetsDirectService = sheetsDirectService;

    public Task<IReadOnlyCollection<DiaryExportRow>> SyncSingleDateAsync(DateOnly date, CancellationToken cancellationToken) =>
        SyncDateRangeAsync(date, date, progress: null, cancellationToken);

    public async Task<IReadOnlyCollection<DiaryExportRow>> SyncDateRangeAsync(
        DateOnly from,
        DateOnly to,
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        if (to < from)
            (from, to) = (to, from);

        string? googleRefresh = await SecureStorage.Default.GetAsync("google_refresh_token");
        if (string.IsNullOrEmpty(googleRefresh))
            throw new InvalidOperationException("Google-аккаунт не подключён. Выполните вход в настройках.");

        await EnsureYazioAuthorizedAsync(ct);

        var allRows = new List<DiaryExportRow>();
        int totalDays = to.DayNumber - from.DayNumber + 1;
        int current = 0;

        for (var date = from; date <= to; date = date.AddDays(1))
        {
            current++;
            progress?.Report($"Загрузка из Yazio: {date:dd.MM.yyyy} ({current}/{totalDays})...");

            List<DiaryExportRow> dayRows;
            try
            {
                dayRows = await _yazioService.GetParsedDiaryForDateAsync(date, ct);
            }
            catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
            {
                await RefreshOrReloginYazioAsync(ct);
                dayRows = await _yazioService.GetParsedDiaryForDateAsync(date, ct);
            }

            allRows.AddRange(dayRows);
        }

        if (allRows.Count == 0)
            return [];

        progress?.Report($"Сохранение {allRows.Count} записей в Google Таблицы...");

        var request = new SheetsUploadRequest(
            Rows: allRows,
            FolderPath: Preferences.Default.Get("google_drive_folder", "Yazio/Nutrition"),
            FileNameFormat: Preferences.Default.Get("google_file_format", "Yazio_{0:yyyy}"),
            SheetNameFormat: Preferences.Default.Get("google_sheet_format", "{0:yyyy-MM}")
        );

        await _sheetsDirectService.UploadRowsAsync(request, ct);

        Preferences.Default.Set("last_sync_time", DateTime.Now.ToString("dd.MM.yyyy HH:mm"));
        return allRows;
    }

    private async Task EnsureYazioAuthorizedAsync(CancellationToken ct)
    {
        string? access = await SecureStorage.Default.GetAsync("yazio_access_token");
        string? refresh = await SecureStorage.Default.GetAsync("yazio_refresh_token");

        if (!string.IsNullOrEmpty(access) && !string.IsNullOrEmpty(refresh))
        {
            _yazioService.SetSavedToken(new YazioTokenResponse(access, refresh, 3600));
            return;
        }

        await RefreshOrReloginYazioAsync(ct);
    }

    private async Task RefreshOrReloginYazioAsync(CancellationToken ct)
    {
        string? refresh = await SecureStorage.Default.GetAsync("yazio_refresh_token");
        if (!string.IsNullOrEmpty(refresh))
        {
            try
            {
                var refreshed = await _yazioService.RefreshTokenAsync(refresh, ct);
                await SaveYazioTokensAsync(refreshed);
                return;
            }
            catch
            {
                // Если refresh_token истёк — перелогинимся по паролю ниже
            }
        }

        string email = Preferences.Default.Get("yazio_email", string.Empty);
        string? password = await SecureStorage.Default.GetAsync("yazio_password");

        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
            throw new InvalidOperationException("Не заданы логин и пароль Yazio.");

        var token = await _yazioService.LoginAsync(email, password, ct);
        await SaveYazioTokensAsync(token);
    }

    private static async Task SaveYazioTokensAsync(YazioTokenResponse token)
    {
        await SecureStorage.Default.SetAsync("yazio_access_token", token.AccessToken);
        await SecureStorage.Default.SetAsync("yazio_refresh_token", token.RefreshToken);
    }
}