using YazioExport.Import.Models;

namespace YazioExport;

public interface ISyncManager
{
    Task<IReadOnlyCollection<DiaryExportRow>> SyncSingleDateAsync(DateOnly date, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<DiaryExportRow>> SyncDateRangeAsync(
        DateOnly from,
        DateOnly to,
        IProgress<string>? progress = null,
        CancellationToken ct = default);
}