using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AnilistTracker;

/// <summary>
/// Client for interacting with the AniList GraphQL API.
/// </summary>
public class AniListApiClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<AniListApiClient> _logger;
    private const string AniListApiUrl = "https://graphql.anilist.co";

    public AniListApiClient(HttpClient httpClient, ILogger<AniListApiClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    /// <summary>
    /// Searches for an anime by title and returns the AniList ID if found.
    /// </summary>
    public async Task<int?> SearchAnimeByTitleAsync(string title)
    {
        try
        {
            var query = @"
                query ($search: String) {
                    Media(search: $search, type: ANIME) {
                        id
                        title {
                            romaji
                            english
                            native
                        }
                    }
                }";

            var variables = new { search = title };
            var requestBody = new
            {
                query = query,
                variables = variables
            };

            var json = JsonSerializer.Serialize(requestBody);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            var response = await _httpClient.PostAsync(AniListApiUrl, content);
            
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "AniList API search failed for '{Title}': {StatusCode}", 
                    title, 
                    response.StatusCode);
                return null;
            }

            var responseJson = await response.Content.ReadAsStringAsync();
            var doc = JsonDocument.Parse(responseJson);

            if (doc.RootElement.TryGetProperty("data", out var data) &&
                data.TryGetProperty("Media", out var media) &&
                media.TryGetProperty("id", out var idElement))
            {
                var anilistId = idElement.GetInt32();
                
                // Log the matched title for verification
                if (media.TryGetProperty("title", out var titleObj))
                {
                    var romaji = titleObj.TryGetProperty("romaji", out var r) ? r.GetString() : null;
                    var english = titleObj.TryGetProperty("english", out var e) ? e.GetString() : null;
                    
                    _logger.LogInformation(
                        "Found AniList match for '{SearchTitle}': ID={AniListId}, Romaji='{Romaji}', English='{English}'",
                        title, anilistId, romaji ?? "N/A", english ?? "N/A");
                }

                return anilistId;
            }

            _logger.LogWarning("No AniList match found for title: '{Title}'", title);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error searching AniList for title: '{Title}'", title);
            return null;
        }
    }

    /// <summary>
    /// Searches for an anime by MyAnimeList ID and returns the AniList ID if found.
    /// </summary>
    public async Task<int?> SearchAnimeByMalIdAsync(int malId)
    {
        try
        {
            var query = @"
                query ($malId: Int) {
                    Media(idMal: $malId, type: ANIME) {
                        id
                        title {
                            romaji
                        }
                    }
                }";

            var variables = new { malId = malId };
            var requestBody = new
            {
                query = query,
                variables = variables
            };

            var json = JsonSerializer.Serialize(requestBody);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            var response = await _httpClient.PostAsync(AniListApiUrl, content);
            
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "AniList API search by MAL ID failed for '{MalId}': {StatusCode}", 
                    malId, 
                    response.StatusCode);
                return null;
            }

            var responseJson = await response.Content.ReadAsStringAsync();
            var doc = JsonDocument.Parse(responseJson);

            if (doc.RootElement.TryGetProperty("data", out var data) &&
                data.TryGetProperty("Media", out var media) &&
                media.TryGetProperty("id", out var idElement))
            {
                return idElement.GetInt32();
            }

            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error searching AniList by MAL ID: {MalId}", malId);
            return null;
        }
    }
}

