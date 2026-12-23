using Microsoft.Extensions.Logging;
using YazioExport.Data;
using YazioExport.Google;
using YazioExport.Google.Auth;
using YazioExport.Import;

namespace YazioExport;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

#if DEBUG
        builder.Logging.AddDebug();
#endif

        var dbPath = Path.Combine(FileSystem.AppDataDirectory, "yazio_cache.db3");
        builder.Services.AddSingleton<IProductCacheRepository>(new ProductCacheRepository(dbPath));
        builder.Services.AddSingleton<HttpClient>();
        builder.Services.AddSingleton<IYazioService, YazioService>();
        builder.Services.AddSingleton<ISyncManager, SyncManager>();
        builder.Services.AddSingleton<IGoogleSheetsDirectService, GoogleSheetsDirectService>();
        
        builder.Services.AddTransient<SettingsPage>();

#if ANDROID
        builder.Services.AddSingleton<IGoogleAuthService, YazioExport.Platforms.Android.GoogleAuthService>();
#endif

        return builder.Build();
    }
}