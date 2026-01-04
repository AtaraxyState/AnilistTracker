using System;
using System.Collections.Generic;
using MediaBrowser.Model.Plugins;

namespace AnilistTracker.Configuration;

/// <summary>
/// Plugin configuration.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PluginConfiguration"/> class.
    /// </summary>
    public PluginConfiguration()
    {
        AniListClientId = string.Empty;
        AniListClientSecret = string.Empty;
        UserMappings = new List<AniListUserMapping>();
    }

    /// <summary>
    /// Gets or sets the AniList OAuth Client ID.
    /// Get this from https://anilist.co/settings/developer
    /// </summary>
    public string AniListClientId { get; set; }

    /// <summary>
    /// Gets or sets the AniList OAuth Client Secret.
    /// Get this from https://anilist.co/settings/developer
    /// </summary>
    public string AniListClientSecret { get; set; }

    /// <summary>
    /// Gets or sets the list of Jellyfin user to AniList account mappings.
    /// </summary>
    public List<AniListUserMapping> UserMappings { get; set; }
}

/// <summary>
/// Represents a mapping between a Jellyfin user and an AniList account.
/// </summary>
public class AniListUserMapping
{
    /// <summary>
    /// Gets or sets the Jellyfin user ID.
    /// </summary>
    public Guid JellyfinUserId { get; set; }

    /// <summary>
    /// Gets or sets the Jellyfin username (for display purposes).
    /// </summary>
    public string JellyfinUsername { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the AniList OAuth Access Token for this user.
    /// </summary>
    public string AniListAccessToken { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the AniList user ID (retrieved after OAuth).
    /// </summary>
    public int? AniListUserId { get; set; }

    /// <summary>
    /// Gets or sets the AniList username (for display purposes).
    /// </summary>
    public string AniListUsername { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the date when the token was obtained.
    /// </summary>
    public DateTime? TokenObtainedAt { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this mapping is active.
    /// </summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether to automatically set the anime status to "WATCHING" when watching non-final episodes.
    /// If enabled, watching episode 1 will change status from "PLANNING" to "WATCHING", and watching the last episode will set it to "COMPLETED".
    /// </summary>
    public bool AutoUpdateStatus { get; set; } = true;
}