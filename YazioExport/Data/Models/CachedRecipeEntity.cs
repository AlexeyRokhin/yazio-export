using SQLite;
using YazioExport.Import.Models;

namespace YazioExport.Data.Models;

[Table("cached_recipes")]
public sealed class CachedRecipeEntity
{
    [PrimaryKey]
    public string RecipeId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public double PortionCount { get; set; }
    public double Energy { get; set; }
    public double Protein { get; set; }
    public double Fat { get; set; }
    public double Carbs { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    public (string recipeId, RecipeDetail detail) ToRecipeDetail() => (RecipeId, new RecipeDetail(
        Id: RecipeId,
        Name: Name,
        PortionCount: PortionCount,
        Nutrients: new ProductNutrients(
            EnergyPerGram: Energy,
            ProteinPerGram: Protein,
            FatPerGram: Fat,
            CarbPerGram: Carbs
        )
    ));

    public static CachedRecipeEntity FromDetail(RecipeDetail detail) => new()
    {
        RecipeId = detail.Id,
        Name = detail.Name,
        PortionCount = detail.PortionCount,
        Energy = detail.Nutrients?.EnergyPerGram ?? 0,
        Protein = detail.Nutrients?.ProteinPerGram ?? 0,
        Fat = detail.Nutrients?.FatPerGram ?? 0,
        Carbs = detail.Nutrients?.CarbPerGram ?? 0,
        UpdatedAtUtc = DateTime.UtcNow
    };
}