using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using YazioExport.Google.Auth;

namespace YazioExport.Google;

internal sealed class GoogleSheetsDirectService(IGoogleAuthService authService) : IGoogleSheetsDirectService
{
    private const string SheetsApiBase = "https://sheets.googleapis.com/v4/spreadsheets";
    private const string DriveApiBase = "https://www.googleapis.com/drive/v3/files";
    private const string FolderMimeType = "application/vnd.google-apps.folder";
    private const string SheetMimeType = "application/vnd.google-apps.spreadsheet";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
    private readonly HttpClient _http = new();
    private readonly IGoogleAuthService _authService = authService;

    private static readonly string[] Headers =
        ["Date", "Meal", "Name", "Grams", "Calories", "Proteins", "Fats", "Carbohydrates"];

    private static readonly char[] NameInvalidChars = NameInvalidChars = ['*', '?', ':', '/', '\\', '[', ']'];

    public async Task UploadRowsAsync(SheetsUploadRequest request, CancellationToken ct = default)
    {
        if (request.Rows.Count == 0)
            return;

        var safeFileFormat = string.IsNullOrWhiteSpace(request.FileNameFormat)
            ? "Yazio_{0:yyyy}"
            : request.FileNameFormat.Trim();

        var safeSheetFormat = string.IsNullOrWhiteSpace(request.SheetNameFormat)
            ? "{0:yyyy-MM}"
            : request.SheetNameFormat.Trim();

        var token = await _authService.GetAccessTokenAsync(ct);
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var targetFolderId = await EnsureFolderPathAsync(request.FolderPath, ct);

        var groupedTargets = request.Rows
            .Select(r =>
            {
                var date = DateOnly.ParseExact(r.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                var fileName = FormatName(safeFileFormat, date);
                var sheetName = FormatName(safeSheetFormat, date);
                return (FileName: fileName, SheetName: sheetName, Row: r);
            })
            .GroupBy(x => (x.FileName, x.SheetName))
            .OrderBy(g => g.Key.FileName)
            .ThenBy(g => g.Key.SheetName);

        var fileIdCache = new Dictionary<string, string>();
        var fileSheetsCache = new Dictionary<string, HashSet<string>>();

        foreach (var targetGroup in groupedTargets)
        {
            var fileName = targetGroup.Key.FileName;
            var sheetName = targetGroup.Key.SheetName;
            var groupRows = targetGroup.Select(x => x.Row).ToList();

            if (!fileIdCache.TryGetValue(fileName, out var spreadsheetId))
            {
                var (id, isNewFile) = await EnsureSpreadsheetInFolderAsync(targetFolderId, fileName, ct);
                spreadsheetId = id;
                fileIdCache[fileName] = spreadsheetId;

                if (isNewFile)
                {
                    await RenameFirstSheetAndFreezeHeaderAsync(spreadsheetId, sheetName, ct);
                    await WriteValuesAsync(spreadsheetId, $"{EscapeSheetName(sheetName)}!A1:H1", [Headers], ct);
                    fileSheetsCache[spreadsheetId] = [sheetName];
                }
                else
                {
                    fileSheetsCache[spreadsheetId] = await GetSheetTitlesAsync(spreadsheetId, ct);
                }
            }

            var existingSheets = fileSheetsCache[spreadsheetId];
            if (!existingSheets.Contains(sheetName))
            {
                await CreateSheetAtFirstPositionAsync(spreadsheetId, sheetName, ct);
                await WriteValuesAsync(spreadsheetId, $"{EscapeSheetName(sheetName)}!A1:H1", [Headers], ct);
                existingSheets.Add(sheetName);
            }

            var escapedSheet = EscapeSheetName(sheetName);
            var currentRows = await ReadValuesAsync(spreadsheetId, $"{escapedSheet}!A2:H", ct);
            var targetDates = groupRows.Select(r => r.Date).ToHashSet();

            var keptRows = currentRows
                .Where(r => r.Count > 0 && !targetDates.Contains(r[0]?.ToString() ?? string.Empty))
                .Select(r => r.Select(cell => (object)(cell?.ToString() ?? string.Empty)).ToList())
                .ToList();

            foreach (var r in groupRows)
            {
                keptRows.Add([r.Date, r.Meal, r.Name, r.Grams, r.Kcal, r.Protein, r.Fat, r.Carbs]);
            }

            keptRows.Sort((a, b) => string.CompareOrdinal(a[0].ToString(), b[0].ToString()));

            await ClearRangeAsync(spreadsheetId, $"{escapedSheet}!A2:H", ct);
            if (keptRows.Count > 0)
            {
                await WriteValuesAsync(spreadsheetId, $"{escapedSheet}!A2:H{keptRows.Count + 1}", keptRows, ct);
            }
        }
    }

    private static string FormatName(string template, DateOnly date)
    {
        var formatted = template.Contains("{0")
            ? string.Format(CultureInfo.InvariantCulture, template, date)
            : template;

        foreach (var invalid in NameInvalidChars)
        {
            formatted = formatted.Replace(invalid, '-');
        }

        return formatted.Trim();
    }

    private static string EscapeSheetName(string sheetName) =>
        $"'{sheetName.Replace("'", "''")}'";

    private async Task<string> EnsureFolderPathAsync(string folderPath, CancellationToken ct)
    {
        var segments = folderPath
            .Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var parentId = "root";

        foreach (var folderName in segments)
        {
            var existingId = await FindDriveItemAsync(folderName, FolderMimeType, parentId, ct);
            parentId = !string.IsNullOrEmpty(existingId)
                ? existingId
                : await CreateDriveItemAsync(folderName, FolderMimeType, parentId, ct);
        }

        return parentId;
    }

    private async Task<(string SpreadsheetId, bool IsNew)> EnsureSpreadsheetInFolderAsync(
        string folderId, string fileName, CancellationToken ct)
    {
        var existingId = await FindDriveItemAsync(fileName, SheetMimeType, folderId, ct);
        if (!string.IsNullOrEmpty(existingId))
            return (existingId, false);

        var createdId = await CreateDriveItemAsync(fileName, SheetMimeType, folderId, ct);
        return (createdId, true);
    }

    private async Task<string?> FindDriveItemAsync(string name, string mimeType, string parentId, CancellationToken ct)
    {
        var escapedName = name.Replace("'", "\\'");
        var query = $"name = '{escapedName}' and mimeType = '{mimeType}' and '{parentId}' in parents and trashed = false";
        var url = $"{DriveApiBase}?q={Uri.EscapeDataString(query)}&fields=files(id,name)&pageSize=1";

        var rsp = await _http.GetAsync(url, ct);
        if (!rsp.IsSuccessStatusCode)
        {
            var txt = await rsp.Content.ReadAsStringAsync(ct);
        }

        var result = await rsp.Content.ReadFromJsonAsync<DriveFileListResponse>(JsonOptions, ct);
        return result?.Files?.FirstOrDefault()?.Id;
    }

    private async Task<string> CreateDriveItemAsync(string name, string mimeType, string parentId, CancellationToken ct)
    {
        var metadata = new
        {
            name,
            mimeType,
            parents = new[] { parentId }
        };

        using var resp = await _http.PostAsJsonAsync($"{DriveApiBase}?fields=id", metadata, ct);
        resp.EnsureSuccessStatusCode();

        var created = await resp.Content.ReadFromJsonAsync<DriveFileItem>(JsonOptions, cancellationToken: ct)
                      ?? throw new InvalidOperationException($"Не удалось создать '{name}' на Google Диске.");

        return created.Id;
    }

    private async Task<HashSet<string>> GetSheetTitlesAsync(string spreadsheetId, CancellationToken ct)
    {
        var meta = await _http.GetFromJsonAsync<SpreadsheetMeta>(
            $"{SheetsApiBase}/{spreadsheetId}?fields=sheets.properties.title", JsonOptions, ct);

        return meta?.Sheets?.Select(s => s.Properties.Title).ToHashSet() ?? [];
    }

    private async Task RenameFirstSheetAndFreezeHeaderAsync(string spreadsheetId, string newTitle, CancellationToken ct)
    {
        var payload = new
        {
            requests = new[]
            {
                new
                {
                    updateSheetProperties = new
                    {
                        properties = new
                        {
                            sheetId = 0,
                            title = newTitle,
                            gridProperties = new { frozenRowCount = 1 }
                        },
                        fields = "title,gridProperties.frozenRowCount"
                    }
                }
            }
        };

        using var resp = await _http.PostAsJsonAsync($"{SheetsApiBase}/{spreadsheetId}:batchUpdate", payload, ct);
        var txt = await resp.Content.ReadAsStringAsync(ct);
        resp.EnsureSuccessStatusCode();
    }

    private async Task CreateSheetAtFirstPositionAsync(string spreadsheetId, string title, CancellationToken ct)
    {
        var payload = new
        {
            requests = new[]
            {
                new
                {
                    addSheet = new
                    {
                        properties = new
                        {
                            title,
                            index = 0,
                            gridProperties = new { frozenRowCount = 1 }
                        }
                    }
                }
            }
        };

        using var resp = await _http.PostAsJsonAsync($"{SheetsApiBase}/{spreadsheetId}:batchUpdate", payload, ct);
        resp.EnsureSuccessStatusCode();
    }

    private async Task<IReadOnlyCollection<IReadOnlyList<object>>> ReadValuesAsync(string spreadsheetId, string range, CancellationToken ct)
    {
        var url = $"{SheetsApiBase}/{spreadsheetId}/values/{Uri.EscapeDataString(range)}";
        var res = await _http.GetFromJsonAsync<ValueRangeResponse>(url, JsonOptions, ct);
        return res?.Values ?? [];
    }

    private async Task WriteValuesAsync<TValue>(string spreadsheetId, string range, IEnumerable<IEnumerable<TValue>> values, CancellationToken ct)
    {
        var url = $"{SheetsApiBase}/{spreadsheetId}/values/{Uri.EscapeDataString(range)}?valueInputOption=USER_ENTERED";
        var body = new { range, majorDimension = "ROWS", values };
        using var resp = await _http.PutAsJsonAsync(url, body, JsonOptions, ct);
        resp.EnsureSuccessStatusCode();
    }

    private async Task ClearRangeAsync(string spreadsheetId, string range, CancellationToken ct)
    {
        var url = $"{SheetsApiBase}/{spreadsheetId}/values/{Uri.EscapeDataString(range)}:clear";
        using var resp = await _http.PostAsync(url, null, ct);
        resp.EnsureSuccessStatusCode();
    }

    private sealed record DriveFileListResponse(IReadOnlyCollection<DriveFileItem>? Files);
    private sealed record DriveFileItem(string Id);
    private sealed record SpreadsheetMeta(IReadOnlyCollection<SheetItem>? Sheets);
    private sealed record SheetItem(SheetProps Properties);
    private sealed record SheetProps(string Title);
    private sealed record ValueRangeResponse(IReadOnlyCollection<IReadOnlyList<object>>? Values);
}
