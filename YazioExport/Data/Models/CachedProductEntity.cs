using SQLite;
using YazioExport.Import.Models;

namespace YazioExport.Data.Models;

[Table("cached_products")]
public sealed class CachedProductEntity
{
    [PrimaryKey]
    public string ProductId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public string? Producer { get; set; }
    public double EnergyPerGram { get; set; }
    public double ProteinPerGram { get; set; }
    public double FatPerGram { get; set; }
    public double CarbPerGram { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    public (string productId, ProductDetail detail) ToProductDetail() => (ProductId, new(
        Name: Name,
        Producer: Producer,
        Nutrients: new ProductNutrients(
            EnergyPerGram: EnergyPerGram,
            ProteinPerGram: ProteinPerGram,
            FatPerGram: FatPerGram,
            CarbPerGram: CarbPerGram
        )
    ));

    public static CachedProductEntity FromDetail(string productId, ProductDetail detail) => new()
    {
        ProductId = productId,
        Name = detail.Name,
        Producer = detail.Producer,
        EnergyPerGram = detail.Nutrients?.EnergyPerGram ?? 0,
        ProteinPerGram = detail.Nutrients?.ProteinPerGram ?? 0,
        FatPerGram = detail.Nutrients?.FatPerGram ?? 0,
        CarbPerGram = detail.Nutrients?.CarbPerGram ?? 0,
        UpdatedAtUtc = DateTime.UtcNow
    };
}