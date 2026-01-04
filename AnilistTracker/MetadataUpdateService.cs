using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AnilistTracker;

/// <summary>
/// Service that runs on startup to apply cached AniList IDs to series metadata.
/// </summary>
public class MetadataUpdateService : IHostedService
{
    private readonly ILibraryManager _libraryManager;
    private readonly AniListIdCache _idCache;
    private readonly ILogger<MetadataUpdateService> _logger;

    public MetadataUpdateService(
        ILibraryManager libraryManager,
        AniListIdCache idCache,
        ILogger<MetadataUpdateService> logger)
    {
        _libraryManager = libraryManager;
        _idCache = idCache;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("AniList Tracker: Metadata Update Service starting...");

        try
        {
            var pendingUpdates = _idCache.GetPendingUpdates();

            if (pendingUpdates.Count == 0)
            {
                _logger.LogInformation("AniList Tracker: No pending metadata updates");
                return;
            }

            _logger.LogInformation(
                "AniList Tracker: Found {Count} pending AniList ID updates to apply",
                pendingUpdates.Count);

            int successCount = 0;
            int failCount = 0;

            foreach (var (seriesIdStr, cachedId) in pendingUpdates)
            {
                if (!Guid.TryParse(seriesIdStr, out var seriesId))
                {
                    _logger.LogWarning(
                        "AniList Tracker: Invalid series ID in cache: {SeriesId}",
                        seriesIdStr);
                    continue;
                }

                try
                {
                    // Find the series in the library
                    var series = _libraryManager.GetItemById(seriesId) as Series;

                    if (series == null)
                    {
                        _logger.LogWarning(
                            "AniList Tracker: Series not found in library: '{SeriesName}' (ID: {SeriesId})",
                            cachedId.SeriesName,
                            seriesId);
                        
                        // Remove from cache since series doesn't exist
                        _idCache.RemovePendingUpdate(seriesId);
                        failCount++;
                        continue;
                    }

                    // Check if AniList ID is already set
                    if (series.ProviderIds.TryGetValue("AniList", out var existingId) && 
                        existingId == cachedId.AniListId)
                    {
                        _logger.LogDebug(
                            "AniList Tracker: Series '{SeriesName}' already has correct AniList ID: {AniListId}",
                            series.Name,
                            cachedId.AniListId);
                        
                        _idCache.RemovePendingUpdate(seriesId);
                        successCount++;
                        continue;
                    }

                    // Update the provider ID in the series metadata (in-memory)
                    series.ProviderIds["AniList"] = cachedId.AniListId;

                    _logger.LogInformation(
                        "AniList Tracker: Set AniList ID {AniListId} for '{SeriesName}' (in-memory). " +
                        "To persist permanently, manually edit the show's metadata in Jellyfin and add AniList ID: {AniListId}",
                        cachedId.AniListId,
                        series.Name,
                        cachedId.AniListId);

                    // Remove from cache after successful update
                    _idCache.RemovePendingUpdate(seriesId);
                    successCount++;
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "AniList Tracker: Failed to update metadata for series '{SeriesName}' (ID: {SeriesId})",
                        cachedId.SeriesName,
                        seriesId);
                    failCount++;
                }

                // Small delay to avoid overwhelming the system
                await Task.Delay(100, cancellationToken);
            }

            _logger.LogInformation(
                "AniList Tracker: Metadata update completed. Success: {SuccessCount}, Failed: {FailCount}",
                successCount,
                failCount);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "AniList Tracker: Error in metadata update service");
        }

        return;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("AniList Tracker: Metadata Update Service stopped");
        return Task.CompletedTask;
    }
}

