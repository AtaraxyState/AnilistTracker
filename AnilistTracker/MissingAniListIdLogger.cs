using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Text.Json;
using MediaBrowser.Common.Configuration;
using Microsoft.Extensions.Logging;

namespace AnilistTracker;

/// <summary>
/// Logs anime that couldn't be matched with an AniList ID for manual review.
/// </summary>
public class MissingAniListIdLogger
{
    private readonly ILogger<MissingAniListIdLogger> _logger;
    private readonly IApplicationPaths _applicationPaths;
    private readonly ConcurrentDictionary<Guid, MissingAniListEntry> _missingEntries;
    private readonly string _logFilePath;
    private readonly object _fileLock = new object();

    public MissingAniListIdLogger(ILogger<MissingAniListIdLogger> logger, IApplicationPaths applicationPaths)
    {
        _logger = logger;
        _applicationPaths = applicationPaths;
        _missingEntries = new ConcurrentDictionary<Guid, MissingAniListEntry>();
        _logFilePath = Path.Combine(applicationPaths.PluginConfigurationsPath, "anilist-missing-ids.json");
        LoadMissingEntries();
    }

    /// <summary>
    /// Logs an anime that couldn't be matched with an AniList ID.
    /// </summary>
    /// <param name="seriesId">The Jellyfin series ID</param>
    /// <param name="seriesName">The series name</param>
    /// <param name="providerIds">The existing provider IDs (for reference)</param>
    public void LogMissingId(Guid seriesId, string seriesName, string providerIds)
    {
        var entry = new MissingAniListEntry
        {
            SeriesId = seriesId,
            SeriesName = seriesName,
            ProviderIds = providerIds,
            FirstSeenAt = DateTime.UtcNow,
            AttemptCount = 1
        };

        _missingEntries.AddOrUpdate(
            seriesId,
            entry,
            (key, existing) =>
            {
                existing.LastSeenAt = DateTime.UtcNow;
                existing.AttemptCount++;
                return existing;
            });

        SaveMissingEntries();

        _logger.LogWarning(
            "✗ Missing AniList ID logged: '{SeriesName}' (ID: {SeriesId}) - Attempt #{Attempts}",
            seriesName,
            seriesId,
            entry.AttemptCount);
    }

    /// <summary>
    /// Removes an entry from the missing log (called when ID is found).
    /// </summary>
    /// <param name="seriesId">The series ID to remove</param>
    public void RemoveEntry(Guid seriesId)
    {
        if (_missingEntries.TryRemove(seriesId, out var entry))
        {
            SaveMissingEntries();
            _logger.LogInformation(
                "✓ Removed '{SeriesName}' from missing IDs log",
                entry.SeriesName);
        }
    }

    /// <summary>
    /// Gets all missing entries for manual review.
    /// </summary>
    public ConcurrentDictionary<Guid, MissingAniListEntry> GetMissingEntries() => _missingEntries;

    private void LoadMissingEntries()
    {
        if (!File.Exists(_logFilePath))
        {
            _logger.LogInformation("No existing missing AniList IDs log found");
            return;
        }

        try
        {
            lock (_fileLock)
            {
                var json = File.ReadAllText(_logFilePath);
                var entries = JsonSerializer.Deserialize<MissingAniListEntry[]>(json);
                if (entries != null)
                {
                    foreach (var entry in entries)
                    {
                        _missingEntries.TryAdd(entry.SeriesId, entry);
                    }
                }
                _logger.LogInformation(
                    "Loaded {Count} missing AniList ID entries from log file: {Path}",
                    _missingEntries.Count,
                    _logFilePath);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error loading missing AniList IDs log from {Path}", _logFilePath);
        }
    }

    private void SaveMissingEntries()
    {
        try
        {
            lock (_fileLock)
            {
                var entries = _missingEntries.Values
                    .OrderByDescending(e => e.LastSeenAt ?? e.FirstSeenAt)
                    .ToArray();
                
                var json = JsonSerializer.Serialize(entries, new JsonSerializerOptions 
                { 
                    WriteIndented = true 
                });
                
                File.WriteAllText(_logFilePath, json);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error saving missing AniList IDs log to {Path}", _logFilePath);
        }
    }
}

/// <summary>
/// Represents an anime that couldn't be matched with an AniList ID.
/// </summary>
public class MissingAniListEntry
{
    /// <summary>
    /// The Jellyfin series ID.
    /// </summary>
    public Guid SeriesId { get; set; }

    /// <summary>
    /// The series name as it appears in Jellyfin.
    /// </summary>
    public string SeriesName { get; set; } = string.Empty;

    /// <summary>
    /// The existing provider IDs (for reference when manually searching).
    /// </summary>
    public string ProviderIds { get; set; } = string.Empty;

    /// <summary>
    /// When this entry was first logged.
    /// </summary>
    public DateTime FirstSeenAt { get; set; }

    /// <summary>
    /// When this entry was last encountered (for recurring attempts).
    /// </summary>
    public DateTime? LastSeenAt { get; set; }

    /// <summary>
    /// Number of times we've attempted to find this anime's AniList ID.
    /// </summary>
    public int AttemptCount { get; set; }
}

