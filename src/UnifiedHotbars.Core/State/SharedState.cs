using UnifiedHotbars.Core.Model;

namespace UnifiedHotbars.Core.State;

public enum StateKind
{
    /// <summary>Slots mean the same on every character.</summary>
    Shared,

    /// <summary>A backup of one character, with that character's own macro and gearset numbers.</summary>
    Character,
}

public sealed class GroupState
{
    public DateTimeOffset UpdatedAt { get; set; }
    public string UpdatedBy { get; set; } = "";
    public SortedDictionary<int, Slot[]> Bars { get; } = [];
}

/// <summary>The hotbars held in the central file.</summary>
public sealed class SharedState
{
    public StateKind Kind { get; init; } = StateKind.Shared;
    public uint? ShareFlags { get; set; }
    public Dictionary<GroupKey, GroupState> Groups { get; } = [];

    public DateTimeOffset? UpdatedAt => Groups.Count == 0 ? null : Groups.Values.Max(g => g.UpdatedAt);

    public Slot[]? Bar(BarKey key) => Groups.GetValueOrDefault(key.Group)?.Bars.GetValueOrDefault(key.Bar);

    public void SetBar(BarKey key, Slot[] slots, DateTimeOffset now, string by) => Touch(key.Group, now, by).Bars[key.Bar] = slots;

    public GroupState Touch(GroupKey key, DateTimeOffset now, string by)
    {
        if (!Groups.TryGetValue(key, out var group)) Groups[key] = group = new GroupState();
        group.UpdatedAt = now;
        group.UpdatedBy = by;
        return group;
    }
}
