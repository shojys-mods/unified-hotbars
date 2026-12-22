using UnifiedHotbars.Core.Model;

namespace UnifiedHotbars.Core.Sync;

/// <summary>Pairs each Miner action with its Botanist equivalent. IDs come from the game's Action sheet.</summary>
public static class GathererActions
{
    public const uint Miner = 16;
    public const uint Botanist = 17;

    public static readonly IReadOnlyList<(uint Miner, uint Botanist)> Pairs =
    [
        (227, 210),     // Prospect / Triangulate
        (228, 211),     // Lay of the Land / Arbor Call
        (291, 290),     // Lay of the Land II / Arbor Call II
        (303, 304),     // Sneak
        (238, 221),     // Truth of Mountains / Truth of Forests
        (235, 218),     // Sharp Vision / Field Mastery
        (237, 220),     // Sharp Vision II / Field Mastery II
        (295, 294),     // Sharp Vision III / Field Mastery III
        (4072, 4086),   // Clear Vision / Flora Mastery
        (4073, 4087),   // Bountiful Yield / Bountiful Harvest
        (272, 273),     // Bountiful Yield II / Bountiful Harvest II
        (232, 215),     // Solid Reason / Ageless Words
        (239, 222),     // King's Yield / Blessed Harvest
        (241, 224),     // King's Yield II / Blessed Harvest II
        (280, 282),     // The Twelve's Bounty
        (240, 815),     // Collect
        (4081, 4095),   // Luck of the Mountaineer / Luck of the Pioneer
        (4589, 4590),   // The Giving Land
        (21177, 21178), // Mountaineer's Gift I / Pioneer's Gift I
        (25589, 25590), // Mountaineer's Gift II / Pioneer's Gift II
        (21203, 21204), // Nald'thal's Tidings / Nophica's Tidings
        (21205, 21206), // Collector's Focus
        (22182, 22186), // Scour
        (22183, 22187), // Brazen Prospector / Brazen Woodsman
        (22184, 22188), // Meticulous Prospector / Meticulous Woodsman
        (22185, 22189), // Scrutiny
        (26521, 26522), // Wise to the World
        (34871, 34872), // Priming Touch
    ];

    private static readonly Dictionary<uint, uint> Swap =
        Pairs.Concat(Pairs.Select(p => (p.Botanist, p.Miner))).ToDictionary(p => p.Item1, p => p.Item2);

    public static bool IsGatherer(GroupKey group) => !group.PvP && group.JobId is Miner or Botanist;

    public static GroupKey Other(GroupKey group) => new(group.JobId == Miner ? Botanist : Miner);

    /// <summary>
    /// Translates a slot to the other job. It swaps both ways, because one bar may hold both halves of a
    /// pair (Truth of Mountains beside Truth of Forests) and neither may be lost.
    /// </summary>
    public static Slot Translate(Slot slot) =>
        slot.Type == Slot.ActionType && Swap.TryGetValue(slot.Id, out var other) ? Slot.Action(other) : slot;
}
