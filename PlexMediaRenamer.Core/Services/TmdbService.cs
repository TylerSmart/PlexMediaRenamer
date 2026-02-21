using System.Net.Http.Json;
using PlexMediaRenamer.Core.Models;

namespace PlexMediaRenamer.Core.Services;

public class TmdbService : IDisposable
{
    private readonly HttpClient _client;
    private readonly string? _apiKey;

    public TmdbService(string? apiKey = null, string? accessToken = null)
    {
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
        var url = BuildUrl("search/tv", $"query={Uri.EscapeDataString(query)}");
        var response = await _client.GetFromJsonAsync<TmdbSearchResponse<TmdbTvResult>>(url);
        return response?.Results ?? [];
    }

    public async Task<List<TmdbMovieResult>> SearchMovieAsync(string query)
    {
        var url = BuildUrl("search/movie", $"query={Uri.EscapeDataString(query)}");
        var response = await _client.GetFromJsonAsync<TmdbSearchResponse<TmdbMovieResult>>(url);
        return response?.Results ?? [];
    }

    public async Task<TmdbTvDetails?> GetTvDetailsAsync(int seriesId)
    {
        var url = BuildUrl($"tv/{seriesId}");
        return await _client.GetFromJsonAsync<TmdbTvDetails>(url);
    }

    public async Task<TmdbSeasonDetails?> GetSeasonDetailsAsync(int seriesId, int seasonNumber)
    {
        var url = BuildUrl($"tv/{seriesId}/season/{seasonNumber}");
        return await _client.GetFromJsonAsync<TmdbSeasonDetails>(url);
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
