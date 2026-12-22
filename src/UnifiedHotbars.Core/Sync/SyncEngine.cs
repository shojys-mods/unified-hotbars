using UnifiedHotbars.Core.Model;
using UnifiedHotbars.Core.Settings;
using UnifiedHotbars.Core.State;

namespace UnifiedHotbars.Core.Sync;

public enum SyncQuestion
{
    None,

    /// <summary>Automatic sync has no usable shared state: may it be created from this character?</summary>
    CreateState,

    /// <summary>Automatic sync was just turned on for bars that differ from the shared state: which side wins?</summary>
    ChooseSide,

    /// <summary>This character shares different bars to the shared state: should it match?</summary>
    MatchShareFlags,
}

public enum ActivityLevel
{
    /// <summary>Routine: worth listing, but not worth interrupting the player for.</summary>
    Quiet,
    Notable,
    Problem,
}

public sealed record Activity(DateTimeOffset At, string Text, ActivityLevel Level)
{
    public bool IsProblem => Level == ActivityLevel.Problem;
}

/// <summary>
/// Decides what moves between the logged-in character and the shared state, and when.
/// Not thread safe: everything runs on the game's main thread.
/// </summary>
public sealed class SyncEngine(
    IHotbarGateway gateway, SyncSettings settings, SharedStateStore store, BackupStore backups, TimeProvider clock)
{
    /// <summary>How long the hotbars must have been loaded before they are touched after login.</summary>
    public static readonly TimeSpan LoginDelay = TimeSpan.FromSeconds(2);

    /// <summary>For this long after a job is unlocked, changes to its bars are the game filling in defaults.</summary>
    public static readonly TimeSpan UnlockGrace = TimeSpan.FromSeconds(5);

    /// <summary>How long the game may take to act on a changed shared-bar setting.</summary>
    private static readonly TimeSpan ShareFlagsDelay = TimeSpan.FromSeconds(3);

    /// <summary>This many jobs losing every slot at once is a reset, not an edit.</summary>
    private const int WipeThreshold = 3;

    private const int ActivityLimit = 50;

    private readonly SlotTranslator translator = new(gateway);
    private readonly LinkedList<Activity> activity = [];
    private Session? session;
    private ulong pendingId;
    private DateTimeOffset readySince;

    public event Action<Activity>? ActivityAdded;

    public IEnumerable<Activity> RecentActivity => activity;
    public SharedStateStore Store => store;
    public BackupStore Backups => backups;

    /// <summary>The character being synchronised, or 0 when none is ready.</summary>
    public ulong ContentId => session?.ContentId ?? 0;

    public SyncQuestion Question { get; private set; }

    /// <summary>Goes up whenever something shown to the player may have changed.</summary>
    public int Revision { get; private set; }

    /// <summary>Call regularly. Notices logins and hotbar changes, and synchronises them.</summary>
    public void Tick()
    {
        var id = gateway.ReadyContentId;
        if (id == 0 || id != pendingId)
        {
            if (session is not null) Revision++;
            session = null;
            Question = SyncQuestion.None;
            pendingId = id;
            readySince = clock.GetUtcNow();
            return;
        }

        if (session is null)
        {
            if (clock.GetUtcNow() - readySince >= LoginDelay) Guard(BeginSession);
            return;
        }

        Guard(() =>
        {
            NoticeUnlocks(session);
            NoticeChanges(session);
            NoticeShareFlags(session);
            Question = Reconcile(session);
        });
    }

    /// <summary>Saves this character's bars to the shared state.</summary>
    /// <param name="target">One job or shared set, or null for everything that is not switched off.</param>
    public void Push(uint? target = null) => Guard(() =>
    {
        if (session is null) return;
        PushBars(session, Bars(session, mode => mode != SyncMode.Off, target), true);
    });

    /// <summary>Loads the shared state onto this character.</summary>
    public void Pull(uint? target = null) => Guard(() =>
    {
        if (session is null) return;
        var loaded = store.Load();
        if (loaded.State is not { } state)
        {
            Log(loaded.Error ?? "There is no shared state to pull yet.", true);
            return;
        }

        PullBars(session, state, Bars(session, mode => mode != SyncMode.Off, target), true);
        session.CheckShareFlags = true;
    });

    /// <summary>Answers <see cref="SyncQuestion.CreateState"/>.</summary>
    public void CreateState() => Push();

    /// <summary>Answers <see cref="SyncQuestion.ChooseSide"/>.</summary>
    public void ChooseSide(bool useShared) => Guard(() =>
    {
        if (session is null || Question != SyncQuestion.ChooseSide || store.Load().State is not { } state) return;
        var bars = UnreconciledBars(session);
        if (useShared) PullBars(session, state, bars);
        else PushBars(session, bars, false);
    });

    /// <summary>Answers <see cref="SyncQuestion.MatchShareFlags"/>.</summary>
    public void MatchShareFlags(bool match) => Guard(() =>
    {
        if (session is null || store.Load().State?.ShareFlags is not { } flags) return;
        session.CheckShareFlags = false;
        if (match)
        {
            gateway.SetShareFlags(flags);
            session.ExpectedShareFlags = (flags, clock.GetUtcNow() + ShareFlagsDelay);
            Log("Matched which bars are shared.");
        }
        else
        {
            settings.Character(session.ContentId).DeclinedShareFlags = flags;
        }

        Revision++;
    });

    public uint? StateShareFlags => store.Load().State?.ShareFlags;

    /// <summary>How many slots would change if this job or shared set were pulled now. Null when it is not in the shared state.</summary>
    public int? Differences(uint target)
    {
        if (session is null || store.Load().State is not { } state) return null;
        var bars = Bars(session, mode => mode != SyncMode.Off, target).Where(b => state.Bar(b) is not null).ToList();
        return bars.Count == 0 ? null : PlanPull(session, state, bars).Count;
    }

    /// <summary>Whether the logged-in character has a job. Matching only involves jobs it has.</summary>
    public bool IsUnlocked(uint job) => session?.Unlocked.Contains(job) == true;

    /// <summary>Turns gatherer sync on, making the other gatherer match <paramref name="source"/>.</summary>
    public void EnableGathererSync(uint source) => Guard(() =>
    {
        if (session is null) return;
        settings.Character(session.ContentId).GathererSync = true;
        MatchOthersTo(session, source);
        Log(source == GathererActions.Miner ? "Botanist now matches Miner." : "Miner now matches Botanist.");
    });

    /// <summary>Turns crafter sync on, making the chosen crafters match <paramref name="source"/>, which must be one of them.</summary>
    public void EnableCrafterSync(uint source, IReadOnlySet<uint> crafters) => Guard(() =>
    {
        if (session is null || !crafters.Contains(source)) return;
        var character = settings.Character(session.ContentId);
        character.CrafterSync = true;
        character.CraftersLeftOut = [.. CrafterActions.Jobs.Where(j => !crafters.Contains(j))];
        MatchOthersTo(session, source);
        Log($"{crafters.Count} crafters now have matching hotbars.");
    });

    private void MatchOthersTo(Session s, uint source)
    {
        BackUpCharacter(s);
        // The baseline stays as it was, so the next tick sees these as edits and shares them.
        var group = new GroupKey(source);
        gateway.Write(PlanMatch(gateway.Read(), group, Partners(s, group)));
    }

    /// <summary>Replaces the shared state with an imported one.</summary>
    /// <exception cref="FormatException">The text is not a shared state.</exception>
    public void Import(string text, bool apply)
    {
        var state = StateSerializer.Read(text);
        if (state.Kind != StateKind.Shared) throw new FormatException("This is a backup of one character, not a shared state.");
        if (state.Groups.Count == 0) throw new FormatException("The file contains no hotbars.");
        Guard(() =>
        {
            backups.SaveShared(store.FilePath);
            store.Replace(state);
            session?.Reconciled.Clear();
            Log("Imported a shared state.");
            if (apply) Pull();
        });
    }

    /// <summary>
    /// Puts a backup back. A character backup counts as an edit, so automatic sync shares it. This may turn
    /// off gatherer or crafter sync, so save the settings afterwards.
    /// </summary>
    public void Restore(Backup backup) => Guard(() =>
    {
        var text = File.ReadAllText(backup.Path);
        if (backup.ContentId is null)
        {
            Import(text, false);
            return;
        }

        if (session is null || backup.ContentId != session.ContentId) return;
        var state = StateSerializer.Read(text);
        var current = gateway.Read();
        var changes = new List<SlotChange>();
        foreach (var (group, content) in state.Groups)
        foreach (var (bar, slots) in content.Bars)
        for (var i = 0; i < slots.Length; i++)
        {
            var key = new SlotKey(new BarKey(group, bar), i);
            if (current.Contains(group) && current[key] != slots[i]) changes.Add(new SlotChange(key, slots[i]));
        }

        BackUpCharacter(session);
        foreach (var change in changes) current[change.Key] = change.Value;
        StopMatchingIfDifferent(session, current);
        gateway.Write(changes);
        Log($"Restored {Count(changes.Count, "slot")} from a backup.");
    });

    /// <summary>Otherwise matching would copy one restored job over the others and undo the restore.</summary>
    private void StopMatchingIfDifferent(Session s, HotbarSnapshot restored)
    {
        var character = settings.Character(s.ContentId);
        if (Differs(GathererActions.Miner))
        {
            character.GathererSync = false;
            Log("Turned off gatherer sync, because these jobs differ in the backup.");
        }

        if (Differs(CrafterActions.Jobs.FirstOrDefault(j => Partners(s, new GroupKey(j)).Count > 0)))
        {
            character.CrafterSync = false;
            Log("Turned off crafter sync, because these jobs differ in the backup.");
        }

        bool Differs(uint job) => PlanMatch(restored, new GroupKey(job), Partners(s, new GroupKey(job))).Count > 0;
    }

    private void BeginSession()
    {
        var character = settings.Character(pendingId);
        session = new Session(pendingId, gateway.Read(), gateway.ShareFlags);
        foreach (var group in session.Baseline.Groups)
            if (gateway.IsJobUnlocked(group.JobId)) session.Unlocked.Add(group.JobId);
        if (character.Name.Length == 0) character.Name = gateway.CharacterName;

        // At login the shared state has priority, so automatic bars are pulled without asking.
        var bars = Bars(session, mode => mode == SyncMode.Auto);
        if (bars.Count > 0 && store.Load().State is { } state)
        {
            PullBars(session, state, bars.Where(b => state.Bar(b) is not null).ToList());
            session.CheckShareFlags = true;
        }

        Question = Reconcile(session);
        Revision++;
    }

    private void NoticeUnlocks(Session s)
    {
        var unlocked = new List<GroupKey>();
        foreach (var group in s.Baseline.Groups)
        {
            if (s.Unlocked.Contains(group.JobId) || !gateway.IsJobUnlocked(group.JobId)) continue;
            s.Unlocked.Add(group.JobId);
            s.GraceUntil[group.JobId] = clock.GetUtcNow() + UnlockGrace;
            unlocked.Add(group);
            Revision++;
        }

        var filled = unlocked.SelectMany(g => PlanFill(s, s.Baseline, g)).ToList();

        if (filled.Count == 0) return;
        gateway.Write(filled);
        s.Baseline = gateway.Read();
    }

    private void NoticeChanges(Session s)
    {
        if (s.Unsettled is null && !gateway.HasChangedSinceRead()) return;

        // Wait until two reads agree, so that a half-finished drag or job change is not shared.
        var current = gateway.Read();
        if (s.Unsettled is null || s.Unsettled.ChangesTo(current).Count > 0)
        {
            s.Unsettled = current;
            return;
        }

        s.Unsettled = null;
        var changes = s.Baseline.ChangesTo(current);
        if (changes.Count == 0) return;
        Revision++;

        if (current.Groups.Count(g => current.IsGroupEmpty(g) && !s.Baseline.IsGroupEmpty(g)) >= WipeThreshold)
        {
            s.Baseline = current;
            s.Reconciled.Clear();
            Log("Several jobs lost all their hotbars at once. Nothing was shared.", true);
            return;
        }

        var graced = changes.Where(c => InGrace(s, c.Key.Bar.Group.JobId)).Select(c => c.Key.Bar.Group).ToHashSet();
        var edits = changes.Where(c => !graced.Contains(c.Key.Bar.Group)).Select(c => c.Key).ToList();
        s.Reconciled.RemoveWhere(b => graced.Contains(b.Group));

        var mirrored = PlanMirror(s, edits, current);
        mirrored.AddRange(graced.SelectMany(g => PlanFill(s, current, g)));
        if (mirrored.Count > 0)
        {
            gateway.Write(mirrored);
            current = gateway.Read();
            edits.AddRange(mirrored.Select(c => c.Key));
        }

        s.Baseline = current;
        var shared = edits.Where(k => s.Reconciled.Contains(k.Bar)).ToList();
        if (shared.Count == 0) return;

        var by = settings.Character(s.ContentId).Name;
        var saved = 0;
        var usable = store.Update(state =>
        {
            foreach (var key in shared)
            {
                if (state.Bar(key.Bar) is not { } slots)
                {
                    state.SetBar(key.Bar, ToShared(current.GetBar(key.Bar)), clock.GetUtcNow(), by);
                    saved++;
                    continue;
                }

                var value = translator.ToShared(current[key]);
                if (slots[key.Slot] == value) continue;
                slots[key.Slot] = value;
                state.Touch(key.Bar.Group, clock.GetUtcNow(), by);
                saved++;
            }

            return saved > 0;
        });
        if (!usable) s.Reconciled.Clear();
        else if (saved > 0) Log($"Saved {Count(saved, "change")} to the shared state.", quiet: true);
    }

    private void NoticeShareFlags(Session s)
    {
        var flags = gateway.ShareFlags;
        if (s.ExpectedShareFlags is { } expected)
        {
            // This is the plugin's own change arriving, so it must not be saved as if the player made it.
            if (flags != expected.Flags && clock.GetUtcNow() < expected.Until) return;
            if (flags != expected.Flags) Log("The game did not accept all of the shared-bar settings.", true);
            s.ExpectedShareFlags = null;
            s.ShareFlags = flags;
        }

        if (flags == s.ShareFlags) return;
        s.ShareFlags = flags;
        Revision++;
        if (settings.Resolve(s.ContentId, RuleSet.SharedHotbars) != SyncMode.Auto) return;
        store.Update(state =>
        {
            if (state.ShareFlags == flags) return false;
            state.ShareFlags = flags;
            return true;
        });
    }

    /// <summary>
    /// Brings automatic bars that are not in step yet into step, for example after a mode change or a job
    /// unlock. Edits are only shared for bars that are in step, so an old character cannot overwrite the
    /// shared state just because automatic sync was switched on.
    /// </summary>
    private SyncQuestion Reconcile(Session s)
    {
        var bars = UnreconciledBars(s);
        if (bars.Count > 0)
        {
            if (store.Load().State is not { } state) return SyncQuestion.CreateState;

            var missing = bars.Where(b => state.Bar(b) is null).ToList();
            if (missing.Count > 0) PushBars(s, missing, false);

            var justUnlocked = bars.Where(b => InGrace(s, b.Group.JobId) && state.Bar(b) is not null).ToList();
            if (justUnlocked.Count > 0)
            {
                // A job that matches others was just filled from one of them.
                s.Reconciled.UnionWith(justUnlocked.Where(b => FillSource(s, b.Group) is not null));
                PullBars(s, state, justUnlocked.Where(b => FillSource(s, b.Group) is null).ToList());
            }

            var differing = PlanPull(s, state, UnreconciledBars(s)).Select(c => c.Key.Bar).ToHashSet();
            s.Reconciled.UnionWith(UnreconciledBars(s).Where(b => !differing.Contains(b)));
            if (differing.Count > 0) return SyncQuestion.ChooseSide;
        }

        return s.CheckShareFlags
            && store.Load().State?.ShareFlags is { } flags
            && flags != gateway.ShareFlags
            && settings.Character(s.ContentId).DeclinedShareFlags != flags
                ? SyncQuestion.MatchShareFlags
                : SyncQuestion.None;
    }

    private List<BarKey> UnreconciledBars(Session s)
    {
        var bars = Bars(s, mode => mode == SyncMode.Auto);
        s.Reconciled.IntersectWith(bars);
        return bars.Where(b => !s.Reconciled.Contains(b)).ToList();
    }

    private List<BarKey> Bars(Session s, Func<SyncMode, bool> include, uint? target = null)
    {
        var result = new List<BarKey>();
        foreach (var group in s.Baseline.Groups.Where(g => s.Unlocked.Contains(g.JobId)))
        for (var i = 0; i < HotbarLayout.Bars; i++)
        {
            var bar = new BarKey(group, i);
            if ((target is null || RuleSet.TargetOf(bar) == target) && include(settings.Resolve(s.ContentId, bar))) result.Add(bar);
        }

        return result;
    }

    private void PushBars(Session s, List<BarKey> bars, bool requested)
    {
        var current = gateway.Read();
        s.Unsettled ??= current; // Reading hides any very recent edit from the next tick, so have it look anyway.

        // A job with nothing on any bar has never been set up here, so it has nothing worth sharing.
        var filled = bars.Where(b => b.Group.IsShared || !current.IsGroupEmpty(b.Group)).ToList();
        if (filled.Count == 0)
        {
            s.Reconciled.UnionWith(bars);
            if (requested) Log("There was nothing to push.");
            return;
        }

        var by = settings.Character(s.ContentId).Name;
        if (requested) backups.SaveShared(store.FilePath);

        bool Apply(SharedState state)
        {
            foreach (var bar in filled) state.SetBar(bar, ToShared(current.GetBar(bar)), clock.GetUtcNow(), by);
            if (requested || state.ShareFlags is null) state.ShareFlags = gateway.ShareFlags;
            return true;
        }

        if (!store.Update(Apply))
        {
            var fresh = new SharedState();
            Apply(fresh);
            store.Replace(fresh);
        }

        s.Reconciled.UnionWith(bars);
        Log($"Saved {Count(filled.Count, "bar")} to the shared state.", quiet: !requested);
    }

    private void PullBars(Session s, SharedState state, List<BarKey> bars, bool requested = false)
    {
        s.Baseline = gateway.Read(); // Edits since the last tick must be compared too.
        var result = gateway.Read();
        foreach (var change in PlanPull(s, state, bars)) result[change.Key] = change.Value;

        // The shared state may come from characters that do not match these jobs. The newest one wins.
        var newest = bars.Where(b => state.Bar(b) is not null).Select(b => b.Group).Distinct()
            .OrderByDescending(g => state.Groups[g].UpdatedAt).ThenBy(g => g.JobId);
        var matched = new HashSet<GroupKey>();
        foreach (var group in newest)
        {
            var partners = Partners(s, group);
            if (partners.Count == 0 || !matched.Add(group)) continue;
            matched.UnionWith(partners);
            foreach (var change in PlanMatch(result, group, partners)) result[change.Key] = change.Value;
        }

        // Only the end result is written, so jobs that already match are not rewritten at each login.
        var changes = s.Baseline.ChangesTo(result);
        if (changes.Count > 0)
        {
            BackUpCharacter(s);
            gateway.Write(changes);
        }

        s.Baseline = gateway.Read();
        s.Unsettled = null;
        s.Reconciled.UnionWith(bars);
        if (changes.Count > 0) Log($"Updated {Count(changes.Count, "slot")} from the shared state.");
        else Log("Already up to date with the shared state.", quiet: !requested);
    }

    private List<SlotChange> PlanPull(Session s, SharedState state, IEnumerable<BarKey> bars)
    {
        var changes = new List<SlotChange>();
        foreach (var bar in bars)
        {
            if (state.Bar(bar) is not { } slots) continue;
            for (var i = 0; i < slots.Length; i++)
            {
                var key = new SlotKey(bar, i);
                if (translator.ToCharacter(slots[i], s.Baseline[key]) is { } value) changes.Add(new SlotChange(key, value));
            }
        }

        return changes;
    }

    /// <summary>What to write to the matching jobs after these slots were edited.</summary>
    private List<SlotChange> PlanMirror(Session s, List<SlotKey> edits, HotbarSnapshot current)
    {
        var result = new List<SlotChange>();
        var handled = new HashSet<SlotKey>();
        foreach (var key in edits)
        {
            // When one position changed on several matching jobs, the first one speaks for all of them.
            if (!handled.Add(key)) continue;
            foreach (var partner in Partners(s, key.Bar.Group))
            {
                var other = key with { Bar = key.Bar with { Group = partner } };
                handled.Add(other);
                var value = Translate(current[key], partner);
                if (current[other] != value) result.Add(new SlotChange(other, value));
            }
        }

        return result;
    }

    /// <summary>What to write so that other jobs match all of <paramref name="source"/>.</summary>
    private static List<SlotChange> PlanMatch(HotbarSnapshot current, GroupKey source, IEnumerable<GroupKey> targets)
    {
        var result = new List<SlotChange>();
        foreach (var target in targets)
        for (var bar = 0; bar < HotbarLayout.Bars; bar++)
        for (var slot = 0; slot < HotbarLayout.Slots; slot++)
        {
            var value = Translate(current[new SlotKey(new BarKey(source, bar), slot)], target);
            var key = new SlotKey(new BarKey(target, bar), slot);
            if (current[key] != value) result.Add(new SlotChange(key, value));
        }

        return result;
    }

    /// <summary>What to write to fill a newly unlocked job from one that it matches.</summary>
    private List<SlotChange> PlanFill(Session s, HotbarSnapshot current, GroupKey group) =>
        FillSource(s, group) is { } source ? PlanMatch(current, source, [group]) : [];

    private GroupKey? FillSource(Session s, GroupKey group) =>
        Partners(s, group).Where(g => !InGrace(s, g.JobId)).Select(g => (GroupKey?)g).FirstOrDefault();

    /// <summary>The unlocked jobs whose hotbars must match this one's. PvP hotbars never match others.</summary>
    private List<GroupKey> Partners(Session s, GroupKey group) =>
        group.PvP || !s.Unlocked.Contains(group.JobId)
            ? []
            : settings.Character(s.ContentId).MatchingJobs(group.JobId)
                .Where(j => j != group.JobId && s.Unlocked.Contains(j))
                .Select(j => new GroupKey(j))
                .ToList();

    private static Slot Translate(Slot slot, GroupKey target) =>
        CrafterActions.IsCrafter(target.JobId) ? CrafterActions.Translate(slot, target.JobId) : GathererActions.Translate(slot);

    private bool InGrace(Session s, uint job) => s.GraceUntil.TryGetValue(job, out var until) && clock.GetUtcNow() < until;

    private Slot[] ToShared(Slot[] slots) => Array.ConvertAll(slots, translator.ToShared);

    private void BackUpCharacter(Session s)
    {
        var current = gateway.Read();
        var state = new SharedState { Kind = StateKind.Character, ShareFlags = gateway.ShareFlags };
        foreach (var group in current.Groups) // Empty ones too, so that a restore can empty them again.
        for (var i = 0; i < HotbarLayout.Bars; i++)
            state.SetBar(new BarKey(group, i), current.GetBar(new BarKey(group, i)), clock.GetUtcNow(), "");
        backups.SaveCharacter(s.ContentId, state);
    }

    private void Guard(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException)
        {
            // Whatever failed may not have been shared, so the affected bars have to be compared again.
            session?.Reconciled.Clear();
            Log(e.Message, true);
        }
    }

    private void Log(string text, bool isProblem = false, bool quiet = false)
    {
        Revision++;
        var level = isProblem ? ActivityLevel.Problem : quiet ? ActivityLevel.Quiet : ActivityLevel.Notable;
        var entry = new Activity(clock.GetUtcNow(), text, level);
        if (isProblem && activity.First?.Value is { IsProblem: true } last && last.Text == text) return;
        activity.AddFirst(entry);
        if (activity.Count > ActivityLimit) activity.RemoveLast();
        ActivityAdded?.Invoke(entry);
    }

    private static string Count(int count, string noun) => $"{count} {noun}{(count == 1 ? "" : "s")}";

    private sealed class Session(ulong contentId, HotbarSnapshot baseline, uint shareFlags)
    {
        public ulong ContentId { get; } = contentId;
        public HotbarSnapshot Baseline { get; set; } = baseline;
        public HotbarSnapshot? Unsettled { get; set; }
        public uint ShareFlags { get; set; } = shareFlags;
        public (uint Flags, DateTimeOffset Until)? ExpectedShareFlags { get; set; }
        public bool CheckShareFlags { get; set; }
        public HashSet<uint> Unlocked { get; } = [0];
        public Dictionary<uint, DateTimeOffset> GraceUntil { get; } = [];
        public HashSet<BarKey> Reconciled { get; } = [];
    }
}
