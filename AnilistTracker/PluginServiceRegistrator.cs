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
        // Register the Plugin instance for dependency injection
        serviceCollection.AddSingleton(sp => Plugin.Instance ?? throw new InvalidOperationException("Plugin not initialized"));
        
        // Register HttpClient for AniList API calls
        serviceCollection.AddHttpClient<AniListApiClient>();
        serviceCollection.AddHttpClient<Services.AniListOAuthService>();
        serviceCollection.AddHttpClient<Services.AniListProgressUpdater>();
        
        // Register the AniList API client as a singleton
        serviceCollection.AddSingleton<AniListApiClient>();
        
        // Register the OAuth service
        serviceCollection.AddSingleton<Services.AniListOAuthService>();
        
        // Register the progress updater service
        serviceCollection.AddSingleton<Services.AniListProgressUpdater>();
        
        // Register the missing ID logger
        serviceCollection.AddSingleton<MissingAniListIdLogger>();
        
        // Register the OAuth state manager
        serviceCollection.AddSingleton<Services.OAuthStateManager>();
        serviceCollection.AddHostedService(sp => sp.GetRequiredService<Services.OAuthStateManager>());
        
        // Register the AniList ID cache as a singleton
        serviceCollection.AddSingleton<AniListIdCache>(sp =>
        {
            var logger = sp.GetRequiredService<ILogger<AniListIdCache>>();
            var appPaths = sp.GetRequiredService<MediaBrowser.Common.Configuration.IApplicationPaths>();
            var dataPath = appPaths.PluginConfigurationsPath;
            return new AniListIdCache(dataPath, logger);
        });
        
        // Register the watch status event handler as a singleton
        serviceCollection.AddSingleton<WatchStatusEventHandler>();
        
        // Register the metadata update service (runs on startup)
        serviceCollection.AddHostedService<MetadataUpdateService>();
        
        // Register the hosted service that monitors watch status changes
        serviceCollection.AddHostedService<WatchStatusEventMonitor>();
    }
}

