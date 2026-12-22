using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text.Json;
using YazioExport.Data;
using YazioExport.Import.Models;

namespace YazioExport.Import;

internal sealed class YazioService : IYazioService
{
    private const string ApiRoot = "https://yzapi.yazio.com/v22";
    private const string ClientId = "3_5rbw4kehpugw8ogsc8ck8oo4ogswgckcskc04gcg8kk8k48ssw";
    private const string ClientSecret = "25gdtt1hvdi8gwowoww4oo88sgsw0oo04o0og0kkgwwks8k0k";
    private const string UserAgent = "YAZIO/26.30.1 (com.yazio.ios.YAZIO; build:2607271240; iOS 27.0.0) Ktor";

    private static readonly JsonSerializerOptions JsonSerializerOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private readonly HttpClient _http;
    private readonly IProductCacheRepository _productCacheRepository;

    private readonly Task _initCacheTask;

    private readonly TaskCompletionSource _initRecipesSource = new();
    private readonly ConcurrentDictionary<string, ProductDetail> _productCache = new();
    private readonly ConcurrentDictionary<string, RecipeDetail> _recipeCache = new();
    private YazioTokenResponse? _token;

    public YazioService(HttpClient http, IProductCacheRepository productCacheRepository)
    {
        _http = http;
        _productCacheRepository = productCacheRepository;
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        _initCacheTask = LoadCacheAsync();
    }

    public async Task<YazioTokenResponse> LoginAsync(string email, string password, CancellationToken ct = default)
    {
        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "password",
            ["client_id"] = ClientId,
            ["client_secret"] = ClientSecret,
            ["username"] = email,
            ["password"] = password
        });

        using var response = await _http.PostAsync($"{ApiRoot}/oauth/token", form, ct);
        response.EnsureSuccessStatusCode();


        _token = await response.Content.ReadFromJsonAsync<YazioTokenResponse>(JsonSerializerOptions, ct)
            ?? throw new InvalidOperationException("Empty token response from Yazio.");

        ApplyBearerToken(_token.AccessToken);
        return _token;
    }

    public async Task<YazioTokenResponse> RefreshTokenAsync(string refreshToken, CancellationToken ct = default)
    {
        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = ClientId,
            ["client_secret"] = ClientSecret,
            ["refresh_token"] = refreshToken
        });

        using var response = await _http.PostAsync($"{ApiRoot}/oauth/token", form, ct);
        response.EnsureSuccessStatusCode();

        _token = await response.Content.ReadFromJsonAsync<YazioTokenResponse>(JsonSerializerOptions, ct)
            ?? throw new InvalidOperationException("Empty refresh token response from Yazio.");

        ApplyBearerToken(_token.AccessToken);
        return _token;
    }

    public void SetSavedToken(YazioTokenResponse token)
    {
        _token = token;
        ApplyBearerToken(token.AccessToken);
    }

    public async Task<List<DiaryExportRow>> GetParsedDiaryForDateAsync(DateOnly date, CancellationToken ct = default)
    {
        var dateStr = date.ToString("yyyy-MM-dd");
        var consumed = await _http.GetFromJsonAsync<ConsumedItemsResponse>(
            $"{ApiRoot}/user/consumed-items?date={dateStr}", JsonSerializerOptions, ct);

        if (consumed is null)
            return [];

        await EnsureCacheInitialized();
        var rows = new List<DiaryExportRow>();

        // 1. Обычные продукты из базы Yazio
        if (consumed.Products is { Count: > 0 })
        {
            foreach (var item in consumed.Products)
            {
                var product = await GetProductDetailAsync(item.ProductId, ct);
                var n = product?.Nutrients;

                rows.Add(new DiaryExportRow(
                    Date: dateStr,
                    Meal: MapMealName(item.Daytime),
                    Name: product?.Name ?? $"Product #{item.ProductId}",
                    Grams: Math.Round(item.Amount, 1),
                    Kcal: Math.Round((n?.EnergyPerGram ?? 0) * item.Amount, 1),
                    Protein: Math.Round((n?.ProteinPerGram ?? 0) * item.Amount, 1),
                    Fat: Math.Round((n?.FatPerGram ?? 0) * item.Amount, 1),
                    Carbs: Math.Round((n?.CarbPerGram ?? 0) * item.Amount, 1)
                ));
            }
        }

        // 2. Быстрые калории (Simple Products), где КБЖУ заданы сразу на порцию
        if (consumed.SimpleProducts is { Count: > 0 })
        {
            foreach (var simple in consumed.SimpleProducts)
            {
                var n = simple.Nutrients;
                rows.Add(new DiaryExportRow(
                    Date: dateStr,
                    Meal: MapMealName(simple.Daytime),
                    Name: simple.Name,
                    Grams: 0,
                    Kcal: Math.Round(n?.EnergyPerGram ?? 0, 1),
                    Protein: Math.Round(n?.ProteinPerGram ?? 0, 1),
                    Fat: Math.Round(n?.FatPerGram ?? 0, 1),
                    Carbs: Math.Round(n?.CarbPerGram ?? 0, 1)
                ));
            }
        }

        if (consumed.RecipePortions is { Count: > 0 })
        {
            foreach (var portion in consumed.RecipePortions)
            {
                var recipe = await GetRecipeByIdAsync(portion.RecipeId, ct);
                var n = recipe?.Nutrients;

                rows.Add(new DiaryExportRow(
                    Date: dateStr,
                    Meal: MapMealName(portion.Daytime),
                    Name: recipe?.Name ?? $"Recipe #{portion.RecipeId}",
                    Grams: Math.Round(portion.PortionCount, 1),
                    Kcal: Math.Round((n?.EnergyPerGram ?? 0) * portion.PortionCount, 1),
                    Protein: Math.Round((n?.ProteinPerGram ?? 0) * portion.PortionCount, 1),
                    Fat: Math.Round((n?.FatPerGram ?? 0) * portion.PortionCount, 1),
                    Carbs: Math.Round((n?.CarbPerGram ?? 0) * portion.PortionCount, 1)
                ));
            }
        }

        return rows;
    }

    private async Task<ProductDetail?> GetProductDetailAsync(string productId, CancellationToken ct)
    {
        if (_productCache.TryGetValue(productId, out var cached))
            return cached;

        var detail = await _http.GetFromJsonAsync<ProductDetail>($"{ApiRoot}/products/{productId}", JsonSerializerOptions, ct);
        if (detail is not null)
        {
            _productCache[productId] = detail;
            await _productCacheRepository.UpsertProductAsync(productId, detail);
        }

        return detail;
    }

    public async Task<RecipeDetail?> GetRecipeByIdAsync(string recipeId, CancellationToken ct = default)
    {
        if (_recipeCache.TryGetValue(recipeId, out var cached))
            return cached;

        var detail = await _http.GetFromJsonAsync<RecipeDetail>($"{ApiRoot}/recipes/{recipeId}", ct);
        if (detail is not null)
        {
            _recipeCache[recipeId] = detail;
            await _productCacheRepository.UpsertRecipeAsync(detail);
        }
        return detail;
    }

    private void ApplyBearerToken(string accessToken) =>
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

    private static string MapMealName(string daytime) => daytime switch
    {
        "breakfast" => "Завтрак",
        "lunch" => "Обед",
        "dinner" => "Ужин",
        "snack" => "Перекус",
        _ => daytime
    };

    private async Task LoadCacheAsync()
    {
        var products = await _productCacheRepository.GetProductsAsync();
        foreach (var (productId, product) in products)
        {
            _productCache[productId] = product;
        }

        var recipes = await _productCacheRepository.GetRecipesAsync();
        foreach (var (recipeId, recipe) in recipes)
        {
            _recipeCache[recipeId] = recipe;
        }
    }

    private Task EnsureCacheInitialized() => _initCacheTask;
}