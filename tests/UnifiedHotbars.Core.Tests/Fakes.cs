using UnifiedHotbars.Core.Model;
using UnifiedHotbars.Core.Settings;
using UnifiedHotbars.Core.State;
using UnifiedHotbars.Core.Sync;

namespace UnifiedHotbars.Core.Tests;

internal sealed class FakeClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
}

internal sealed class FakeCharacter(ulong id, string name, params uint[] jobs)
{
    public ulong Id { get; } = id;
    public string Name { get; } = name;
    public HashSet<uint> Jobs { get; } = [0, .. jobs];
    public Dictionary<uint, uint> Gearsets { get; } = [];
    public uint ShareFlags { get; set; } = 0x3E3F8;
    public Dictionary<SlotKey, Slot> Slots { get; } = [];

    public Slot this[uint job, int bar, int slot, bool pvp = false]
    {
        get => Slots.GetValueOrDefault(Key(job, bar, slot, pvp));
        set => Slots[Key(job, bar, slot, pvp)] = value;
    }

    private static SlotKey Key(uint job, int bar, int slot, bool pvp) => new(new BarKey(new GroupKey(job, pvp), bar), slot);
}

internal sealed class FakeGateway : IHotbarGateway
{
    public static readonly uint[] AllJobs = [0, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 22, 39, 40];

    private Dictionary<SlotKey, Slot> lastRead = [];

    public FakeCharacter? Current { get; set; }
    public int Writes { get; private set; }
    public bool DelayShareFlags { get; set; }

    public ulong ReadyContentId => Current?.Id ?? 0;
    public string CharacterName => Current!.Name;
    public uint ShareFlags => Current!.ShareFlags;

    public bool HasChangedSinceRead() =>
        Current!.Slots.Keys.Union(lastRead.Keys).Any(k => Current.Slots.GetValueOrDefault(k) != lastRead.GetValueOrDefault(k));

    public HotbarSnapshot Read()
    {
        lastRead = new Dictionary<SlotKey, Slot>(Current!.Slots);
        var snapshot = new HotbarSnapshot();
        foreach (var job in AllJobs)
        {
            snapshot.AddGroup(new GroupKey(job));
            snapshot.AddGroup(new GroupKey(job, true));
        }

        foreach (var (key, value) in Current.Slots) snapshot[key] = value;
        return snapshot;
    }

    public void Write(IReadOnlyCollection<SlotChange> changes)
    {
        foreach (var change in changes)
        {
            Assert.False(change.Value.IsLocal);
            Current!.Slots[change.Key] = change.Value;
        }

        Writes += changes.Count;
    }

    public void SetShareFlags(uint flags)
    {
        if (!DelayShareFlags) Current!.ShareFlags = flags;
    }

    public bool IsJobUnlocked(uint jobId) => Current!.Jobs.Contains(jobId);
    public uint? GearsetJob(uint gearsetId) => Current!.Gearsets.TryGetValue(gearsetId, out var job) ? job : null;

    public uint? FirstGearsetFor(uint jobId) =>
        Current!.Gearsets.Where(g => g.Value == jobId).Select(g => (uint?)g.Key).Order().FirstOrDefault();
}

/// <summary>One installation of the plugin, with its files in a folder of its own.</summary>
internal sealed class World : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "unified-hotbars-tests", Guid.NewGuid().ToString("N"));

    public World()
    {
        Store = new SharedStateStore(StatePath);
        Backups = new BackupStore(Path.Combine(folder, "backups"), Clock);
        Engine = new SyncEngine(Gateway, Settings, Store, Backups, Clock);
    }

    public FakeClock Clock { get; } = new();
    public FakeGateway Gateway { get; } = new();
    public SyncSettings Settings { get; } = new();
    public SharedStateStore Store { get; }
    public BackupStore Backups { get; }
    public SyncEngine Engine { get; }
    public string StatePath => Path.Combine(folder, "state.json");
    public SharedState State => Store.Load().State!;

    public void Login(FakeCharacter character)
    {
        Gateway.Current = null;
        Tick();
        Gateway.Current = character;
        Tick();
        Wait(SyncEngine.LoginDelay);
        Tick();
        Assert.Equal(character.Id, Engine.ContentId);
    }

    /// <summary>Lets the engine notice an edit and see that it has settled.</summary>
    public void Settle()
    {
        Tick();
        Tick();
        Tick();
    }

    public void Wait(TimeSpan time) => Clock.Now += time;

    public void Dispose()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
    }

    private void Tick()
    {
        Engine.Tick();
        Wait(TimeSpan.FromMilliseconds(500));
    }
}
