using System;
using System.IO;
using System.Linq;
using MediaBrowser.Common;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AnilistTracker;

/// <summary>
/// Registers plugin services with Jellyfin's dependency injection container.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        // Register HttpClient for AniList API calls
        serviceCollection.AddHttpClient<AniListApiClient>();
        
        // Register the AniList API client as a singleton
        serviceCollection.AddSingleton<AniListApiClient>();
        
        // Register the AniList ID cache as a singleton
        serviceCollection.AddSingleton<AniListIdCache>(sp =>
        {
            var logger = sp.GetRequiredService<ILogger<AniListIdCache>>();
            var appPaths = sp.GetRequiredService<MediaBrowser.Common.Configuration.IApplicationPaths>();
            var dataPath = appPaths.PluginConfigurationsPath;
            return new AniListIdCache(dataPath, logger);
        });
        
        // Register the playback event handler as a singleton
        serviceCollection.AddSingleton<PlaybackEventHandler>();
        
        // Register the metadata update service (runs on startup)
        serviceCollection.AddHostedService<MetadataUpdateService>();
        
        // Register the hosted service that monitors playback events
        serviceCollection.AddHostedService<PlaybackEventMonitor>();
    }
}

