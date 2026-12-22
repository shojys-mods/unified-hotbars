namespace UnifiedHotbars.Core.Model;

/// <summary>Every saved hotbar of one character, as the game stores it.</summary>
public sealed class HotbarSnapshot
{
    private readonly Dictionary<GroupKey, Slot[]> groups = [];

    public IEnumerable<GroupKey> Groups => groups.Keys;

    public Slot this[SlotKey key]
    {
        get => groups.TryGetValue(key.Bar.Group, out var slots) ? slots[Index(key)] : Slot.Empty;
        set
        {
            if (!groups.TryGetValue(key.Bar.Group, out var slots))
                groups[key.Bar.Group] = slots = new Slot[HotbarLayout.Bars * HotbarLayout.Slots];
            slots[Index(key)] = value;
        }
    }

    /// <summary>Registers a group so that it is known even when all its slots are empty.</summary>
    public void AddGroup(GroupKey group) => groups.TryAdd(group, new Slot[HotbarLayout.Bars * HotbarLayout.Slots]);

    public bool Contains(GroupKey group) => groups.ContainsKey(group);

    public bool IsGroupEmpty(GroupKey group) => !groups.TryGetValue(group, out var slots) || slots.All(s => s.IsEmpty);

    public Slot[] GetBar(BarKey bar)
    {
        var result = new Slot[HotbarLayout.Slots];
        for (var i = 0; i < result.Length; i++) result[i] = this[new SlotKey(bar, i)];
        return result;
    }

    /// <summary>Slots whose value in <paramref name="after"/> differs from this snapshot.</summary>
    public List<SlotChange> ChangesTo(HotbarSnapshot after)
    {
        var changes = new List<SlotChange>();
        foreach (var group in after.Groups)
        {
            for (var bar = 0; bar < HotbarLayout.Bars; bar++)
            for (var slot = 0; slot < HotbarLayout.Slots; slot++)
            {
                var key = new SlotKey(new BarKey(group, bar), slot);
                if (after[key] != this[key]) changes.Add(new SlotChange(key, after[key]));
            }
        }

        return changes;
    }

    private static int Index(SlotKey key) => (key.Bar.Bar * HotbarLayout.Slots) + key.Slot;
}
