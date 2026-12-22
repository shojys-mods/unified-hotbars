using UnifiedHotbars.Core.Model;

namespace UnifiedHotbars.Core.Sync;

/// <summary>
/// Converts between slots as one character stores them and slots that mean the same on every character.
/// In shared state a gearset slot holds a job ID instead of a gearset number.
/// </summary>
public sealed class SlotTranslator(IHotbarGateway gateway)
{
    private const uint FirstSharedMacro = 256;

    public Slot ToShared(Slot slot) => slot.Type switch
    {
        0 => Slot.Empty,
        Slot.MacroType when slot.Id < FirstSharedMacro => Slot.Local,
        Slot.GearsetType => gateway.GearsetJob(slot.Id) is { } job ? slot with { Id = job } : Slot.Local,
        _ => slot,
    };

    /// <summary>What to write over <paramref name="current"/>, or null when it should be left alone.</summary>
    public Slot? ToCharacter(Slot shared, Slot current)
    {
        // Comparing the shared form keeps, say, a second Dragoon gearset from being swapped for the first.
        if (shared.IsLocal || shared == ToShared(current)) return null;
        if (shared.Type != Slot.GearsetType) return shared;
        return gateway.FirstGearsetFor(shared.Id) is { } gearset ? shared with { Id = gearset } : null;
    }
}
