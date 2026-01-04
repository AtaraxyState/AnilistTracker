using System;
using System.Threading.Tasks;
using AnilistTracker.Configuration;
using AnilistTracker.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace AnilistTracker.Controllers;

/// <summary>
/// Controller for handling AniList OAuth authorization flow.
/// </summary>
[ApiController]
[Route("AnilistTracker/oauth")]
public class AniListOAuthController : ControllerBase
{
    private readonly Plugin _plugin;
    private readonly AniListOAuthService _oauthService;
    private readonly Services.OAuthStateManager _stateManager;
    private readonly ILogger<AniListOAuthController> _logger;

    public AniListOAuthController(
        Plugin plugin,
        AniListOAuthService oauthService,
        Services.OAuthStateManager stateManager,
        ILogger<AniListOAuthController> logger)
    {
        _plugin = plugin;
        _oauthService = oauthService;
        _stateManager = stateManager;
        _logger = logger;
    }

    /// <summary>
    /// Initiates the OAuth authorization flow.
    /// </summary>
    /// <param name="jellyfinUserId">The Jellyfin user ID to link</param>
    /// <returns>Redirect to AniList authorization page</returns>
    [HttpGet("authorize")]
    [AllowAnonymous]
    public IActionResult Authorize([FromQuery] string jellyfinUserId)
    {
        try
        {
            var config = _plugin.Configuration;
            
            if (string.IsNullOrEmpty(config.AniListClientId))
            {
                return BadRequest(new { error = "AniList Client ID not configured. Please configure it in plugin settings first." });
            }

            if (!Guid.TryParse(jellyfinUserId, out var userId))
            {
                return BadRequest(new { error = "Invalid Jellyfin user ID" });
            }

            // Generate state parameter for security
            var state = Guid.NewGuid().ToString();
            
            // Store state for validation in callback
            _stateManager.StoreState(state, userId);

            // Build AniList authorization URL
            var baseUrl = $"{Request.Scheme}://{Request.Host}";
            var redirectUri = $"{baseUrl}/AnilistTracker/oauth/callback";
            
            var authUrl = $"https://anilist.co/api/v2/oauth/authorize?" +
                         $"client_id={config.AniListClientId}&" +
                         $"redirect_uri={Uri.EscapeDataString(redirectUri)}&" +
                         $"response_type=code&" +
                         $"state={state}";

            _logger.LogInformation(
                "Initiating OAuth flow for Jellyfin user {UserId}, redirect: {RedirectUri}",
                jellyfinUserId,
                redirectUri);

            return Redirect(authUrl);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error initiating OAuth authorization");
            return StatusCode(500, new { error = "Failed to initiate authorization" });
        }
    }

    /// <summary>
    /// Handles the OAuth callback from AniList.
    /// </summary>
    [HttpGet("callback")]
    [AllowAnonymous]
    public async Task<IActionResult> Callback([FromQuery] string code, [FromQuery] string state)
    {
        try
        {
            if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(state))
            {
                return BadRequest("Missing authorization code or state");
            }

            // Retrieve and validate state
            var jellyfinUserId = _stateManager.GetAndRemoveUserId(state);
            if (!jellyfinUserId.HasValue)
            {
                return BadRequest("Invalid or expired state parameter");
            }

            // Exchange code for access token
            var baseUrl = $"{Request.Scheme}://{Request.Host}";
            var redirectUri = $"{baseUrl}/AnilistTracker/oauth/callback";
            
            var tokenResponse = await _oauthService.ExchangeCodeForTokenAsync(code, redirectUri);
            
            if (tokenResponse == null || string.IsNullOrEmpty(tokenResponse.AccessToken))
            {
                return StatusCode(500, "Failed to obtain access token");
            }

            // Get AniList user info
            var anilistUser = await _oauthService.GetAniListUserAsync(tokenResponse.AccessToken);
            
            if (anilistUser == null)
            {
                return StatusCode(500, "Failed to retrieve AniList user information");
            }

            // Save the mapping
            await _oauthService.SaveUserMappingAsync(
                jellyfinUserId.Value,
                tokenResponse.AccessToken,
                anilistUser.Id,
                anilistUser.Name);

            _logger.LogInformation(
                "Successfully linked Jellyfin user {JellyfinUserId} to AniList user {AniListUsername} (ID: {AniListId})",
                jellyfinUserId.Value,
                anilistUser.Name,
                anilistUser.Id);

            // Return HTML page with success message that closes itself
            var html = @"
<!DOCTYPE html>
<html>
<head>
    <title>AniList Authorization Successful</title>
    <style>
        body { font-family: Arial, sans-serif; text-align: center; padding: 50px; background: #0f0f0f; color: #fff; }
        .success { color: #4caf50; font-size: 24px; margin-bottom: 20px; }
        .info { color: #ccc; margin-bottom: 30px; }
        button { background: #02a9ff; color: white; border: none; padding: 12px 30px; font-size: 16px; cursor: pointer; border-radius: 4px; }
        button:hover { background: #0288d1; }
    </style>
</head>
<body>
    <div class=""success"">✓ Successfully Linked to AniList!</div>
    <div class=""info"">
        Your Jellyfin account is now linked to AniList user: <strong>" + anilistUser.Name + @"</strong><br>
        <small>Episodes you watch will now be tracked to your AniList account.</small>
    </div>
    <button onclick=""window.close()"">Close Window</button>
    <script>
        // Auto-close after 3 seconds
        setTimeout(function() {
            window.close();
        }, 3000);
    </script>
</body>
</html>";

            return Content(html, "text/html");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing OAuth callback");
            
            var errorHtml = @"
<!DOCTYPE html>
<html>
<head>
    <title>Authorization Failed</title>
    <style>
        body { font-family: Arial, sans-serif; text-align: center; padding: 50px; background: #0f0f0f; color: #fff; }
        .error { color: #f44336; font-size: 24px; margin-bottom: 20px; }
        .info { color: #ccc; margin-bottom: 30px; }
        button { background: #f44336; color: white; border: none; padding: 12px 30px; font-size: 16px; cursor: pointer; border-radius: 4px; }
        button:hover { background: #d32f2f; }
    </style>
</head>
<body>
    <div class=""error"">✗ Authorization Failed</div>
    <div class=""info"">" + ex.Message + @"</div>
    <button onclick=""window.close()"">Close Window</button>
</body>
</html>";

            return Content(errorHtml, "text/html");
        }
    }
}

