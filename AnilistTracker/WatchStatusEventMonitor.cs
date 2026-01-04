using System;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AnilistTracker;

/// <summary>
/// Monitors and subscribes to watch status change events.
/// </summary>
public class WatchStatusEventMonitor : IHostedService
{
    private readonly IUserDataManager _userDataManager;
    private readonly ILogger<WatchStatusEventMonitor> _logger;
    private readonly WatchStatusEventHandler _handler;

    public WatchStatusEventMonitor(
        IUserDataManager userDataManager,
        ILogger<WatchStatusEventMonitor> logger,
        WatchStatusEventHandler handler)
    {
        _userDataManager = userDataManager;
        _logger = logger;
        _handler = handler;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        // Subscribe to watch status change events
        _userDataManager.UserDataSaved += _handler.HandleUserDataSaved;
        _logger.LogInformation("AniList Tracker: Watch status event monitor started");
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        // Unsubscribe when stopping
        _userDataManager.UserDataSaved -= _handler.HandleUserDataSaved;
        _logger.LogInformation("AniList Tracker: Watch status event monitor stopped");
        return Task.CompletedTask;
    }
}

