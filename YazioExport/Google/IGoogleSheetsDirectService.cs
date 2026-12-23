namespace YazioExport.Google;

public interface IGoogleSheetsDirectService
{
    Task UploadRowsAsync(SheetsUploadRequest request, CancellationToken ct = default);
}