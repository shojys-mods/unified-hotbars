using Dalamud.Configuration;
using UnifiedHotbars.Core.Settings;

namespace UnifiedHotbars;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;
    public SyncSettings Sync { get; set; } = new();
    public bool ShowNotifications { get; set; } = true;
}
