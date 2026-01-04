using System;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AnilistTracker;

/// <summary>
/// Monitors and subscribes to playback events.
/// </summary>
public class PlaybackEventMonitor : IHostedService
{
    private readonly ISessionManager _sessionManager;
    private readonly ILogger<PlaybackEventMonitor> _logger;
    private readonly PlaybackEventHandler _handler;

    public PlaybackEventMonitor(
        ISessionManager sessionManager,
        ILogger<PlaybackEventMonitor> logger,
        PlaybackEventHandler handler)
    {
        _sessionManager = sessionManager;
        _logger = logger;
        _handler = handler;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        // Subscribe to events when the service starts
        _sessionManager.PlaybackStopped += OnPlaybackStopped;
        _logger.LogInformation("Anilist Tracker: Playback event handler started");
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        // Unsubscribe when stopping
        _sessionManager.PlaybackStopped -= OnPlaybackStopped;
        _logger.LogInformation("Anilist Tracker: Playback event handler stopped");
        return Task.CompletedTask;
    }

    private void OnPlaybackStopped(object? sender, PlaybackStopEventArgs e)
    {
        _handler.HandlePlaybackStopped(e);
    }
}

