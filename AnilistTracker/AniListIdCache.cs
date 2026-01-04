using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AnilistTracker;

/// <summary>
/// Manages a cache of discovered AniList IDs that need to be persisted to metadata.
/// </summary>
public class AniListIdCache
{
    private readonly string _cacheFilePath;
    private readonly ILogger<AniListIdCache> _logger;
    private readonly object _lock = new object();

    public AniListIdCache(string pluginDataPath, ILogger<AniListIdCache> logger)
    {
        _cacheFilePath = Path.Combine(pluginDataPath, "anilist-id-cache.json");
        _logger = logger;
    }

    /// <summary>
    /// Adds a series ID and its corresponding AniList ID to the cache for later persistence.
    /// </summary>
    public async Task AddPendingUpdateAsync(Guid seriesId, string anilistId, string seriesName)
    {
        try
        {
            lock (_lock)
            {
                var cache = LoadCache();
                
                if (cache.ContainsKey(seriesId.ToString()))
                {
                    // Already cached
                    return;
                }

                cache[seriesId.ToString()] = new CachedAniListId
                {
                    AniListId = anilistId,
                    SeriesName = seriesName,
                    DiscoveredAt = DateTime.UtcNow
                };

                SaveCache(cache);
            }

            _logger.LogInformation(
                "AniList ID Cache: Added pending update for '{SeriesName}' (ID: {SeriesId}) -> AniList: {AniListId}",
                seriesName,
                seriesId,
                anilistId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to add pending AniList ID update to cache");
        }

        await Task.CompletedTask;
    }

    /// <summary>
    /// Gets all pending AniList ID updates.
    /// </summary>
    public Dictionary<string, CachedAniListId> GetPendingUpdates()
    {
        lock (_lock)
        {
            return LoadCache();
        }
    }

    /// <summary>
    /// Removes a series from the pending updates cache.
    /// </summary>
    public void RemovePendingUpdate(Guid seriesId)
    {
        try
        {
            lock (_lock)
            {
                var cache = LoadCache();
                
                if (cache.Remove(seriesId.ToString()))
                {
                    SaveCache(cache);
                    _logger.LogDebug("AniList ID Cache: Removed pending update for series {SeriesId}", seriesId);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to remove pending update from cache");
        }
    }

    /// <summary>
    /// Clears all pending updates.
    /// </summary>
    public void ClearAll()
    {
        try
        {
            lock (_lock)
            {
                if (File.Exists(_cacheFilePath))
                {
                    File.Delete(_cacheFilePath);
                    _logger.LogInformation("AniList ID Cache: Cleared all pending updates");
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to clear cache file");
        }
    }

    private Dictionary<string, CachedAniListId> LoadCache()
    {
        if (!File.Exists(_cacheFilePath))
        {
            return new Dictionary<string, CachedAniListId>();
        }

        try
        {
            var json = File.ReadAllText(_cacheFilePath);
            return JsonSerializer.Deserialize<Dictionary<string, CachedAniListId>>(json)
                ?? new Dictionary<string, CachedAniListId>();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load AniList ID cache, starting fresh");
            return new Dictionary<string, CachedAniListId>();
        }
    }

    private void SaveCache(Dictionary<string, CachedAniListId> cache)
    {
        try
        {
            var directory = Path.GetDirectoryName(_cacheFilePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var json = JsonSerializer.Serialize(cache, new JsonSerializerOptions 
            { 
                WriteIndented = true 
            });
            File.WriteAllText(_cacheFilePath, json);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save AniList ID cache");
        }
    }
}

/// <summary>
/// Represents a cached AniList ID waiting to be persisted to metadata.
/// </summary>
public class CachedAniListId
{
    public string AniListId { get; set; } = string.Empty;
    public string SeriesName { get; set; } = string.Empty;
    public DateTime DiscoveredAt { get; set; }
}

