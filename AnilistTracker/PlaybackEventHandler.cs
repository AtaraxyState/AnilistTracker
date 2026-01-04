using System;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using Microsoft.Extensions.Logging;

namespace AnilistTracker;

/// <summary>
/// Handles playback events to track when users finish watching episodes.
/// </summary>
public class PlaybackEventHandler
{
    private readonly ISessionManager _sessionManager;
    private readonly IUserManager _userManager;
    private readonly ILogger<PlaybackEventHandler> _logger;
    private readonly AniListApiClient _anilistClient;
    private readonly AniListIdCache _idCache;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlaybackEventHandler"/> class.
    /// </summary>
    /// <param name="sessionManager">The session manager.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="anilistClient">The AniList API client.</param>
    /// <param name="idCache">The AniList ID cache.</param>
    public PlaybackEventHandler(
        ISessionManager sessionManager,
        IUserManager userManager,
        ILogger<PlaybackEventHandler> logger,
        AniListApiClient anilistClient,
        AniListIdCache idCache)
    {
        _sessionManager = sessionManager;
        _userManager = userManager;
        _logger = logger;
        _anilistClient = anilistClient;
        _idCache = idCache;
    }

    /// <summary>
    /// Handles the PlaybackStopped event.
    /// </summary>
    public async void HandlePlaybackStopped(PlaybackStopEventArgs e)
    {
        try
        {
            // Check if the item is an episode
            if (e.Item is not Episode episode)
            {
                return;
            }

            // Check if the episode was watched to completion (at least 90%)
            if (e.PlaybackPositionTicks == null || episode.RunTimeTicks == null)
            {
                return;
            }

            var percentWatched = (double)e.PlaybackPositionTicks / (double)episode.RunTimeTicks;
            if (percentWatched < 0.9)
            {
                _logger.LogDebug(
                    "Anilist Tracker: Episode {EpisodeName} only watched {Percent}%, skipping",
                    episode.Name,
                    percentWatched * 100);
                return;
            }

            // Get user information
            var user = _userManager.GetUserById(e.Session.UserId);
            if (user == null)
            {
                _logger.LogWarning("Anilist Tracker: Could not find user with ID {UserId}", e.Session.UserId);
                return;
            }

            // Get series information
            var series = episode.Series;
            var seriesName = series?.Name ?? "Unknown Series";
            var seasonNumber = episode.Season?.IndexNumber ?? 0;
            var episodeNumber = episode.IndexNumber ?? 0;

            // Debug: Log all available provider IDs from SERIES
            if (series?.ProviderIds != null && series.ProviderIds.Count > 0)
            {
                var providerIds = string.Join(", ", series.ProviderIds.Select(kvp => $"{kvp.Key}={kvp.Value}"));
                _logger.LogWarning("Anilist Tracker: Series '{SeriesName}' has Provider IDs: {ProviderIds}", seriesName, providerIds);
            }
            else
            {
                _logger.LogWarning("Anilist Tracker: Series '{SeriesName}' has NO Provider IDs", seriesName);
            }

            // Debug: Log all available provider IDs from EPISODE
            if (episode.ProviderIds != null && episode.ProviderIds.Count > 0)
            {
                var providerIds = string.Join(", ", episode.ProviderIds.Select(kvp => $"{kvp.Key}={kvp.Value}"));
                _logger.LogWarning("Anilist Tracker: Episode '{EpisodeName}' has Provider IDs: {ProviderIds}", episode.Name, providerIds);
            }
            else
            {
                _logger.LogWarning("Anilist Tracker: Episode '{EpisodeName}' has NO Provider IDs", episode.Name);
            }

            // Try to get AniList ID from the series (set by jellyfin-plugin-anilist)
            string? anilistId = null;
            if (series?.ProviderIds != null && series.ProviderIds.TryGetValue("AniList", out var id))
            {
                anilistId = id;
            }
            
            // Also check the episode itself for AniList ID
            if (anilistId == null && episode.ProviderIds != null && episode.ProviderIds.TryGetValue("AniList", out var episodeId))
            {
                anilistId = episodeId;
            }

            // FALLBACK: If no AniList ID found, search the AniList API
            if (string.IsNullOrEmpty(anilistId) && series != null)
            {
                _logger.LogDebug(
                    "Anilist Tracker: No AniList ID in metadata for '{SeriesName}', attempting API search...",
                    seriesName);

                // Try searching by series title
                var searchResult = await _anilistClient.SearchAnimeByTitleAsync(seriesName);
                if (searchResult.HasValue)
                {
                    anilistId = searchResult.Value.ToString();
                    _logger.LogInformation(
                        "Anilist Tracker: Successfully found AniList ID via API search: {AniListId}",
                        anilistId);

                    // Cache the AniList ID in memory for this session
                    series.ProviderIds["AniList"] = anilistId;
                    
                    // Queue this ID to be persisted to metadata on next Jellyfin startup
                    await _idCache.AddPendingUpdateAsync(series.Id, anilistId, seriesName);
                    
                    _logger.LogInformation(
                        "Anilist Tracker: Queued AniList ID {AniListId} for metadata update on next startup for '{SeriesName}'",
                        anilistId,
                        seriesName);
                }
            }

            // Log the completion with AniList ID if available
            if (!string.IsNullOrEmpty(anilistId))
            {
                _logger.LogInformation(
                    "Anilist Tracker: User '{UserName}' finished watching '{SeriesName}' S{Season:D2}E{Episode:D2} - {EpisodeName} (AniList ID: {AniListId})",
                    user.Username,
                    seriesName,
                    seasonNumber,
                    episodeNumber,
                    episode.Name,
                    anilistId);
            }
            else
            {
                _logger.LogWarning(
                    "Anilist Tracker: User '{UserName}' finished watching '{SeriesName}' S{Season:D2}E{Episode:D2} - {EpisodeName} (No AniList ID found - series may not be matched in AniList metadata provider)",
                    user.Username,
                    seriesName,
                    seasonNumber,
                    episodeNumber,
                    episode.Name);
            }

            // TODO: Here we will add the Anilist API integration to update the watch status using the anilistId
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Anilist Tracker: Error handling playback stopped event");
        }
    }
}

