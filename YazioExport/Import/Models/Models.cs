using System.Text.Json.Serialization;

namespace YazioExport.Import.Models;

public sealed record YazioTokenResponse(
    string AccessToken,
    string RefreshToken,
    int ExpiresIn
);

public sealed record ConsumedItemsResponse(
    List<ConsumedProductEntry>? Products,
    List<ConsumedRecipeEntry>? RecipePortions,
    List<ConsumedSimpleProduct>? SimpleProducts
);

public sealed record ConsumedProductEntry(
    string Id,
    string ProductId,
    string Date,
    string Daytime,
    double Amount,
    string? Serving,
    double? ServingQuantity
);

public sealed record ConsumedRecipeEntry(
    string Id,
    string RecipeId,
    string Date,
    string Daytime,
    double PortionCount
);

public sealed record ConsumedSimpleProduct(
    string Id,
    string Name,
    string Date,
    string Daytime,
    ProductNutrients? Nutrients
);

public sealed record ProductDetail(
    string Name,
    string? Producer,
    ProductNutrients? Nutrients
);

public sealed record ProductNutrients(
    [property: JsonPropertyName("energy.energy")] double EnergyPerGram,
    [property: JsonPropertyName("nutrient.protein")] double ProteinPerGram,
    [property: JsonPropertyName("nutrient.fat")] double FatPerGram,
    [property: JsonPropertyName("nutrient.carb")] double CarbPerGram
);

public sealed record RecipeDetail(
    string Id,
    string Name,
    double PortionCount,
    ProductNutrients? Nutrients
);

// Плоская строка для выгрузки в Google Таблицы
public sealed record DiaryExportRow(
    string Date,
    string Meal,
    string Name,
    double Grams,
    double Kcal,
    double Protein,
    double Fat,
    double Carbs
);