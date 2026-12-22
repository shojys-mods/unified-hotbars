using System.Runtime.InteropServices;
using Dalamud.Game.Config;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using Lumina.Excel.Sheets;
using UnifiedHotbars.Core.Model;
using UnifiedHotbars.Core.Sync;

namespace UnifiedHotbars.Game;

/// <summary>Reads and writes the game's saved hotbars. Main thread only.</summary>
internal sealed unsafe class GameHotbars : IHotbarGateway
{
    /// <summary>Saved sets below this index are PvE and indexed by job ID. The rest are PvP.</summary>
    private const int FirstPvPIndex = 46;

    private const int GearsetCount = 100;

    private static readonly UiConfigOption[] ShareOptions =
    [
        UiConfigOption.HotbarCommon01, UiConfigOption.HotbarCommon02, UiConfigOption.HotbarCommon03,
        UiConfigOption.HotbarCommon04, UiConfigOption.HotbarCommon05, UiConfigOption.HotbarCommon06,
        UiConfigOption.HotbarCommon07, UiConfigOption.HotbarCommon08, UiConfigOption.HotbarCommon09,
        UiConfigOption.HotbarCommon10,
        UiConfigOption.HotbarCrossCommon01, UiConfigOption.HotbarCrossCommon02, UiConfigOption.HotbarCrossCommon03,
        UiConfigOption.HotbarCrossCommon04, UiConfigOption.HotbarCrossCommon05, UiConfigOption.HotbarCrossCommon06,
        UiConfigOption.HotbarCrossCommon07, UiConfigOption.HotbarCrossCommon08,
    ];

    private readonly Dictionary<uint, ClassJob> jobs = Svc.Data.GetExcelSheet<ClassJob>()
        .Where(j => j.RowId is > 0 and < FirstPvPIndex && !j.Abbreviation.IsEmpty)
        .ToDictionary(j => j.RowId);

    private byte[] lastRead = [];
    private List<(GroupKey Group, int Index)>? groups;

    public ulong ReadyContentId
    {
        get
        {
            if (!Svc.ClientState.IsLoggedIn || !Svc.PlayerState.IsLoaded) return 0;
            var id = Svc.PlayerState.ContentId;
            var hotbars = RaptureHotbarModule.Instance();
            var gearsets = RaptureGearsetModule.Instance();

            // Both files must belong to this character, or one character's bars could be saved as another's.
            // The top bit of the active job is set while the game is still loading them.
            return id != 0
                && hotbars != null && hotbars->ModuleReady && hotbars->CharacterContentId == id
                && (hotbars->ActiveHotbarClassJobId & 0x80) == 0
                && gearsets != null && gearsets->CharacterContentId == id
                    ? id
                    : 0;
        }
    }

    public string CharacterName => Svc.PlayerState.CharacterName;

    public uint ShareFlags
    {
        get
        {
            var flags = 0u;
            for (var bar = 0u; bar < HotbarLayout.Bars; bar++)
                if (RaptureHotbarModule.Instance()->IsHotbarShared(bar)) flags |= 1u << (int)bar;
            return flags;
        }
    }

    public bool HasChangedSinceRead() => !SavedBytes().SequenceEqual(lastRead);

    public HotbarSnapshot Read()
    {
        lastRead = SavedBytes().ToArray();
        var saved = RaptureHotbarModule.Instance()->SavedHotbars;
        var snapshot = new HotbarSnapshot();
        foreach (var (group, index) in groups ??= FindGroups())
        {
            snapshot.AddGroup(group);
            for (var bar = 0; bar < HotbarLayout.Bars; bar++)
            {
                var slots = saved[index].Hotbars[bar].Slots;
                for (var slot = 0; slot < HotbarLayout.Slots; slot++)
                {
                    var type = (byte)slots[slot].CommandType;
                    if (type != 0) snapshot[new SlotKey(new BarKey(group, bar), slot)] = new Slot(type, slots[slot].CommandId);
                }
            }
        }

        return snapshot;
    }

    public void Write(IReadOnlyCollection<SlotChange> changes)
    {
        if (changes.Count == 0) return;
        var module = RaptureHotbarModule.Instance();
        var known = (groups ??= FindGroups()).Select(g => g.Group).ToHashSet();
        var scratch = &module->ScratchSlot;
        foreach (var (key, value) in changes)
        {
            var group = key.Bar.Group;

            // For a job without PvP bars the game would fall back to its PvE bars.
            if (value.IsLocal || !known.Contains(group)) continue;

            // Saving only looks at these two fields. Going through the game marks the file as needing a save.
            scratch->CommandType = (RaptureHotbarModule.HotbarSlotType)value.Type;
            scratch->CommandId = value.IsEmpty ? 0 : value.Id;

            // The flag stops the game redirecting to the shared set, so the group is always the one written.
            module->WriteSavedSlot(group.JobId, (uint)key.Bar.Bar, (uint)key.Slot, scratch, true, group.PvP);
        }

        scratch->Clear();
        foreach (var bar in changes.Select(c => c.Key.Bar).Distinct().Where(IsVisible))
            module->LoadSavedHotbar(module->ActiveHotbarClassJobId, (uint)bar.Bar);
    }

    public void SetShareFlags(uint flags)
    {
        var current = ShareFlags;
        for (var bar = 0; bar < HotbarLayout.Bars; bar++)
        {
            var share = (flags & (1u << bar)) != 0;
            if (share != ((current & (1u << bar)) != 0)) Svc.GameConfig.Set(ShareOptions[bar], share);
        }
    }

    public bool IsJobUnlocked(uint jobId) =>
        jobId == 0 || (jobs.TryGetValue(jobId, out var job) && Svc.UnlockState.IsClassJobUnlocked(job));

    public uint? GearsetJob(uint gearsetId)
    {
        var module = RaptureGearsetModule.Instance();
        return gearsetId < GearsetCount && module->IsValidGearset((int)gearsetId) ? module->Entries[(int)gearsetId].ClassJob : null;
    }

    public uint? FirstGearsetFor(uint jobId)
    {
        for (var i = 0u; i < GearsetCount; i++)
            if (GearsetJob(i) == jobId) return i;
        return null;
    }

    /// <summary>Whether a saved bar is the one on screen, and so has to be redrawn after a change.</summary>
    private static bool IsVisible(BarKey bar)
    {
        var module = RaptureHotbarModule.Instance();
        return bar.Group.PvP == module->PvPHotbarsActive
            && bar.Group.JobId == (module->IsHotbarShared((uint)bar.Bar) ? 0u : module->ActiveHotbarClassJobId);
    }

    private static ReadOnlySpan<byte> SavedBytes() => MemoryMarshal.AsBytes(RaptureHotbarModule.Instance()->SavedHotbars);

    private List<(GroupKey, int)> FindGroups()
    {
        var module = RaptureHotbarModule.Instance();
        var result = new List<(GroupKey, int)>();
        foreach (var job in jobs.Keys.Prepend(0u).Order())
        {
            result.Add((new GroupKey(job), (int)job));
            var index = module->GetPvPSavedHotbarIndexForClassJobId(job, true);

            // Jobs without PvP bars give -1, or their own PvE index.
            if (index >= FirstPvPIndex && index < module->SavedHotbars.Length) result.Add((new GroupKey(job, true), index));
        }

        return result;
    }
}
