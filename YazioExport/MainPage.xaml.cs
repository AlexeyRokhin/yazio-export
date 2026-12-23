using System.Net;
using System.Text;
using System.Text.Json;
using YazioExport.Import.Models;

namespace YazioExport;

public partial class MainPage : ContentPage
{
    private readonly ISyncManager _syncManager;

    public MainPage(ISyncManager syncManager)
    {
        _syncManager = syncManager;
        InitializeComponent();
        FromDatePicker.Date = DateTime.Today.AddDays(-6); // по умолчанию — последние 7 дней
        ToDatePicker.Date = DateTime.Today;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await RefreshStatusAsync();
    }

    private async Task RefreshStatusAsync()
    {
        var email = Preferences.Default.Get("yazio_email", string.Empty);
        var folder = Preferences.Default.Get("google_drive_folder", "Yazio/Nutrition");
        var lastSync = Preferences.Default.Get("last_sync_time", string.Empty);

        string? googleRefresh = null;
        try
        {
            googleRefresh = await SecureStorage.Default.GetAsync("google_refresh_token");
        }
        catch
        {
            // Игнорируем ошибку доступа к хранилищу на неподдерживаемых эмуляторах
        }

        var isYazioOk = !string.IsNullOrWhiteSpace(email);
        var isGoogleOk = !string.IsNullOrEmpty(googleRefresh);
        var isConfigured = isYazioOk && isGoogleOk;

        AccountStatusLabel.Text = isConfigured
            ? $"Yazio: {email} • Папка: {folder}"
            : !isYazioOk && !isGoogleOk
                ? "Настройте аккаунты Yazio и Google"
                : !isYazioOk
                    ? "Не настроен аккаунт Yazio"
                    : "Не подключён Google-аккаунт";

        QuickSyncButton.IsEnabled = isConfigured;
        RangeSyncButton.IsEnabled = isConfigured;
        ConfigureButton.IsVisible = !isConfigured;

        if (!string.IsNullOrWhiteSpace(lastSync))
            LastSyncLabel.Text = $"Последняя выгрузка: {lastSync}";
    }

    private async void OnOpenSettingsClicked(object? sender, EventArgs e)
    {
        await Shell.Current.GoToAsync(nameof(SettingsPage));
    }

    private async void OnQuickSyncClicked(object? sender, EventArgs e)
    {
        SetBusy(true);
        try
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var rows = await _syncManager.SyncSingleDateAsync(today);

            UpdateLastSyncLabel();
            ShowResult(rows.Count > 0
                ? $"Выгружено записей за сегодня: {rows.Count}"
                : $"За {today:dd.MM.yyyy} в Yazio пока нет записей.", isError: false);
        }
        catch (Exception ex)
        {
            ShowResult($"Ошибка: {ex.Message}", isError: true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnRangeSyncClicked(object? sender, EventArgs e)
    {
        var from = DateOnly.FromDateTime(FromDatePicker.Date!.Value);
        var to = DateOnly.FromDateTime(ToDatePicker.Date!.Value);

        if ((to.DayNumber - from.DayNumber) > 60)
        {
            ShowResult("Выберите период не более 60 дней за один раз.", isError: true);
            return;
        }

        SetBusy(true);
        try
        {
            var progress = new Progress<string>(status => ShowResult(status, isError: false));
            var rows = await _syncManager.SyncDateRangeAsync(from, to, progress);

            LastSyncLabel.Text = $"Последняя выгрузка: {Preferences.Default.Get("last_sync_time", "")}";
            ShowResult(rows.Count > 0
                ? $"Готово! Выгружено записей: {rows.Count}"
                : "За выбранный период записей в Yazio не найдено.", isError: false);
        }
        catch (Exception ex)
        {
            ShowResult($"Ошибка: {ex.Message}", isError: true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void UpdateLastSyncLabel()
    {
        var lastSync = Preferences.Default.Get("last_sync_time", string.Empty);
        if (!string.IsNullOrWhiteSpace(lastSync))
            LastSyncLabel.Text = $"Последняя выгрузка: {lastSync}";
    }

    private void SetBusy(bool busy)
    {
        SyncIndicator.IsVisible = busy;
        SyncIndicator.IsRunning = busy;
        QuickSyncButton.IsEnabled = !busy;
    }

    private void ShowResult(string text, bool isError)
    {
        ResultLabel.Text = text;
        ResultLabel.TextColor = isError ? Colors.Crimson : Colors.SeaGreen;
        ResultLabel.IsVisible = true;
    }
}