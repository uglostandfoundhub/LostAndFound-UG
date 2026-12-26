using System.Net.Http.Json;
using LostAndFound.Shared.Dtos;
using LostAndFound.Shared.Dtos.Auth;
using LostAndFound.Shared.Dtos.Claims;
using LostAndFound.Shared.Dtos.Items;
using LostAndFound.Shared.Dtos.Matches;
using LostAndFound.Shared.Dtos.Notifications;

namespace LostAndFound.Client.Services;

public class ApiClient
{
    private readonly HttpClient _http;

    public ApiClient(HttpClient http) => _http = http;

    public string? BaseAddress => _http.BaseAddress?.ToString();

    // ----- Auth -----
    public async Task<AuthResponse?> LoginAsync(LoginRequest request)
    {
        var resp = await _http.PostAsJsonAsync("api/auth/login", request);
        return resp.IsSuccessStatusCode ? await resp.Content.ReadFromJsonAsync<AuthResponse>() : null;
    }

    public async Task<AuthResponse?> RegisterAsync(RegisterRequest request)
    {
        var resp = await _http.PostAsJsonAsync("api/auth/register", request);
        return resp.IsSuccessStatusCode ? await resp.Content.ReadFromJsonAsync<AuthResponse>() : null;
    }

    public async Task<UserDto?> GetCurrentUserAsync()
    {
        var resp = await _http.GetAsync("api/auth/me");
        return resp.IsSuccessStatusCode ? await resp.Content.ReadFromJsonAsync<UserDto>() : null;
    }

    // ----- Items -----
    public async Task<PagedResult<ItemDto>?> GetItemsAsync(ItemSearchParameters p) =>
        await GetOrDefaultAsync<PagedResult<ItemDto>>($"api/items{ToQuery(p)}");

    public async Task<ItemDto?> GetItemAsync(int id) =>
        await GetOrDefaultAsync<ItemDto>($"api/items/{id}");

    public async Task<ItemDto?> CreateItemAsync(CreateItemRequest request)
    {
        var resp = await _http.PostAsJsonAsync("api/items", request);
        return resp.IsSuccessStatusCode ? await resp.Content.ReadFromJsonAsync<ItemDto>() : null;
    }

    public async Task<bool> UpdateItemAsync(int id, UpdateItemRequest request)
    {
        var resp = await _http.PutAsJsonAsync($"api/items/{id}", request);
        return resp.IsSuccessStatusCode;
    }

    public async Task<bool> DeleteItemAsync(int id)
    {
        var resp = await _http.DeleteAsync($"api/items/{id}");
        return resp.IsSuccessStatusCode;
    }

    // ----- Lookups -----
    public async Task<IReadOnlyList<CategoryDto>?> GetCategoriesAsync() =>
        await GetOrDefaultAsync<IReadOnlyList<CategoryDto>>("api/categories");

    public async Task<IReadOnlyList<LocationDto>?> GetLocationsAsync() =>
        await GetOrDefaultAsync<IReadOnlyList<LocationDto>>("api/locations");

    // ----- Items -----
    public async Task<IReadOnlyList<ItemDto>?> GetMyItemsAsync()
    {
        var resp = await _http.GetAsync("api/items/mine");
        return resp.IsSuccessStatusCode ? await resp.Content.ReadFromJsonAsync<IReadOnlyList<ItemDto>>() : null;
    }

    public async Task<(ClaimDto? Claim, string? Error)> CreateClaimAsync(int itemId, CreateClaimRequest request)
    {
        var resp = await _http.PostAsJsonAsync($"api/items/{itemId}/claims", request);
        return resp.IsSuccessStatusCode
            ? (await resp.Content.ReadFromJsonAsync<ClaimDto>(), null)
            : (null, await ReadErrorAsync(resp));
    }

    public async Task<IReadOnlyList<ClaimDto>?> GetMyClaimsAsync() =>
        await GetOrDefaultAsync<IReadOnlyList<ClaimDto>>("api/claims/mine");

    public async Task<ClaimDto?> ReviewClaimAsync(int id, ReviewClaimRequest request)
    {
        var resp = await _http.PostAsJsonAsync($"api/claims/{id}/review", request);
        return resp.IsSuccessStatusCode ? await resp.Content.ReadFromJsonAsync<ClaimDto>() : null;
    }

    // ----- Claims (item-level, staff/admin) -----
    public async Task<IReadOnlyList<ClaimDto>?> GetItemClaimsAsync(int itemId) =>
        await GetOrDefaultAsync<IReadOnlyList<ClaimDto>>($"api/items/{itemId}/claims");

    public async Task<IReadOnlyList<ClaimDto>?> GetAllClaimsAsync() =>
        await GetOrDefaultAsync<IReadOnlyList<ClaimDto>>("api/claims");

    // ----- Matches -----
    public async Task<IReadOnlyList<MatchDto>?> GetMyMatchesAsync() =>
        await GetOrDefaultAsync<IReadOnlyList<MatchDto>>("api/matches");

    public async Task<IReadOnlyList<MatchDto>?> GenerateMatchesAsync(int itemId)
    {
        var resp = await _http.PostAsync($"api/items/{itemId}/matches", null);
        return resp.IsSuccessStatusCode ? await resp.Content.ReadFromJsonAsync<IReadOnlyList<MatchDto>>() : null;
    }

    public async Task<bool> DismissMatchAsync(int id)
    {
        var resp = await _http.PostAsync($"api/matches/{id}/dismiss", null);
        return resp.IsSuccessStatusCode;
    }

    // ----- Notifications -----
    public async Task<IReadOnlyList<NotificationDto>?> GetMyNotificationsAsync() =>
        await GetOrDefaultAsync<IReadOnlyList<NotificationDto>>("api/notifications");

    public async Task<bool> MarkNotificationReadAsync(int id)
    {
        var resp = await _http.PostAsync($"api/notifications/{id}/read", null);
        return resp.IsSuccessStatusCode;
    }

    // ----- Images -----
    public async Task<IReadOnlyList<ImageDto>?> GetItemImagesAsync(int itemId) =>
        await GetOrDefaultAsync<IReadOnlyList<ImageDto>>($"api/items/{itemId}/images");

    public async Task<ImageDto?> UploadImageAsync(int itemId, string fileName, byte[] content, string contentType, bool isPrimary)
    {
        var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(content);
        fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        form.Add(fileContent, "file", fileName);

        var url = $"api/items/{itemId}/images?isPrimary={(isPrimary ? "true" : "false")}";
        var resp = await _http.PostAsync(url, form);
        return resp.IsSuccessStatusCode ? await resp.Content.ReadFromJsonAsync<ImageDto>() : null;
    }

    public async Task<bool> DeleteImageAsync(int itemId, int imageId)
    {
        var resp = await _http.DeleteAsync($"api/items/{itemId}/images/{imageId}");
        return resp.IsSuccessStatusCode;
    }

    public string? GetImageUrl(string? path)
    {
        if (string.IsNullOrEmpty(path) || _http.BaseAddress is null)
            return path;
        return new Uri(_http.BaseAddress, path).ToString();
    }

    /// <summary>GET that returns default instead of throwing when the API answers with an error status.</summary>
    private async Task<T?> GetOrDefaultAsync<T>(string url)
    {
        try
        {
            var resp = await _http.GetAsync(url);
            return resp.IsSuccessStatusCode ? await resp.Content.ReadFromJsonAsync<T>() : default;
        }
        catch (HttpRequestException)
        {
            // API unreachable: callers show their "could not load" message.
            return default;
        }
    }

    /// <summary>Extracts the "error" message from an API error response, or validation errors from a 400.</summary>
    private static async Task<string> ReadErrorAsync(HttpResponseMessage resp)
    {
        try
        {
            var body = await resp.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            if (body.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                if (body.TryGetProperty("error", out var error) && error.ValueKind == System.Text.Json.JsonValueKind.String)
                    return error.GetString()!;
                if (body.TryGetProperty("errors", out var errors) && errors.ValueKind == System.Text.Json.JsonValueKind.Object)
                    return string.Join(" ", errors.EnumerateObject()
                        .SelectMany(p => p.Value.EnumerateArray().Select(v => v.GetString())));
            }
        }
        catch (Exception)
        {
            // Body was empty or not JSON; fall through to the generic message.
        }
        return $"Request failed ({(int)resp.StatusCode}).";
    }

    private static string ToQuery(ItemSearchParameters p)
    {
        var parts = new List<string>();
        if (p.Type.HasValue) parts.Add($"type={(int)p.Type.Value}");
        if (p.Status.HasValue) parts.Add($"status={(int)p.Status.Value}");
        if (p.CategoryId.HasValue) parts.Add($"categoryId={p.CategoryId.Value}");
        if (p.LocationId.HasValue) parts.Add($"locationId={p.LocationId.Value}");
        if (!string.IsNullOrWhiteSpace(p.SearchTerm)) parts.Add($"searchTerm={Uri.EscapeDataString(p.SearchTerm)}");
        if (p.FromDate.HasValue) parts.Add($"fromDate={p.FromDate.Value:o}");
        if (p.ToDate.HasValue) parts.Add($"toDate={p.ToDate.Value:o}");
        if (p.Page > 1) parts.Add($"page={p.Page}");
        if (p.PageSize != 20) parts.Add($"pageSize={p.PageSize}");
        return parts.Count == 0 ? string.Empty : "?" + string.Join("&", parts);
    }
}
