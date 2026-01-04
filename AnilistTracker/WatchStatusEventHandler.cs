using System;
using System.Linq;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace AnilistTracker;

/// <summary>
/// Handles watch status changes to sync with AniList.
/// </summary>
public class WatchStatusEventHandler
{
    private readonly IUserManager _userManager;
    private readonly IUserDataManager _userDataManager;
    private readonly ILogger<WatchStatusEventHandler> _logger;
    private readonly AniListApiClient _anilistClient;
    private readonly Services.AniListProgressUpdater _progressUpdater;
    private readonly MissingAniListIdLogger _missingIdLogger;

    public WatchStatusEventHandler(
        IUserManager userManager,
        IUserDataManager userDataManager,
        ILogger<WatchStatusEventHandler> logger,
        AniListApiClient anilistClient,
        Services.AniListProgressUpdater progressUpdater,
        MissingAniListIdLogger missingIdLogger)
    {
        _userManager = userManager;
        _userDataManager = userDataManager;
        _logger = logger;
        _anilistClient = anilistClient;
        _progressUpdater = progressUpdater;
        _missingIdLogger = missingIdLogger;
    }

    /// <summary>
    /// Handles the UserDataSaved event when watch status changes.
    /// </summary>
    public async void HandleUserDataSaved(object? sender, UserDataSaveEventArgs e)
    {
        try
        {
            // Handle both Series (for status sync) and Episodes (for progress tracking)
            if (e.Item is Series series)
            {
                await HandleSeriesStatusChange(series, e.UserId, e.UserData);
            }
            else if (e.Item is Episode episode)
            {
                await HandleEpisodeStatusChange(episode, e.UserId, e.UserData);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error handling watch status change");
        }
    }

    /// <summary>
    /// Handles when an episode is marked as played.
    /// </summary>
    private async Task HandleEpisodeStatusChange(Episode episode, Guid userId, UserItemData userData)
    {
        try
        {
            // Only process if the episode was just marked as played
            if (!userData.Played)
            {
                return;
            }

            // Get user information
            var user = _userManager.GetUserById(userId);
            if (user == null)
            {
                _logger.LogWarning("AniList Tracker: Could not find user with ID {UserId}", userId);
                return;
            }

            // Get series information
            var series = episode.Series;
            if (series == null)
            {
                _logger.LogWarning("AniList Tracker: Episode '{EpisodeName}' has no parent series", episode.Name);
                return;
            }

            var seriesName = series.Name ?? "Unknown Series";
            var seasonNumber = episode.Season?.IndexNumber ?? 0;
            var episodeNumber = episode.IndexNumber ?? 0;

            // Get AniList ID
            string? anilistId = null;
            if (series.ProviderIds != null && series.ProviderIds.TryGetValue("AniList", out var id))
            {
                anilistId = id;
            }

            // FALLBACK: If no AniList ID found, search the AniList API
            if (string.IsNullOrEmpty(anilistId))
            {
                _logger.LogDebug(
                    "AniList Tracker: No AniList ID in metadata for '{SeriesName}', attempting API search...",
                    seriesName);

                var searchResult = await _anilistClient.SearchAnimeByTitleAsync(seriesName);
                if (searchResult.HasValue)
                {
                    anilistId = searchResult.Value.ToString();
                    _logger.LogInformation(
                        "AniList Tracker: Successfully found AniList ID via API search: {AniListId}",
                        anilistId);

                    // Cache the AniList ID in memory
                    if (series.ProviderIds != null)
                    {
                        series.ProviderIds["AniList"] = anilistId;
                    }
                    
                    // Remove from missing log if it was there
                    _missingIdLogger.RemoveEntry(series.Id);
                }
                else
                {
                    // Log this anime to the missing IDs file for manual review
                    var providerIdsStr = series.ProviderIds != null 
                        ? string.Join(", ", series.ProviderIds.Select(kv => $"{kv.Key}={kv.Value}"))
                        : "None";
                    
                    _missingIdLogger.LogMissingId(series.Id, seriesName, providerIdsStr);
                    _logger.LogWarning(
                        "AniList Tracker: Cannot track '{SeriesName}' S{Season:D2}E{Episode:D2} - no AniList ID found",
                        seriesName,
                        seasonNumber,
                        episodeNumber);
                    return;
                }
            }

            if (!int.TryParse(anilistId, out var anilistIdInt))
            {
                _logger.LogWarning(
                    "AniList Tracker: Invalid AniList ID format: {AniListId}",
                    anilistId);
                return;
            }

            _logger.LogInformation(
                "AniList Tracker: User '{UserName}' marked '{SeriesName}' S{Season:D2}E{Episode:D2} as played",
                user.Username,
                seriesName,
                seasonNumber,
                episodeNumber);

            // Update progress on AniList (just the episode count, not status)
            if (episodeNumber > 0)
            {
                // Get total episode count to determine if this is the final episode
                int? totalEpisodes = null;
                var allEpisodes = series.GetRecursiveChildren(e => e is Episode).Cast<Episode>();
                if (allEpisodes.Any())
                {
                    totalEpisodes = allEpisodes.Count();
                }

                var success = await _progressUpdater.UpdateProgressAsync(
                    user.Id,
                    anilistIdInt,
                    episodeNumber,
                    totalEpisodes);

                if (success)
                {
                    _logger.LogInformation(
                        "✓ AniList progress updated: '{SeriesName}' → Episode {Episode}" + (totalEpisodes.HasValue ? $" of {totalEpisodes.Value}" : ""),
                        seriesName,
                        episodeNumber);
                }
                else
                {
                    _logger.LogWarning(
                        "✗ Failed to update AniList progress for '{SeriesName}' Episode {Episode}. User may not have linked their AniList account.",
                        seriesName,
                        episodeNumber);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error handling episode status change");
        }
    }

    /// <summary>
    /// Handles when a series watch status changes.
    /// </summary>
    private async Task HandleSeriesStatusChange(Series series, Guid userId, UserItemData userData)
    {
        try
        {
            // Get the user
            var user = _userManager.GetUserById(userId);
            if (user == null)
            {
                _logger.LogWarning("AniList Tracker: Could not find user with ID {UserId}", userId);
                return;
            }

            // Get AniList ID
            string? anilistId = null;
            if (series.ProviderIds != null && series.ProviderIds.TryGetValue("AniList", out var id))
            {
                anilistId = id;
            }

            // FALLBACK: If no AniList ID found, search the AniList API
            if (string.IsNullOrEmpty(anilistId))
            {
                _logger.LogDebug(
                    "AniList Tracker: No AniList ID in metadata for '{SeriesName}', attempting API search...",
                    series.Name);

                var searchResult = await _anilistClient.SearchAnimeByTitleAsync(series.Name);
                if (searchResult.HasValue)
                {
                    anilistId = searchResult.Value.ToString();
                    _logger.LogInformation(
                        "AniList Tracker: Successfully found AniList ID via API search: {AniListId}",
                        anilistId);

                    // Cache the AniList ID in memory
                    if (series.ProviderIds != null)
                    {
                        series.ProviderIds["AniList"] = anilistId;
                    }
                    
                    // Remove from missing log if it was there
                    _missingIdLogger.RemoveEntry(series.Id);
                }
                else
                {
                    // Log this anime to the missing IDs file for manual review
                    var providerIdsStr = series.ProviderIds != null 
                        ? string.Join(", ", series.ProviderIds.Select(kv => $"{kv.Key}={kv.Value}"))
                        : "None";
                    
                    _missingIdLogger.LogMissingId(series.Id, series.Name, providerIdsStr);
                    _logger.LogWarning(
                        "AniList Tracker: Cannot sync '{SeriesName}' - no AniList ID found",
                        series.Name);
                    return;
                }
            }

            if (!int.TryParse(anilistId, out var anilistIdInt))
            {
                _logger.LogWarning(
                    "AniList Tracker: Invalid AniList ID format: {AniListId}",
                    anilistId);
                return;
            }

            // Get all episodes and count which ones are actually watched by this user
            var allEpisodes = series.GetRecursiveChildren(e => e is Episode).Cast<Episode>().ToList();
            var totalEpisodeCount = allEpisodes.Count;
            
            // Count actually watched episodes by checking their UserData
            var watchedEpisodesCount = allEpisodes.Count(ep =>
            {
                var epUserData = _userDataManager.GetUserData(user, ep);
                return epUserData != null && epUserData.Played;
            });

            _logger.LogDebug(
                "AniList Tracker: Series '{SeriesName}' status change - {WatchedCount}/{TotalCount} episodes watched",
                series.Name,
                watchedEpisodesCount,
                totalEpisodeCount);

            // Determine the status to set on AniList based on actual watch progress
            string? anilistStatus = null;
            int? progress = null;

            if (watchedEpisodesCount == 0)
            {
                // No episodes watched → Don't update status (or could set to PLANNING)
                _logger.LogDebug(
                    "AniList Tracker: Series '{SeriesName}' has no watched episodes for '{UserName}', skipping AniList update",
                    series.Name,
                    user.Username);
                return;
            }
            else if (watchedEpisodesCount >= totalEpisodeCount && totalEpisodeCount > 0)
            {
                // All episodes watched → Set to COMPLETED
                anilistStatus = "COMPLETED";
                progress = watchedEpisodesCount;
                
                _logger.LogInformation(
                    "AniList Tracker: Series '{SeriesName}' completed by '{UserName}' → Setting AniList status to COMPLETED ({Progress}/{Total} episodes)",
                    series.Name,
                    user.Username,
                    progress,
                    totalEpisodeCount);
            }
            else
            {
                // Some episodes watched but not all → Set to CURRENT (Watching)
                anilistStatus = "CURRENT";
                progress = watchedEpisodesCount;
                
                _logger.LogInformation(
                    "AniList Tracker: Series '{SeriesName}' in progress by '{UserName}' → Setting AniList status to WATCHING ({Progress}/{Total} episodes)",
                    series.Name,
                    user.Username,
                    progress,
                    totalEpisodeCount);
            }

            // Update AniList
            if (anilistStatus != null && progress.HasValue)
            {
                var success = await _progressUpdater.UpdateProgressWithStatusAsync(
                    user.Id,
                    anilistIdInt,
                    progress.Value,
                    anilistStatus);

                if (success)
                {
                    _logger.LogInformation(
                        "✓ AniList status synced: '{SeriesName}' → {Status} ({Progress} episodes)",
                        series.Name,
                        anilistStatus,
                        progress.Value);
                }
                else
                {
                    _logger.LogWarning(
                        "✗ Failed to sync AniList status for '{SeriesName}'. User may not have linked their AniList account.",
                        series.Name);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error handling watch status change");
        }
    }
}

