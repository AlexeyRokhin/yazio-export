using YazioExport.Import;

namespace YazioExport;

public partial class SettingsPage : ContentPage
{
    private const string KeyEmail = "yazio_email";
    private const string KeyPassword = "yazio_password";
    private const string KeyAccessToken = "yazio_access_token";
    private const string KeyRefreshToken = "yazio_refresh_token";
    private const string KeySheetUrl = "google_sheet_webhook_url";
    private const string KeyAutoSyncEnabled = "auto_sync_enabled";
    private const string KeyAutoSyncHours = "auto_sync_hours";
    private static readonly int[] IntervalOptions = [2, 6, 12, 24];

    private readonly IYazioService _yazioService;
    private readonly ISyncService _syncService;

    public SettingsPage(IYazioService yazioService, ISyncService syncService)
    {
        InitializeComponent();
        _yazioService = yazioService;
        _syncService = syncService;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadSettingsAsync();
    }

    private async Task LoadSettingsAsync()
    {
        EmailEntry.Text = Preferences.Default.Get(KeyEmail, string.Empty);
        SheetUrlEntry.Text = Preferences.Default.Get(KeySheetUrl, string.Empty);
        var autoEnabled = Preferences.Default.Get(KeyAutoSyncEnabled, false);
        var savedHours = Preferences.Default.Get(KeyAutoSyncHours, 6);

        AutoSyncSwitch.IsToggled = autoEnabled;
        IntervalContainer.IsVisible = autoEnabled;

        var idx = Array.IndexOf(IntervalOptions, savedHours);
        IntervalPicker.SelectedIndex = idx >= 0 ? idx : 1;

        try
        {
            PasswordEntry.Text = await SecureStorage.Default.GetAsync(KeyPassword) ?? string.Empty;
        }
        catch
        {
            // На некоторых эмуляторах без PIN-кода SecureStorage может быть недоступен
        }
    }

    private async void OnSaveAndTestClicked(object? sender, EventArgs e)
    {
        var email = EmailEntry.Text?.Trim() ?? string.Empty;
        var password = PasswordEntry.Text ?? string.Empty;
        var sheetUrl = SheetUrlEntry.Text?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            ShowStatus("Введите логин и пароль от Yazio.", isError: true);
            return;
        }

        if (!Uri.TryCreate(sheetUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            ShowStatus("Укажите корректный HTTPS URL скрипта Google Таблицы.", isError: true);
            return;
        }

        SetBusy(true);
        try
        {
            // Проверяем вход и получаем свежие токены
            var token = await _yazioService.LoginAsync(email, password);

            Preferences.Default.Set(KeyEmail, email);
            Preferences.Default.Set(KeySheetUrl, sheetUrl);

            await SecureStorage.Default.SetAsync(KeyPassword, password);
            await SecureStorage.Default.SetAsync(KeyAccessToken, token.AccessToken);
            await SecureStorage.Default.SetAsync(KeyRefreshToken, token.RefreshToken);

            ShowStatus("Настройки сохранены. Вход в Yazio выполнен успешно!", isError: false);
#if ANDROID
            ApplyBackgroundSchedule();
#endif
        }
        catch (HttpRequestException ex)
        {
            ShowStatus($"Ошибка авторизации в Yazio: {ex.Message}", isError: true);
        }
        catch (Exception ex)
        {
            ShowStatus($"Ошибка: {ex.Message}", isError: true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnSyncNowClicked(object? sender, EventArgs e)
    {
        var sheetUrl = SheetUrlEntry.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(sheetUrl))
        {
            ShowStatus("Сначала укажите и сохраните URL Google Таблицы.", isError: true);
            return;
        }

        SetBusy(true);
        try
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var rows = await _syncService.Sync(today);

            if (rows.Count == 0)
            {
                ShowStatus($"За {today:dd.MM.yyyy} в Yazio пока нет записей.", isError: false);
                return;
            }

            ShowStatus($"Успешно выгружено записей: {rows.Count}.", isError: false);
        }
        catch (Exception ex)
        {
            ShowStatus($"Сбой выгрузки: {ex.Message}", isError: true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void OnAutoSyncToggled(object? sender, ToggledEventArgs e)
    {
        IntervalContainer.IsVisible = e.Value;
    }

    private void ApplyBackgroundSchedule()
    {
        var enabled = AutoSyncSwitch.IsToggled;
        var selectedIndex = IntervalPicker.SelectedIndex >= 0 ? IntervalPicker.SelectedIndex : 1;
        var hours = IntervalOptions[selectedIndex];

        Preferences.Default.Set(KeyAutoSyncEnabled, enabled);
        Preferences.Default.Set(KeyAutoSyncHours, hours);

#if ANDROID
        if (enabled)
            YazioExport.Platforms.Android.YazioSyncWorker.SchedulePeriodic(hours);
        else
            YazioExport.Platforms.Android.YazioSyncWorker.Cancel();
#endif
    }

    private void SetBusy(bool isBusy)
    {
        LoadingIndicator.IsVisible = isBusy;
        LoadingIndicator.IsRunning = isBusy;
        SaveAndTestButton.IsEnabled = !isBusy;
        SyncNowButton.IsEnabled = !isBusy;
    }

    private void ShowStatus(string message, bool isError)
    {
        StatusLabel.Text = message;
        StatusLabel.TextColor = isError ? Colors.Crimson : Colors.SeaGreen;
        StatusLabel.IsVisible = true;
    }
}