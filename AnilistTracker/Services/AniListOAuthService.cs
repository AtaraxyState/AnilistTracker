using System;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using AnilistTracker.Configuration;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace AnilistTracker.Services;

/// <summary>
/// Service for handling AniList OAuth operations.
/// </summary>
public class AniListOAuthService
{
    private readonly Plugin _plugin;
    private readonly HttpClient _httpClient;
    private readonly IUserManager _userManager;
    private readonly ILogger<AniListOAuthService> _logger;
    private const string AniListApiUrl = "https://graphql.anilist.co";
    private const string AniListTokenUrl = "https://anilist.co/api/v2/oauth/token";

    public AniListOAuthService(
        Plugin plugin,
        HttpClient httpClient,
        IUserManager userManager,
        ILogger<AniListOAuthService> logger)
    {
        _plugin = plugin;
        _httpClient = httpClient;
        _userManager = userManager;
        _logger = logger;
    }

    /// <summary>
    /// Exchanges an authorization code for an access token.
    /// </summary>
    public async Task<TokenResponse?> ExchangeCodeForTokenAsync(string code, string redirectUri)
    {
        try
        {
            var config = _plugin.Configuration;
            
            var requestBody = new
            {
                grant_type = "authorization_code",
                client_id = config.AniListClientId,
                client_secret = config.AniListClientSecret,
                redirect_uri = redirectUri,
                code = code
            };

            var json = JsonSerializer.Serialize(requestBody);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            var response = await _httpClient.PostAsync(AniListTokenUrl, content);
            var responseJson = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError(
                    "Failed to exchange code for token. Status: {StatusCode}, Response: {Response}",
                    response.StatusCode,
                    responseJson);
                return null;
            }

            var tokenResponse = JsonSerializer.Deserialize<TokenResponse>(responseJson);
            _logger.LogInformation("Successfully obtained access token");
            
            return tokenResponse;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error exchanging authorization code for token");
            return null;
        }
    }

    /// <summary>
    /// Retrieves AniList user information using an access token.
    /// </summary>
    public async Task<AniListUser?> GetAniListUserAsync(string accessToken)
    {
        try
        {
            var query = @"
                query {
                    Viewer {
                        id
                        name
                    }
                }";

            var requestBody = new { query = query };
            var json = JsonSerializer.Serialize(requestBody);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            var request = new HttpRequestMessage(HttpMethod.Post, AniListApiUrl)
            {
                Content = content
            };
            request.Headers.Add("Authorization", $"Bearer {accessToken}");

            var response = await _httpClient.SendAsync(request);
            var responseJson = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError(
                    "Failed to get AniList user info. Status: {StatusCode}, Response: {Response}",
                    response.StatusCode,
                    responseJson);
                return null;
            }

            var doc = JsonDocument.Parse(responseJson);
            if (doc.RootElement.TryGetProperty("data", out var data) &&
                data.TryGetProperty("Viewer", out var viewer))
            {
                var id = viewer.GetProperty("id").GetInt32();
                var name = viewer.GetProperty("name").GetString() ?? "Unknown";

                return new AniListUser { Id = id, Name = name };
            }

            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving AniList user information");
            return null;
        }
    }

    /// <summary>
    /// Saves a user mapping to the plugin configuration.
    /// </summary>
    public async Task SaveUserMappingAsync(Guid jellyfinUserId, string accessToken, int anilistUserId, string anilistUsername)
    {
        try
        {
            var config = _plugin.Configuration;
            var jellyfinUser = _userManager.GetUserById(jellyfinUserId);
            
            if (jellyfinUser == null)
            {
                _logger.LogWarning("Jellyfin user not found: {UserId}", jellyfinUserId);
                return;
            }

            // Remove existing mapping for this user
            var existingMapping = config.UserMappings.FirstOrDefault(m => m.JellyfinUserId == jellyfinUserId);
            if (existingMapping != null)
            {
                config.UserMappings.Remove(existingMapping);
            }

            // Add new mapping
            config.UserMappings.Add(new AniListUserMapping
            {
                JellyfinUserId = jellyfinUserId,
                JellyfinUsername = jellyfinUser.Username,
                AniListAccessToken = accessToken,
                AniListUserId = anilistUserId,
                AniListUsername = anilistUsername,
                TokenObtainedAt = DateTime.UtcNow,
                IsActive = true
            });

            // Save configuration
            _plugin.SaveConfiguration();

            _logger.LogInformation(
                "Saved user mapping: {JellyfinUser} -> {AniListUser}",
                jellyfinUser.Username,
                anilistUsername);

            await Task.CompletedTask;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error saving user mapping");
            throw;
        }
    }
}

/// <summary>
/// Response from AniList token endpoint.
/// </summary>
public class TokenResponse
{
    public string access_token { get; set; } = string.Empty;
    public int expires_in { get; set; }
    public string token_type { get; set; } = string.Empty;
    
    public string AccessToken => access_token;
}

/// <summary>
/// Represents an AniList user.
/// </summary>
public class AniListUser
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

