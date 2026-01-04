using System;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using AnilistTracker.Configuration;
using Microsoft.Extensions.Logging;

namespace AnilistTracker.Services;

/// <summary>
/// Service for updating anime watch progress on AniList.
/// </summary>
public class AniListProgressUpdater
{
    private readonly Plugin _plugin;
    private readonly HttpClient _httpClient;
    private readonly ILogger<AniListProgressUpdater> _logger;
    private const string AniListApiUrl = "https://graphql.anilist.co";

    public AniListProgressUpdater(
        Plugin plugin,
        HttpClient httpClient,
        ILogger<AniListProgressUpdater> logger)
    {
        _plugin = plugin;
        _httpClient = httpClient;
        _logger = logger;
    }

    /// <summary>
    /// Updates the watch progress for a user on AniList.
    /// </summary>
    /// <param name="jellyfinUserId">The Jellyfin user ID</param>
    /// <param name="anilistId">The AniList anime ID</param>
    /// <param name="episodeNumber">The episode number that was watched</param>
    /// <param name="totalEpisodes">The total number of episodes in the series (if known)</param>
    /// <returns>True if successful, false otherwise</returns>
    public async Task<bool> UpdateProgressAsync(Guid jellyfinUserId, int anilistId, int episodeNumber, int? totalEpisodes = null)
    {
        try
        {
            // Get user's access token
            var config = _plugin.Configuration;
            var userMapping = config.UserMappings?.FirstOrDefault(m => 
                m.JellyfinUserId == jellyfinUserId && 
                m.IsActive && 
                !string.IsNullOrEmpty(m.AniListAccessToken));

            if (userMapping == null)
            {
                _logger.LogWarning(
                    "No active AniList mapping found for Jellyfin user {UserId}",
                    jellyfinUserId);
                return false;
            }

            _logger.LogInformation(
                "Updating AniList progress for user {AniListUser} ({JellyfinUserId}): Anime {AniListId} Episode {Episode}",
                userMapping.AniListUsername,
                jellyfinUserId,
                anilistId,
                episodeNumber);

            // Determine status based on episode progress and user settings
            string? statusToSet = null;
            if (userMapping.AutoUpdateStatus)
            {
                if (totalEpisodes.HasValue && episodeNumber >= totalEpisodes.Value)
                {
                    // Last episode or beyond - mark as completed
                    statusToSet = "COMPLETED";
                    _logger.LogDebug("Setting status to COMPLETED (episode {Episode} of {Total})", episodeNumber, totalEpisodes.Value);
                }
                else if (episodeNumber > 0)
                {
                    // Not the last episode - mark as watching
                    statusToSet = "CURRENT";
                    _logger.LogDebug("Setting status to CURRENT (watching) for episode {Episode}", episodeNumber);
                }
            }

            // GraphQL mutation to update progress (and optionally status)
            var mutation = statusToSet != null
                ? @"
                    mutation ($mediaId: Int, $progress: Int, $status: MediaListStatus) {
                        SaveMediaListEntry (mediaId: $mediaId, progress: $progress, status: $status) {
                            id
                            progress
                            status
                            media {
                                id
                                title {
                                    romaji
                                    english
                                }
                            }
                        }
                    }"
                : @"
                    mutation ($mediaId: Int, $progress: Int) {
                        SaveMediaListEntry (mediaId: $mediaId, progress: $progress) {
                            id
                            progress
                            status
                            media {
                                id
                                title {
                                    romaji
                                    english
                                }
                            }
                        }
                    }";

            var variables = statusToSet != null
                ? new
                {
                    mediaId = anilistId,
                    progress = episodeNumber,
                    status = statusToSet
                }
                : (object)new
                {
                    mediaId = anilistId,
                    progress = episodeNumber
                };

            var requestBody = new
            {
                query = mutation,
                variables = variables
            };

            var json = JsonSerializer.Serialize(requestBody);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            var request = new HttpRequestMessage(HttpMethod.Post, AniListApiUrl)
            {
                Content = content
            };
            request.Headers.Add("Authorization", $"Bearer {userMapping.AniListAccessToken}");

            var response = await _httpClient.SendAsync(request);
            var responseJson = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError(
                    "Failed to update AniList progress. Status: {StatusCode}, Response: {Response}",
                    response.StatusCode,
                    responseJson);
                return false;
            }

            // Parse response to confirm success
            var doc = JsonDocument.Parse(responseJson);
            
            if (doc.RootElement.TryGetProperty("errors", out var errors))
            {
                _logger.LogError(
                    "AniList API returned errors: {Errors}",
                    errors.ToString());
                return false;
            }

            if (doc.RootElement.TryGetProperty("data", out var data) &&
                data.TryGetProperty("SaveMediaListEntry", out var entry))
            {
                var updatedProgress = entry.GetProperty("progress").GetInt32();
                var status = entry.GetProperty("status").GetString();
                
                var mediaTitle = "Unknown";
                if (entry.TryGetProperty("media", out var media) &&
                    media.TryGetProperty("title", out var title))
                {
                    if (title.TryGetProperty("english", out var english) && english.ValueKind == JsonValueKind.String)
                    {
                        mediaTitle = english.GetString() ?? "Unknown";
                    }
                    else if (title.TryGetProperty("romaji", out var romaji))
                    {
                        mediaTitle = romaji.GetString() ?? "Unknown";
                    }
                }

                _logger.LogInformation(
                    "✓ Successfully updated AniList: '{Title}' → Episode {Episode} (Status: {Status})",
                    mediaTitle,
                    updatedProgress,
                    status);

                return true;
            }

            _logger.LogWarning("Unexpected response structure from AniList API");
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating AniList progress");
            return false;
        }
    }

    /// <summary>
    /// Updates the watch progress AND explicitly sets the status on AniList.
    /// </summary>
    /// <param name="jellyfinUserId">The Jellyfin user ID</param>
    /// <param name="anilistId">The AniList anime ID</param>
    /// <param name="episodeProgress">The number of episodes watched</param>
    /// <param name="status">The AniList status to set (CURRENT, COMPLETED, PLANNING, etc.)</param>
    /// <returns>True if successful, false otherwise</returns>
    public async Task<bool> UpdateProgressWithStatusAsync(Guid jellyfinUserId, int anilistId, int episodeProgress, string status)
    {
        try
        {
            // Get user's access token
            var config = _plugin.Configuration;
            var userMapping = config.UserMappings?.FirstOrDefault(m => 
                m.JellyfinUserId == jellyfinUserId && 
                m.IsActive && 
                !string.IsNullOrEmpty(m.AniListAccessToken));

            if (userMapping == null)
            {
                _logger.LogWarning(
                    "No active AniList mapping found for Jellyfin user {UserId}",
                    jellyfinUserId);
                return false;
            }

            // Check if auto-update is enabled for this user
            if (!userMapping.AutoUpdateStatus)
            {
                _logger.LogDebug(
                    "Auto-status update disabled for user {AniListUser}, skipping status sync",
                    userMapping.AniListUsername);
                return false;
            }

            _logger.LogInformation(
                "Updating AniList status for user {AniListUser}: Anime {AniListId} → {Status} ({Progress} episodes)",
                userMapping.AniListUsername,
                anilistId,
                status,
                episodeProgress);

            // GraphQL mutation to update progress and status
            var mutation = @"
                mutation ($mediaId: Int, $progress: Int, $status: MediaListStatus) {
                    SaveMediaListEntry (mediaId: $mediaId, progress: $progress, status: $status) {
                        id
                        progress
                        status
                        media {
                            id
                            title {
                                romaji
                                english
                            }
                        }
                    }
                }";

            var variables = new
            {
                mediaId = anilistId,
                progress = episodeProgress,
                status = status
            };

            var requestBody = new
            {
                query = mutation,
                variables = variables
            };

            var json = JsonSerializer.Serialize(requestBody);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            var request = new HttpRequestMessage(HttpMethod.Post, AniListApiUrl)
            {
                Content = content
            };
            request.Headers.Add("Authorization", $"Bearer {userMapping.AniListAccessToken}");

            var response = await _httpClient.SendAsync(request);
            var responseJson = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError(
                    "Failed to update AniList status. Status: {StatusCode}, Response: {Response}",
                    response.StatusCode,
                    responseJson);
                return false;
            }

            // Parse response to confirm success
            var doc = JsonDocument.Parse(responseJson);
            
            if (doc.RootElement.TryGetProperty("errors", out var errors))
            {
                _logger.LogError(
                    "AniList API returned errors: {Errors}",
                    errors.ToString());
                return false;
            }

            if (doc.RootElement.TryGetProperty("data", out var data) &&
                data.TryGetProperty("SaveMediaListEntry", out var entry))
            {
                var updatedProgress = entry.GetProperty("progress").GetInt32();
                var updatedStatus = entry.GetProperty("status").GetString();
                
                var mediaTitle = "Unknown";
                if (entry.TryGetProperty("media", out var media) &&
                    media.TryGetProperty("title", out var title))
                {
                    if (title.TryGetProperty("english", out var english) && english.ValueKind == JsonValueKind.String)
                    {
                        mediaTitle = english.GetString() ?? "Unknown";
                    }
                    else if (title.TryGetProperty("romaji", out var romaji))
                    {
                        mediaTitle = romaji.GetString() ?? "Unknown";
                    }
                }

                _logger.LogInformation(
                    "✓ Successfully updated AniList: '{Title}' → {Status}, {Progress} episodes",
                    mediaTitle,
                    updatedStatus,
                    updatedProgress);

                return true;
            }

            _logger.LogWarning("Unexpected response structure from AniList API");
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating AniList status");
            return false;
        }
    }
}

