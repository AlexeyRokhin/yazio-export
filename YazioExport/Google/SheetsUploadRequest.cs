using YazioExport.Import.Models;

namespace YazioExport.Google;

public sealed record SheetsUploadRequest(
    IReadOnlyCollection<DiaryExportRow> Rows,
    string FolderPath = "Yazio/Nutrition",
    string FileNameFormat = "Yazio_{0:yyyy}",
    string SheetNameFormat = "{0:yyyy-MM}"
);