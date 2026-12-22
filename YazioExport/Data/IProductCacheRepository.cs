using YazioExport.Import.Models;

namespace YazioExport.Data;

public interface IProductCacheRepository
{
    Task<IReadOnlyCollection<(string productId, ProductDetail detail)>> GetProductsAsync();
    Task UpsertProductAsync(string productId, ProductDetail detail);
    Task<IReadOnlyCollection<(string recipeId, RecipeDetail detail)>> GetRecipesAsync();
    Task UpsertRecipeAsync(RecipeDetail detail);
}