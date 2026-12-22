using YazioExport.Import.Models;

namespace YazioExport;

public interface ISyncService
{
    Task<IReadOnlyCollection<DiaryExportRow>> Sync(DateOnly date, CancellationToken cancellationToken = default);

    Task<int> SyncDateRangeAsync(
        DateOnly from,
        DateOnly to,
        IProgress<string>? progress = null,
        CancellationToken ct = default);
}