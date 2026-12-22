using UnifiedHotbars.Core.Model;

namespace UnifiedHotbars.Core.Sync;

/// <summary>The logged-in character's hotbars. The plugin implements this over game memory.</summary>
public interface IHotbarGateway
{
    /// <summary>The character whose hotbars are fully loaded, or 0 when there is none.</summary>
    ulong ReadyContentId { get; }

    string CharacterName { get; }

    /// <summary>Bit per bar, set when the character shows the shared version of it.</summary>
    uint ShareFlags { get; }

    /// <summary>A cheap check for whether anything differs from the last <see cref="Read"/>.</summary>
    bool HasChangedSinceRead();

    HotbarSnapshot Read();

    void Write(IReadOnlyCollection<SlotChange> changes);

    void SetShareFlags(uint flags);

    bool IsJobUnlocked(uint jobId);

    /// <summary>The job a gearset is for, or null when the gearset does not exist.</summary>
    uint? GearsetJob(uint gearsetId);

    /// <summary>The first gearset for a job, or null when the character has none.</summary>
    uint? FirstGearsetFor(uint jobId);
}
