using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PlexMediaRenamer.Core.Services;

public class FileCacheService
{
    private readonly string _cacheDir;
    private readonly TimeSpan _expiration;

    public FileCacheService(string? cacheDir = null, TimeSpan? expiration = null)
    {
        _cacheDir = cacheDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PlexMediaRenamer", "cache");
        _expiration = expiration ?? TimeSpan.FromDays(7);
        Directory.CreateDirectory(_cacheDir);
    }

    public T? Get<T>(string key)
    {
        var path = GetCachePath(key);
        if (!File.Exists(path))
            return default;

        try
        {
            var json = File.ReadAllText(path);
            var entry = JsonSerializer.Deserialize<CacheEntry<T>>(json);
            if (entry == null || DateTime.UtcNow - entry.Timestamp > _expiration)
            {
                File.Delete(path);
                return default;
            }

            return entry.Data;
        }
        catch
        {
            try { File.Delete(path); } catch { }
            return default;
        }
    }

    public void Set<T>(string key, T data)
    {
        var entry = new CacheEntry<T> { Data = data, Timestamp = DateTime.UtcNow };
        var path = GetCachePath(key);
        var json = JsonSerializer.Serialize(entry);
        File.WriteAllText(path, json);
    }

    private string GetCachePath(string key)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        return Path.Combine(_cacheDir, $"{hash}.json");
    }

    private sealed class CacheEntry<T>
    {
        [JsonPropertyName("data")]
        public T? Data { get; set; }

        [JsonPropertyName("timestamp")]
        public DateTime Timestamp { get; set; }
    }
}
