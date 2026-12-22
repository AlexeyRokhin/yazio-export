using Microsoft.Extensions.Logging;
using YazioExport.Data;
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
        builder.Services.AddSingleton<ISyncService, SyncService>();
        builder.Services.AddTransient<SettingsPage>();

        return builder.Build();
    }
}