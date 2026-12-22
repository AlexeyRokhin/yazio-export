using System.Net;
using System.Text;
using System.Text.Json;
using YazioExport.Import.Models;

namespace YazioExport;

public partial class MainPage : ContentPage
{
    private readonly ISyncService _syncService;

    public MainPage(ISyncService syncService)
    {
        _syncService = syncService;
        InitializeComponent();
        FromDatePicker.Date = DateTime.Today.AddDays(-6); // по умолчанию — последние 7 дней
        ToDatePicker.Date = DateTime.Today;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        RefreshStatus();
    }

    private void RefreshStatus()
    {
        var email = Preferences.Default.Get("yazio_email", string.Empty);
        var sheetUrl = Preferences.Default.Get("google_sheet_webhook_url", string.Empty);
        var lastSync = Preferences.Default.Get("last_sync_time", string.Empty);

        var isConfigured = !string.IsNullOrWhiteSpace(email) && !string.IsNullOrWhiteSpace(sheetUrl);

        AccountStatusLabel.Text = isConfigured
            ? $"Аккаунт: {email}"
            : "Аккаунт или таблица не настроены";

        QuickSyncButton.IsEnabled = isConfigured;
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
            var rows = await _syncService.Sync(today);

            if (rows.Count == 0)
            {
                ShowResult($"За {today:dd.MM.yyyy} записей пока нет.", isError: false);
                return;
            }

            var nowStr = DateTime.Now.ToString("dd.MM.yyyy HH:mm");
            Preferences.Default.Set("last_sync_time", nowStr);
            LastSyncLabel.Text = $"Последняя выгрузка: {nowStr}";

            ShowResult($"Выгружено записей: {rows.Count}", isError: false);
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
            var count = await _syncService.SyncDateRangeAsync(from, to, progress);

            LastSyncLabel.Text = $"Последняя выгрузка: {Preferences.Default.Get("last_sync_time", "")}";
            ShowResult(count > 0
                ? $"Готово! Выгружено записей: {count}"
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