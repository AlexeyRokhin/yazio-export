using System.Net;
using YazioExport.Import;
using YazioExport.Import.Models;

namespace YazioExport;

internal sealed class SyncService(IYazioService yazioService) : ISyncService
{
    private readonly IYazioService _yazioService = yazioService;
    private readonly HttpClient _webhookClient = new();

    public async Task<IReadOnlyCollection<DiaryExportRow>> Sync(DateOnly date, CancellationToken cancellationToken)
    {
        var sheetUrl = Preferences.Default.Get("google_sheet_webhook_url", string.Empty);
        if (string.IsNullOrWhiteSpace(sheetUrl))
            return [];

        await EnsureAuthorizedAsync();

        var rows = await _yazioService.GetParsedDiaryForDateAsync(date, cancellationToken);

        if (rows.Count == 0)
        {
            return [];
        }

        using var response = await _webhookClient.PostAsJsonAsync(sheetUrl, rows, cancellationToken);
        response.EnsureSuccessStatusCode();

        var nowStr = DateTime.Now.ToString("dd.MM.yyyy HH:mm");
        Preferences.Default.Set("last_sync_time", nowStr);

        return rows;
    }

    public async Task<int> SyncDateRangeAsync(
        DateOnly from,
        DateOnly to,
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        if (to < from)
            (from, to) = (to, from);

        var sheetUrl = Preferences.Default.Get("google_sheet_webhook_url", string.Empty);
        if (string.IsNullOrWhiteSpace(sheetUrl))
            throw new InvalidOperationException("URL Google Таблицы не настроен.");

        await EnsureAuthorizedAsync();

        var allRows = new List<DiaryExportRow>();
        var totalDays = to.DayNumber - from.DayNumber + 1;
        var current = 0;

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
                await RefreshOrReloginAsync(ct);
                dayRows = await _yazioService.GetParsedDiaryForDateAsync(date, ct);
            }

            allRows.AddRange(dayRows);
        }

        if (allRows.Count == 0)
            return 0;

        progress?.Report($"Отправка {allRows.Count} записей в Google Таблицу...");

        using var response = await _webhookClient.PostAsJsonAsync(sheetUrl, allRows, ct);
        response.EnsureSuccessStatusCode();

        Preferences.Default.Set("last_sync_time", DateTime.Now.ToString("dd.MM.yyyy HH:mm"));
        return allRows.Count;
    }

    private async Task EnsureAuthorizedAsync()
    {
        var access = await SecureStorage.Default.GetAsync("yazio_access_token");
        var refresh = await SecureStorage.Default.GetAsync("yazio_refresh_token");

        if (!string.IsNullOrEmpty(access) && !string.IsNullOrEmpty(refresh))
        {
            _yazioService.SetSavedToken(new YazioTokenResponse(access, refresh, 3600));
            return;
        }

        var email = Preferences.Default.Get("yazio_email", string.Empty);
        var password = await SecureStorage.Default.GetAsync("yazio_password");

        if (!string.IsNullOrEmpty(email) && !string.IsNullOrEmpty(password))
        {
            var token = await _yazioService.LoginAsync(email, password);
            await SecureStorage.Default.SetAsync("yazio_access_token", token.AccessToken);
            await SecureStorage.Default.SetAsync("yazio_refresh_token", token.RefreshToken);
        }
    }

    private async Task RefreshOrReloginAsync(CancellationToken ct)
    {
        var refresh = await SecureStorage.Default.GetAsync("yazio_refresh_token");
        if (!string.IsNullOrEmpty(refresh))
        {
            try
            {
                var refreshed = await _yazioService.RefreshTokenAsync(refresh, ct);
                await SaveTokensAsync(refreshed);
                return;
            }
            catch
            {
                // Если refresh_token тоже истёк или отозван — перелогинимся по паролю ниже
            }
        }

        var email = Preferences.Default.Get("yazio_email", string.Empty);
        var password = await SecureStorage.Default.GetAsync("yazio_password");

        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
            throw new InvalidOperationException("Не заданы логин и пароль Yazio.");

        var token = await _yazioService.LoginAsync(email, password, ct);
        await SaveTokensAsync(token);
    }

    private static async Task SaveTokensAsync(YazioTokenResponse token)
    {
        await SecureStorage.Default.SetAsync("yazio_access_token", token.AccessToken);
        await SecureStorage.Default.SetAsync("yazio_refresh_token", token.RefreshToken);
    }
}