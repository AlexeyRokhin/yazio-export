using SQLite;
using YazioExport.Data.Models;
using YazioExport.Import.Models;

namespace YazioExport.Data;

internal sealed class ProductCacheRepository(string dbPath) : IProductCacheRepository
{
    private readonly SQLiteAsyncConnection _db = new(dbPath);
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private bool _isInitialized;

    private async Task EnsureInitializedAsync()
    {
        if (_isInitialized)
            return;

        await _initLock.WaitAsync();
        try
        {
            if (_isInitialized)
                return;

            await _db.CreateTableAsync<CachedProductEntity>();
            await _db.CreateTableAsync<CachedRecipeEntity>();
            _isInitialized = true;
        }
        finally
        {
            _initLock.Release();
        }
    }

    public async Task<IReadOnlyCollection<(string productId, ProductDetail detail)>> GetProductsAsync()
    {
        await EnsureInitializedAsync();

        var entities = await _db.Table<CachedProductEntity>()
            .ToListAsync();

        return entities.Select(x => x.ToProductDetail()).ToList();
    }

    public async Task UpsertProductAsync(string productId, ProductDetail detail)
    {
        await EnsureInitializedAsync();

        var entity = CachedProductEntity.FromDetail(productId, detail);
        await _db.InsertOrReplaceAsync(entity);
    }

    public async Task<IReadOnlyCollection<(string recipeId, RecipeDetail detail)>> GetRecipesAsync()
    {
        await EnsureInitializedAsync();

        var entities = await _db.Table<CachedRecipeEntity>()
            .ToListAsync();

        return entities.Select(x => x.ToRecipeDetail()).ToList();
    }

    public async Task UpsertRecipeAsync(RecipeDetail detail)
    {
        await EnsureInitializedAsync();

        var entity = CachedRecipeEntity.FromDetail(detail);
        await _db.InsertOrReplaceAsync(entity);
    }
}