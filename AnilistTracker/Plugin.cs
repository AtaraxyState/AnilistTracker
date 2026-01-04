using System;
using System.Collections.Generic;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;
using AnilistTracker.Configuration;

namespace AnilistTracker;

public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    private static Plugin? _instance;
    
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer) : 
        base(applicationPaths, xmlSerializer)
    {
        _instance = this;
    }
    
    public static Plugin? Instance => _instance;
    
    public override string Name => "Anilist Tracker";
    public override Guid Id => Guid.Parse("c19ac2b2-7cce-4411-8e3f-780e5f4c5fab");

    public IEnumerable<PluginPageInfo> GetPages()
    {
        return new[]
        {
            new PluginPageInfo
            {
                Name = "AnilistTrackerConfig",
                EmbeddedResourcePath = GetType().Namespace + ".Configuration.configPage.html"
            }
        };
    }
}
