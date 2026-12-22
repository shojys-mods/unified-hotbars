using UnifiedHotbars.Core.Model;

namespace UnifiedHotbars.Core.Sync;

/// <summary>
/// Lists each crafter's version of every crafting action. IDs come from the game's CraftAction and Action
/// sheets. They do not always follow the order of the jobs, so never work one out from another.
/// </summary>
public static class CrafterActions
{
    public const uint FirstJob = 8;
    public const uint LastJob = 15;

    public static readonly IReadOnlyList<uint> Jobs = [8, 9, 10, 11, 12, 13, 14, 15];

    // Each row: Carpenter, Blacksmith, Armorer, Goldsmith, Leatherworker, Weaver, Alchemist, Culinarian.
    private static readonly uint[][] CraftActions =
    [
        [100001, 100015, 100030, 100075, 100045, 100060, 100090, 100105], // Basic Synthesis
        [100002, 100016, 100031, 100076, 100046, 100061, 100091, 100106], // Basic Touch
        [100003, 100017, 100032, 100077, 100047, 100062, 100092, 100107], // Master's Mend
        [100004, 100018, 100034, 100078, 100048, 100064, 100093, 100109], // Standard Touch
        [100010, 100023, 100040, 100082, 100053, 100070, 100099, 100113], // Observe
        [100128, 100129, 100130, 100131, 100132, 100133, 100134, 100135], // Precise Touch
        [100203, 100204, 100205, 100206, 100207, 100208, 100209, 100210], // Careful Synthesis
        [100227, 100228, 100229, 100230, 100231, 100232, 100233, 100234], // Prudent Touch
        [100283, 100284, 100285, 100286, 100287, 100288, 100289, 100290], // Trained Eye
        [100299, 100300, 100301, 100302, 100303, 100304, 100305, 100306], // Preparatory Touch
        [100315, 100316, 100317, 100318, 100319, 100320, 100321, 100322], // Intensive Synthesis
        [100323, 100324, 100325, 100326, 100327, 100328, 100329, 100330], // Delicate Synthesis
        [100339, 100340, 100341, 100342, 100343, 100344, 100345, 100346], // Byregot's Blessing
        [100355, 100356, 100357, 100358, 100359, 100360, 100361, 100362], // Hasty Touch
        [100363, 100364, 100365, 100366, 100367, 100368, 100369, 100370], // Rapid Synthesis
        [100371, 100372, 100373, 100374, 100375, 100376, 100377, 100378], // Tricks of the Trade
        [100379, 100380, 100381, 100382, 100383, 100384, 100385, 100386], // Muscle Memory
        [100387, 100388, 100389, 100390, 100391, 100392, 100393, 100394], // Reflect
        [100395, 100396, 100397, 100398, 100399, 100400, 100401, 100402], // Careful Observation
        [100403, 100404, 100405, 100406, 100407, 100408, 100409, 100410], // Groundwork
        [100411, 100412, 100413, 100414, 100415, 100416, 100417, 100418], // Advanced Touch
        [100419, 100420, 100421, 100422, 100423, 100424, 100425, 100426], // Heart and Soul
        [100427, 100428, 100429, 100430, 100431, 100432, 100433, 100434], // Prudent Synthesis
        [100435, 100436, 100437, 100438, 100439, 100440, 100441, 100442], // Trained Finesse
        [100443, 100444, 100445, 100446, 100447, 100448, 100449, 100450], // Refined Touch
        [100459, 100460, 100461, 100462, 100463, 100464, 100465, 100466], // Quick Innovation
        [100467, 100468, 100469, 100470, 100471, 100472, 100473, 100474], // Immaculate Mend
        [100475, 100476, 100477, 100478, 100479, 100480, 100481, 100482], // Trained Perfection
    ];

    private static readonly uint[][] Actions =
    [
        [260, 261, 262, 263, 265, 264, 266, 267], // Great Strides
        [4574, 4575, 4576, 4577, 4578, 4579, 4580, 4581], // Manipulation
        [4631, 4632, 4633, 4634, 4635, 4636, 4637, 4638], // Waste Not
        [4639, 4640, 4641, 4642, 4643, 4644, 19002, 19003], // Waste Not II
        [19004, 19005, 19006, 19007, 19008, 19009, 19010, 19011], // Innovation
        [19012, 19013, 19014, 19015, 19016, 19017, 19018, 19019], // Final Appraisal
        [19297, 19298, 19299, 19300, 19301, 19302, 19303, 19304], // Veneration
    ];

    private static readonly Dictionary<Slot, (byte Type, uint[] Versions)> Lookup =
        CraftActions.Select(row => (Slot.CraftActionType, row)).Concat(Actions.Select(row => (Slot.ActionType, row)))
            .SelectMany(e => e.row.Select(id => (new Slot(e.Item1, id), e)))
            .ToDictionary(p => p.Item1, p => p.e);

    /// <summary>Every known action, as one job uses it.</summary>
    public static IEnumerable<Slot> ActionsOf(uint job) =>
        CraftActions.Select(row => new Slot(Slot.CraftActionType, row[job - FirstJob]))
            .Concat(Actions.Select(row => new Slot(Slot.ActionType, row[job - FirstJob])));

    public static bool IsCrafter(uint job) => job is >= FirstJob and <= LastJob;

    /// <summary>The job's own version of a crafting action. Anything else is returned as it is.</summary>
    public static Slot Translate(Slot slot, uint job) =>
        Lookup.TryGetValue(slot, out var action) ? new Slot(action.Type, action.Versions[job - FirstJob]) : slot;
}
