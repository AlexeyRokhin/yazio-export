using Android.Content;
using AndroidX.Work;
using Java.Util.Concurrent;

namespace YazioExport.Platforms.Android;

internal sealed class YazioSyncWorker : Worker
{
    public const string UniqueWorkName = "yazio_periodic_sync";

    public YazioSyncWorker(Context context, WorkerParameters workerParams)
        : base(context, workerParams)
    {
    }

    public override Result DoWork()
    {
        try
        {
            //var services = IPlatformApplication.Current?.Services
            //               ?? throw new InvalidOperationException("DI container unavailable.");

            //var syncManager = services.GetRequiredService<ISyncManager>();

            //var today = DateOnly.FromDateTime(DateTime.Today);
            //var yesterday = today.AddDays(-1);

            //// Синхронизируем вчерашний и сегодняшний день
            //Task.Run(async () =>
            //{
            //    await syncManager.SyncSingleDateAsync(yesterday, CancellationToken.None);
            //    await syncManager.SyncSingleDateAsync(today, CancellationToken.None);
            //}).GetAwaiter().GetResult();

            return Result.InvokeSuccess()!;
        }
        catch
        {
            // При сбое сети WorkManager сам повторит попытку позже с экспоненциальной задержкой
            return Result.InvokeRetry()!;
        }
    }

    /// <summary>
    /// Включает фоновую синхронизацию с заданным интервалом (минимум 15 минут в Android).
    /// </summary>
    public static void SchedulePeriodic(int repeatIntervalHours = 1)
    {
        var constraints = new Constraints.Builder()
            .SetRequiredNetworkType(NetworkType.Connected!)
            .Build();

        var request = new PeriodicWorkRequest.Builder(typeof(YazioSyncWorker), repeatIntervalHours, TimeUnit.Hours!)
            .SetConstraints(constraints)
            .Build();

        WorkManager.GetInstance(global::Android.App.Application.Context)
            .EnqueueUniquePeriodicWork(
                UniqueWorkName,
                ExistingPeriodicWorkPolicy.Update!,
                request);
    }

    public static void Cancel()
    {
        WorkManager.GetInstance(global::Android.App.Application.Context)
            .CancelUniqueWork(UniqueWorkName);
    }
}
