using System.Globalization;
using YazioExport.Google.Auth;
using YazioExport.Import;

namespace YazioExport;

public partial class SettingsPage : ContentPage
{
    private const string KeyEmail = "yazio_email";
    private const string KeyPassword = "yazio_password";
    private const string KeyAccessToken = "yazio_access_token";
    private const string KeyRefreshToken = "yazio_refresh_token";

    private const string KeyFolderPath = "google_drive_folder";
    private const string KeyFileFormat = "google_file_format";
    private const string KeySheetFormat = "google_sheet_format";

    private const string KeyAutoSyncEnabled = "auto_sync_enabled";
    private const string KeyAutoSyncHours = "auto_sync_hours";
    private static readonly int[] IntervalOptions = [2, 6, 12, 24];

    private readonly IYazioService _yazioService;
    private readonly IGoogleAuthService _googleAuthService;
    private readonly ISyncManager _syncManager;

    private bool _isGoogleConnected;

    public SettingsPage(IYazioService yazioService, IGoogleAuthService googleAuthService, ISyncManager syncManager)
    {
        InitializeComponent();
        _yazioService = yazioService;
        _syncManager = syncManager;
        _googleAuthService = googleAuthService;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadSettingsAsync();
    }

    private async Task LoadSettingsAsync()
    {
        EmailEntry.Text = Preferences.Default.Get(KeyEmail, string.Empty);
        FolderPathEntry.Text = Preferences.Default.Get(KeyFolderPath, "Yazio/Nutrition");
        FileNameFormatEntry.Text = Preferences.Default.Get(KeyFileFormat, "Yazio_{0:yyyy}");
        SheetNameFormatEntry.Text = Preferences.Default.Get(KeySheetFormat, "{0:yyyy-MM}");

        try
        {
            PasswordEntry.Text = await SecureStorage.Default.GetAsync(KeyPassword) ?? string.Empty;
            var googleRefresh = await SecureStorage.Default.GetAsync("google_refresh_token");
            UpdateGoogleUiState(!string.IsNullOrEmpty(googleRefresh));
        }
        catch
        {
            UpdateGoogleUiState(false);
        }

        var autoEnabled = Preferences.Default.Get(KeyAutoSyncEnabled, false);
        var savedHours = Preferences.Default.Get(KeyAutoSyncHours, 6);

        AutoSyncSwitch.IsToggled = autoEnabled;
        IntervalContainer.IsVisible = autoEnabled;

        var idx = Array.IndexOf(IntervalOptions, savedHours);
        IntervalPicker.SelectedIndex = idx >= 0 ? idx : 1;
    }

    private void UpdateGoogleUiState(bool isConnected)
    {
        _isGoogleConnected = isConnected;
        GoogleStatusLabel.Text = isConnected ? "Подключён" : "Не подключён";
        GoogleStatusLabel.TextColor = isConnected ? Colors.SeaGreen : Colors.Crimson;
        GoogleAuthButton.Text = isConnected ? "Сменить" : "Войти в Google";
        GoogleSignOutButton.IsVisible = isConnected;
    }

    private async void OnGoogleAuthClicked(object? sender, EventArgs e)
    {
        SetBusy(true);
        try
        {
            // При нажатии "Сменить аккаунт" запускаем интерактивный вход заново
            await _googleAuthService.InteractiveLoginAsync();
            UpdateGoogleUiState(true);
            ShowStatus("Google-аккаунт успешно подключён!", isError: false);
        }
        catch (TaskCanceledException)
        {
            ShowStatus("Вход в Google отменён.", isError: true);
        }
        catch (Exception ex)
        {
            ShowStatus($"Ошибка авторизации Google: {ex.Message}", isError: true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnGoogleSignOutClicked(object? sender, EventArgs e)
    {
        var confirm = await DisplayAlertAsync("Выход из Google", "Отключить Google-аккаунт от приложения?", "Выйти", "Отмена");
        if (!confirm) return;

        SetBusy(true);
        try
        {
            await _googleAuthService.SignOutAsync();
            UpdateGoogleUiState(false);
            ShowStatus("Вы вышли из Google-аккаунта.", isError: false);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void OnSaveAndTestClicked(object? sender, EventArgs e)
    {
        var email = EmailEntry.Text?.Trim() ?? string.Empty;
        var password = PasswordEntry.Text ?? string.Empty;
        var folderPath = FolderPathEntry.Text?.Trim() ?? "Yazio/Nutrition";
        var fileFormat = FileNameFormatEntry.Text?.Trim() ?? "Yazio_{0:yyyy}";
        var sheetFormat = SheetNameFormatEntry.Text?.Trim() ?? "{0:yyyy-MM}";

        if(string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            ShowStatus("Введите логин и пароль от Yazio.", isError: true);
            return;
        }

        if (!IsValidDateTemplate(fileFormat, out var fileErr))
        {
            ShowStatus($"Ошибка в маске имени файла: {fileErr}", isError: true);
            return;
        }

        if (!IsValidDateTemplate(sheetFormat, out var sheetErr))
        {
            ShowStatus($"Ошибка в маске имени листа: {sheetErr}", isError: true);
            return;
        }

        SetBusy(true);
        try
        {
            var token = await _yazioService.LoginAsync(email, password);

            Preferences.Default.Set(KeyEmail, email);
            Preferences.Default.Set(KeyFolderPath, folderPath);
            Preferences.Default.Set(KeyFileFormat, fileFormat);
            Preferences.Default.Set(KeySheetFormat, sheetFormat);

            await SecureStorage.Default.SetAsync(KeyPassword, password);
            await SecureStorage.Default.SetAsync(KeyAccessToken, token.AccessToken);
            await SecureStorage.Default.SetAsync(KeyRefreshToken, token.RefreshToken);

#if ANDROID
            ApplyBackgroundSchedule();
#endif

            var extraHint = _isGoogleConnected
                ? "Всё готово к выгрузке."
                : "Теперь нажмите «Войти в Google» выше.";

            ShowStatus($"Настройки сохранены, вход в Yazio успешен! {extraHint}", isError: false);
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
        if (!_isGoogleConnected)
        {
            ShowStatus("Сначала подключите Google-аккаунт.", isError: true);
            return;
        }

        SetBusy(true);
        try
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var rows = await _syncManager.SyncSingleDateAsync(today, CancellationToken.None);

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

    private static bool IsValidDateTemplate(string template, out string? error)
    {
        if (string.IsNullOrWhiteSpace(template))
        {
            error = "шаблон не может быть пустым";
            return false;
        }

        try
        {
            var result = template.Contains("{0")
                ? string.Format(CultureInfo.InvariantCulture, template, DateOnly.FromDateTime(DateTime.Today))
                : template;

            if (string.IsNullOrWhiteSpace(result))
            {
                error = "итоговое имя получается пустым";
                return false;
            }

            error = null;
            return true;
        }
        catch (FormatException)
        {
            error = "некорректный синтаксис формата даты (используйте например {0:yyyy-MM})";
            return false;
        }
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