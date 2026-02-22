using System.Net.Http.Json;
using PlexMediaRenamer.Core.Models;

namespace PlexMediaRenamer.Core.Services;

public class TmdbService : IDisposable
{
    private readonly HttpClient _client;
    private readonly string? _apiKey;
    private readonly FileCacheService _cache;

    public TmdbService(string? apiKey = null, string? accessToken = null, FileCacheService? cache = null)
    {
        _cache = cache ?? new FileCacheService();
        _client = new HttpClient
        {
            BaseAddress = new Uri("https://api.themoviedb.org/3/")
        };
        _client.DefaultRequestHeaders.Accept.Add(
            new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("application/json"));

        if (!string.IsNullOrWhiteSpace(accessToken))
        {
            _client.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        }
        else
        {
            _apiKey = apiKey;
        }
    }

    public async Task<List<TmdbTvResult>> SearchTvAsync(string query)
    {
        var cacheKey = $"tv_search:{query.ToLowerInvariant()}";
        var cached = _cache.Get<List<TmdbTvResult>>(cacheKey);
        if (cached != null)
            return cached;

        var url = BuildUrl("search/tv", $"query={Uri.EscapeDataString(query)}");
        var response = await _client.GetFromJsonAsync<TmdbSearchResponse<TmdbTvResult>>(url);
        var results = response?.Results ?? [];
        _cache.Set(cacheKey, results);
        return results;
    }

    public async Task<List<TmdbMovieResult>> SearchMovieAsync(string query)
    {
        var cacheKey = $"movie_search:{query.ToLowerInvariant()}";
        var cached = _cache.Get<List<TmdbMovieResult>>(cacheKey);
        if (cached != null)
            return cached;

        var url = BuildUrl("search/movie", $"query={Uri.EscapeDataString(query)}");
        var response = await _client.GetFromJsonAsync<TmdbSearchResponse<TmdbMovieResult>>(url);
        var results = response?.Results ?? [];
        _cache.Set(cacheKey, results);
        return results;
    }

    public async Task<TmdbTvDetails?> GetTvDetailsAsync(int seriesId)
    {
        var cacheKey = $"tv_details:{seriesId}";
        var cached = _cache.Get<TmdbTvDetails>(cacheKey);
        if (cached != null)
            return cached;

        var url = BuildUrl($"tv/{seriesId}");
        var result = await _client.GetFromJsonAsync<TmdbTvDetails>(url);
        if (result != null)
            _cache.Set(cacheKey, result);
        return result;
    }

    public async Task<TmdbSeasonDetails?> GetSeasonDetailsAsync(int seriesId, int seasonNumber)
    {
        var cacheKey = $"season_details:{seriesId}:{seasonNumber}";
        var cached = _cache.Get<TmdbSeasonDetails>(cacheKey);
        if (cached != null)
            return cached;

        var url = BuildUrl($"tv/{seriesId}/season/{seasonNumber}");
        var result = await _client.GetFromJsonAsync<TmdbSeasonDetails>(url);
        if (result != null)
            _cache.Set(cacheKey, result);
        return result;
    }

    private string BuildUrl(string path, string? extraQuery = null)
    {
        var parts = new List<string>();

        if (_apiKey != null)
            parts.Add($"api_key={_apiKey}");

        if (!string.IsNullOrEmpty(extraQuery))
            parts.Add(extraQuery);

        return parts.Count > 0 ? $"{path}?{string.Join("&", parts)}" : path;
    }

    public void Dispose()
    {
        _client.Dispose();
        GC.SuppressFinalize(this);
    }
}
