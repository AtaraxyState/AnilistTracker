using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AnilistTracker.Services;

/// <summary>
/// Manages OAuth state parameters in memory.
/// </summary>
public class OAuthStateManager : IHostedService
{
    private readonly ConcurrentDictionary<string, OAuthState> _states = new();
    private readonly ILogger<OAuthStateManager> _logger;
    private Timer? _cleanupTimer;

    public OAuthStateManager(ILogger<OAuthStateManager> logger)
    {
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        // Clean up expired states every 5 minutes
        _cleanupTimer = new Timer(CleanupExpiredStates, null, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5));
        _logger.LogInformation("OAuth State Manager started");
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _cleanupTimer?.Dispose();
        _logger.LogInformation("OAuth State Manager stopped");
        return Task.CompletedTask;
    }

    public void StoreState(string state, Guid jellyfinUserId)
    {
        var oauthState = new OAuthState
        {
            JellyfinUserId = jellyfinUserId,
            CreatedAt = DateTime.UtcNow
        };

        _states[state] = oauthState;
        _logger.LogDebug("Stored OAuth state for user {UserId}", jellyfinUserId);
    }

    public Guid? GetAndRemoveUserId(string state)
    {
        if (_states.TryRemove(state, out var oauthState))
        {
            _logger.LogDebug("Retrieved and removed OAuth state for user {UserId}", oauthState.JellyfinUserId);
            return oauthState.JellyfinUserId;
        }

        _logger.LogWarning("OAuth state not found or expired: {State}", state);
        return null;
    }

    private void CleanupExpiredStates(object? state)
    {
        var expiredStates = 0;
        var now = DateTime.UtcNow;

        foreach (var kvp in _states)
        {
            // Remove states older than 30 minutes
            if ((now - kvp.Value.CreatedAt).TotalMinutes > 30)
            {
                if (_states.TryRemove(kvp.Key, out _))
                {
                    expiredStates++;
                }
            }
        }

        if (expiredStates > 0)
        {
            _logger.LogInformation("Cleaned up {Count} expired OAuth states", expiredStates);
        }
    }
}

public class OAuthState
{
    public Guid JellyfinUserId { get; set; }
    public DateTime CreatedAt { get; set; }
}

