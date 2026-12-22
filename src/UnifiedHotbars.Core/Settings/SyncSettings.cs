using UnifiedHotbars.Core.Model;
using UnifiedHotbars.Core.Sync;

namespace UnifiedHotbars.Core.Settings;

/// <summary>The overall way the plugin works.</summary>
public enum OperatingMode
{
    PushPull,
    SemiAuto,
    FullAuto,
}

/// <summary>How one job, or one shared set, is synchronised.</summary>
public enum SyncMode
{
    /// <summary>Follow the operating mode.</summary>
    Inherit,
    Off,
    PushPull,
    Auto,
}

/// <summary>Which mode applies to which job, and which bars take part.</summary>
public sealed class RuleSet
{
    /// <summary>Pseudo job IDs: the shared bars are configured alongside the jobs.</summary>
    public const uint SharedHotbars = 1000;
    public const uint SharedCrossHotbars = 1001;

    public SyncMode DefaultMode { get; set; } = SyncMode.Inherit;

    /// <summary>Per-job exceptions. A job that is missing follows <see cref="DefaultMode"/>.</summary>
    public Dictionary<uint, SyncMode> JobModes { get; set; } = [];

    /// <summary>Bit masks of included bars, using the game's bar numbers 0 to 17.</summary>
    public uint JobBars { get; set; } = AllBars;
    public uint SharedBars { get; set; } = AllBars;

    public bool SyncPvP { get; set; }

    public const uint AllBars = (1u << HotbarLayout.Bars) - 1;

    public static uint TargetOf(BarKey bar) =>
        !bar.Group.IsShared ? bar.Group.JobId : bar.IsCross ? SharedCrossHotbars : SharedHotbars;

    public bool Includes(BarKey bar) =>
        (!bar.Group.PvP || SyncPvP) && ((bar.Group.IsShared ? SharedBars : JobBars) & (1u << bar.Bar)) != 0;

    public SyncMode ModeOf(uint target) => JobModes.GetValueOrDefault(target, DefaultMode);

    public RuleSet Clone() => new()
    {
        DefaultMode = DefaultMode,
        JobModes = new Dictionary<uint, SyncMode>(JobModes),
        JobBars = JobBars,
        SharedBars = SharedBars,
        SyncPvP = SyncPvP,
    };
}

public sealed class CharacterSettings
{
    public string Name { get; set; } = "";
    public string World { get; set; } = "";

    /// <summary>Synchronise this character automatically while in semi-auto mode.</summary>
    public bool AutoSync { get; set; }

    public bool GathererSync { get; set; }

    public bool CrafterSync { get; set; }

    /// <summary>
    /// Crafters that keep their own hotbars. Kept as exceptions so that all crafters take part by default:
    /// the config loader adds to a list that already has entries, so a full list could never lose one.
    /// </summary>
    public HashSet<uint> CraftersLeftOut { get; set; } = [];

    /// <summary>The jobs that must have the same hotbars as this one, including itself. Empty when it stands alone.</summary>
    public IReadOnlyList<uint> MatchingJobs(uint job)
    {
        if (job is GathererActions.Miner or GathererActions.Botanist)
            return GathererSync ? [GathererActions.Miner, GathererActions.Botanist] : [];
        return CrafterSync && CrafterActions.IsCrafter(job) && !CraftersLeftOut.Contains(job)
            ? [.. CrafterActions.Jobs.Where(j => !CraftersLeftOut.Contains(j))]
            : [];
    }

    /// <summary>Set when this character does not follow the rules everyone else uses.</summary>
    public RuleSet? OwnRules { get; set; }

    /// <summary>Shared-bar flags the player chose not to match, so they are not asked again.</summary>
    public uint? DeclinedShareFlags { get; set; }
}

public sealed class SyncSettings
{
    public OperatingMode Mode { get; set; } = OperatingMode.PushPull;
    public RuleSet Rules { get; set; } = new();
    public Dictionary<ulong, CharacterSettings> Characters { get; set; } = [];

    public CharacterSettings Character(ulong contentId)
    {
        if (!Characters.TryGetValue(contentId, out var character))
            Characters[contentId] = character = new CharacterSettings();
        return character;
    }

    public RuleSet RulesFor(ulong contentId) => Characters.GetValueOrDefault(contentId)?.OwnRules ?? Rules;

    /// <summary>
    /// The mode that applies to a job for a character. Per-job modes override the operating mode, except
    /// that semi-auto never automates a character the player has not chosen.
    /// </summary>
    public SyncMode Resolve(ulong contentId, uint target)
    {
        var chosen = Mode == OperatingMode.SemiAuto && Characters.GetValueOrDefault(contentId)?.AutoSync == true;
        var mode = RulesFor(contentId).ModeOf(target);
        if (mode == SyncMode.Inherit)
            return Mode == OperatingMode.FullAuto || chosen ? SyncMode.Auto : SyncMode.PushPull;
        return mode == SyncMode.Auto && Mode == OperatingMode.SemiAuto && !chosen ? SyncMode.PushPull : mode;
    }

    public SyncMode Resolve(ulong contentId, BarKey bar) =>
        RulesFor(contentId).Includes(bar) ? Resolve(contentId, RuleSet.TargetOf(bar)) : SyncMode.Off;
}
