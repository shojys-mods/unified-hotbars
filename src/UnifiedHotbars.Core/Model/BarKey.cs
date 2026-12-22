namespace UnifiedHotbars.Core.Model;

/// <summary>A set of 18 bars: one job's, or the shared set when <see cref="JobId"/> is 0.</summary>
public readonly record struct GroupKey(uint JobId, bool PvP = false)
{
    public bool IsShared => JobId == 0;

    public override string ToString() => (PvP ? "pvp:" : "pve:") + JobId;

    public static bool TryParse(string? text, out GroupKey key)
    {
        key = default;
        if (text is null || text.Length < 5 || !uint.TryParse(text.AsSpan(4), out var job) || job >= HotbarLayout.MaxJobs)
            return false;
        if (text.StartsWith("pve:", StringComparison.Ordinal)) key = new GroupKey(job);
        else if (text.StartsWith("pvp:", StringComparison.Ordinal)) key = new GroupKey(job, true);
        else return false;
        return true;
    }
}

/// <summary>One bar. Bars 0 to 9 are hotbars, 10 to 17 are cross hotbars.</summary>
public readonly record struct BarKey(GroupKey Group, int Bar)
{
    public bool IsCross => Bar >= HotbarLayout.NormalBars;
}

public readonly record struct SlotKey(BarKey Bar, int Slot);

public readonly record struct SlotChange(SlotKey Key, Slot Value);

public static class HotbarLayout
{
    public const int NormalBars = 10;
    public const int CrossBars = 8;
    public const int Bars = NormalBars + CrossBars;
    public const int Slots = 16;
    public const int MaxJobs = 64;
}
