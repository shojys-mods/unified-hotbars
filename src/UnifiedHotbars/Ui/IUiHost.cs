using Dalamud.Bindings.ImGui;
using UnifiedHotbars.Core.Settings;
using UnifiedHotbars.Core.Sync;

namespace UnifiedHotbars.Ui;

internal enum JobRole
{
    Tank,
    Healer,
    Melee,
    Ranged,
    Caster,
    Crafter,
    Gatherer,
    Class,
}

internal sealed record JobInfo(uint Id, string Name, JobRole Role);

/// <summary>Everything the windows need from outside, so they can be drawn without the game.</summary>
internal interface IUiHost
{
    SyncEngine Engine { get; }
    SyncSettings Settings { get; }
    bool ShowNotifications { get; set; }
    string Version { get; }
    IReadOnlyList<JobInfo> Jobs { get; }

    /// <summary>The job the logged-in character is on now.</summary>
    uint CurrentJob { get; }

    ImFontPtr IconFont { get; }

    /// <summary>The plugin's own icon, or null while it is loading.</summary>
    ImTextureID? PluginIcon { get; }

    ImTextureID? JobIcon(uint jobId);
    void Save();
    void Export();
    void Import(bool apply);
    void OpenFolder();
}
