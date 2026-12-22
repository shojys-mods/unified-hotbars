using UnifiedHotbars.Core.Model;
using UnifiedHotbars.Core.Settings;
using UnifiedHotbars.Core.State;
using UnifiedHotbars.Core.Sync;

namespace UnifiedHotbars.Core.Tests;

public sealed class SyncEngineTests : IDisposable
{
    private const uint Dragoon = 22;
    private const uint Reaper = 39;
    private const uint Sage = 40;

    private readonly World world = new();
    private readonly FakeCharacter main = new(1, "Main", Dragoon, Reaper, Sage, 16, 17);
    private readonly FakeCharacter alt = new(2, "Alt", Dragoon, Reaper, Sage, 16, 17);

    public void Dispose() => world.Dispose();

    /// <summary>Full auto, with a shared state created from the main character.</summary>
    private void StartFullAuto()
    {
        world.Settings.Mode = OperatingMode.FullAuto;
        world.Login(main);
        world.Engine.CreateState();
        world.Settle();
        Assert.Equal(SyncQuestion.None, world.Engine.Question);
    }

    [Fact]
    public void Full_auto_asks_before_creating_missing_state()
    {
        world.Settings.Mode = OperatingMode.FullAuto;
        main[Reaper, 0, 0] = Slot.Action(1);
        world.Login(main);

        Assert.Equal(SyncQuestion.CreateState, world.Engine.Question);
        Assert.False(File.Exists(world.StatePath));

        world.Engine.CreateState();
        world.Settle();

        Assert.Equal(SyncQuestion.None, world.Engine.Question);
        Assert.Equal(Slot.Action(1), world.State.Bar(new BarKey(new GroupKey(Reaper), 0))![0]);
    }

    [Theory]
    [InlineData("", StateStatus.Empty)]
    [InlineData("not json", StateStatus.Invalid)]
    [InlineData("""{"format":"unified-hotbars","version":1,"groups":{}}""", StateStatus.Empty)]
    [InlineData("""{"format":"unified-hotbars","version":99,"groups":{}}""", StateStatus.Invalid)]
    public void Full_auto_asks_when_state_is_unusable_and_keeps_a_copy(string content, StateStatus status)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(world.StatePath)!);
        File.WriteAllText(world.StatePath, content);
        world.Settings.Mode = OperatingMode.FullAuto;
        main[Reaper, 0, 0] = Slot.Action(1);
        world.Login(main);
        main[Reaper, 0, 1] = Slot.Action(2);
        world.Settle();

        Assert.Equal(status, world.Store.Load().Status);
        Assert.Equal(SyncQuestion.CreateState, world.Engine.Question);
        Assert.Equal(content, File.ReadAllText(world.StatePath));

        world.Engine.CreateState();

        Assert.Equal(StateStatus.Ready, world.Store.Load().Status);
        Assert.Equal(content, File.ReadAllText(Assert.Single(world.Backups.All).Path));
    }

    [Fact]
    public void Shared_state_wins_at_login_then_edits_flow_back()
    {
        main[Reaper, 0, 0] = Slot.Action(1);
        StartFullAuto();
        alt[Reaper, 0, 0] = Slot.Action(9);
        world.Login(alt);
        Assert.Equal(Slot.Action(1), alt[Reaper, 0, 0]);

        alt[Reaper, 0, 1] = Slot.Action(2);
        world.Settle();
        world.Login(main);
        Assert.Equal(Slot.Action(2), main[Reaper, 0, 1]);
    }

    [Fact]
    public void Clearing_a_slot_is_shared()
    {
        main[Reaper, 0, 0] = Slot.Action(1);
        main[Reaper, 0, 1] = Slot.Action(2);
        StartFullAuto();
        world.Login(alt);
        alt[Reaper, 0, 0] = Slot.Empty;
        world.Settle();
        world.Login(main);
        Assert.Equal(Slot.Empty, main[Reaper, 0, 0]);
        Assert.Equal(Slot.Action(2), main[Reaper, 0, 1]);
    }

    [Fact]
    public void Login_backs_up_what_it_replaces()
    {
        main[Reaper, 0, 0] = Slot.Action(1);
        StartFullAuto();
        alt[Reaper, 0, 0] = Slot.Action(9);
        world.Login(alt);

        world.Engine.Restore(Assert.Single(world.Backups.All, b => b.ContentId == alt.Id));

        Assert.Equal(Slot.Action(9), alt[Reaper, 0, 0]);
    }

    [Fact]
    public void Push_pull_only_acts_when_asked()
    {
        main[Reaper, 0, 0] = Slot.Action(1);
        world.Login(main);
        world.Settle();
        Assert.Equal(SyncQuestion.None, world.Engine.Question);
        Assert.False(File.Exists(world.StatePath));

        world.Engine.Push();
        world.Login(alt);
        Assert.Equal(Slot.Empty, alt[Reaper, 0, 0]);

        world.Engine.Pull();
        Assert.Equal(Slot.Action(1), alt[Reaper, 0, 0]);

        alt[Reaper, 0, 0] = Slot.Action(5);
        world.Settle();
        Assert.Equal(Slot.Action(1), world.State.Bar(new BarKey(new GroupKey(Reaper), 0))![0]);
    }

    [Fact]
    public void Semi_auto_only_automates_chosen_characters()
    {
        main[Reaper, 0, 0] = Slot.Action(1);
        world.Login(main);
        world.Engine.Push();
        world.Settings.Mode = OperatingMode.SemiAuto;
        world.Settings.Rules.JobModes[Reaper] = SyncMode.Auto;

        world.Login(alt);
        Assert.Equal(Slot.Empty, alt[Reaper, 0, 0]);

        world.Settings.Character(alt.Id).AutoSync = true;
        world.Login(alt);
        Assert.Equal(Slot.Action(1), alt[Reaper, 0, 0]);
    }

    [Fact]
    public void Job_modes_decide_what_is_automatic_manual_or_off()
    {
        foreach (var job in new[] { Reaper, Sage, Dragoon }) main[job, 0, 0] = Slot.Action(job);
        world.Login(main);
        world.Engine.Push();

        world.Settings.Rules.DefaultMode = SyncMode.Off;
        world.Settings.Rules.JobModes[Reaper] = SyncMode.Auto;
        world.Settings.Rules.JobModes[Sage] = SyncMode.PushPull;

        world.Login(alt);
        Assert.Equal(Slot.Action(Reaper), alt[Reaper, 0, 0]);
        Assert.Equal(Slot.Empty, alt[Sage, 0, 0]);

        world.Engine.Pull();
        Assert.Equal(Slot.Action(Sage), alt[Sage, 0, 0]);
        Assert.Equal(Slot.Empty, alt[Dragoon, 0, 0]);
    }

    [Fact]
    public void Shared_hotbars_and_shared_cross_hotbars_have_their_own_modes()
    {
        main[0, 3, 0] = Slot.Action(1);
        main[0, 12, 0] = Slot.Action(2);
        world.Login(main);
        world.Engine.Push();
        world.Settings.Rules.DefaultMode = SyncMode.Off;
        world.Settings.Rules.JobModes[RuleSet.SharedCrossHotbars] = SyncMode.Auto;

        world.Login(alt);

        Assert.Equal(Slot.Empty, alt[0, 3, 0]);
        Assert.Equal(Slot.Action(2), alt[0, 12, 0]);
    }

    [Fact]
    public void Shared_and_job_versions_of_a_bar_sync_separately_whatever_is_shown()
    {
        main.ShareFlags = 0b1;
        main[0, 0, 0] = Slot.Action(1);
        main[Reaper, 0, 0] = Slot.Action(2);
        StartFullAuto();
        alt.ShareFlags = 0;
        world.Login(alt);

        Assert.Equal(Slot.Action(1), alt[0, 0, 0]);
        Assert.Equal(Slot.Action(2), alt[Reaper, 0, 0]);
    }

    [Fact]
    public void Excluded_bars_and_pvp_are_left_alone()
    {
        main[Reaper, 0, 0] = Slot.Action(1);
        main[Reaper, 1, 0] = Slot.Action(2);
        main[Reaper, 0, 0, true] = Slot.Action(3);
        world.Settings.Rules.JobBars &= ~0b10u;
        StartFullAuto();
        world.Login(alt);
        Assert.Equal(Slot.Action(1), alt[Reaper, 0, 0]);
        Assert.Equal(Slot.Empty, alt[Reaper, 1, 0]);
        Assert.Equal(Slot.Empty, alt[Reaper, 0, 0, true]);

        world.Settings.Rules.SyncPvP = true;
        world.Login(main);
        world.Login(alt);
        Assert.Equal(Slot.Action(3), alt[Reaper, 0, 0, true]);
    }

    [Fact]
    public void A_character_can_follow_its_own_rules()
    {
        main[Reaper, 0, 0] = Slot.Action(1);
        StartFullAuto();
        world.Settings.Character(alt.Id).OwnRules = new RuleSet { DefaultMode = SyncMode.Off };
        world.Login(alt);
        Assert.Equal(Slot.Empty, alt[Reaper, 0, 0]);
    }

    [Fact]
    public void Turning_on_auto_mid_session_asks_which_side_wins()
    {
        main[Reaper, 0, 0] = Slot.Action(1);
        world.Login(main);
        world.Engine.Push();
        alt[Reaper, 0, 0] = Slot.Action(9);
        world.Login(alt);

        world.Settings.Mode = OperatingMode.FullAuto;
        world.Settle();
        Assert.Equal(SyncQuestion.ChooseSide, world.Engine.Question);
        Assert.Equal(Slot.Action(9), alt[Reaper, 0, 0]);
        Assert.Equal(Slot.Action(1), world.State.Bar(new BarKey(new GroupKey(Reaper), 0))![0]);

        world.Engine.ChooseSide(false);
        world.Settle();
        Assert.Equal(SyncQuestion.None, world.Engine.Question);
        Assert.Equal(Slot.Action(9), world.State.Bar(new BarKey(new GroupKey(Reaper), 0))![0]);
    }

    [Fact]
    public void A_job_one_character_lacks_neither_wipes_nor_is_wiped()
    {
        main.Jobs.Remove(Reaper);
        main[Dragoon, 0, 0] = Slot.Action(1);
        StartFullAuto();
        alt[Reaper, 0, 0] = Slot.Action(9);
        world.Login(alt);
        world.Settle();
        Assert.Equal(Slot.Action(9), alt[Reaper, 0, 0]);
        Assert.Equal(Slot.Action(9), world.State.Bar(new BarKey(new GroupKey(Reaper), 0))![0]);
    }

    [Fact]
    public void Defaults_from_a_new_job_do_not_overwrite_the_shared_state()
    {
        main[Reaper, 0, 0] = Slot.Action(1);
        StartFullAuto();
        alt.Jobs.Remove(Reaper);
        world.Login(alt);

        alt.Jobs.Add(Reaper);
        world.Settle();
        alt[Reaper, 0, 0] = Slot.Action(500);
        world.Settle();
        world.Settle();

        Assert.Equal(Slot.Action(1), alt[Reaper, 0, 0]);
        Assert.Equal(Slot.Action(1), world.State.Bar(new BarKey(new GroupKey(Reaper), 0))![0]);
    }

    [Fact]
    public void Losing_many_jobs_at_once_is_not_shared()
    {
        foreach (var job in new[] { Reaper, Sage, Dragoon }) main[job, 0, 0] = Slot.Action(job);
        StartFullAuto();
        main.Slots.Clear();
        world.Settle();
        Assert.Equal(Slot.Action(Reaper), world.State.Bar(new BarKey(new GroupKey(Reaper), 0))![0]);
        Assert.Equal(SyncQuestion.ChooseSide, world.Engine.Question);
    }

    [Fact]
    public void Gearsets_follow_the_job_and_personal_macros_stay_put()
    {
        main.Gearsets[0] = Dragoon;
        main.Gearsets[4] = Reaper;
        main.Gearsets[5] = Sage;
        main[0, 3, 0] = new Slot(Slot.GearsetType, 0);
        main[0, 3, 1] = new Slot(Slot.GearsetType, 4);
        main[0, 3, 2] = new Slot(Slot.GearsetType, 5);
        main[0, 3, 3] = new Slot(Slot.MacroType, 0);
        main[0, 3, 4] = new Slot(Slot.MacroType, 256);
        StartFullAuto();

        alt.Gearsets[2] = Dragoon;
        alt.Gearsets[7] = Reaper;
        alt.Gearsets[8] = Reaper;
        alt[0, 3, 1] = new Slot(Slot.GearsetType, 8);
        alt[0, 3, 2] = Slot.Action(50);
        alt[0, 3, 3] = Slot.Action(60);
        world.Login(alt);

        Assert.Equal(new Slot(Slot.GearsetType, 2), alt[0, 3, 0]);
        Assert.Equal(new Slot(Slot.GearsetType, 8), alt[0, 3, 1]);
        Assert.Equal(Slot.Action(50), alt[0, 3, 2]);
        Assert.Equal(Slot.Action(60), alt[0, 3, 3]);
        Assert.Equal(new Slot(Slot.MacroType, 256), alt[0, 3, 4]);

        world.Settle();
        Assert.Equal(SyncQuestion.None, world.Engine.Question);
        world.Login(main);
        Assert.Equal(new Slot(Slot.GearsetType, 5), main[0, 3, 2]);
        Assert.Equal(new Slot(Slot.MacroType, 0), main[0, 3, 3]);
    }

    [Theory]
    [InlineData(16, 17, 228, 211)]
    [InlineData(17, 16, 215, 232)]
    public void Gatherer_sync_mirrors_equivalent_actions(uint from, uint to, uint action, uint equivalent)
    {
        world.Settings.Character(main.Id).GathererSync = true;
        world.Login(main);
        main[from, 0, 0] = Slot.Action(action);
        main[from, 1, 0] = new Slot(10, 4);
        world.Settle();
        Assert.Equal(Slot.Action(equivalent), main[to, 0, 0]);
        Assert.Equal(new Slot(10, 4), main[to, 1, 0]);
        Assert.Equal(Slot.Action(action), main[from, 0, 0]);
    }

    [Fact]
    public void Gatherer_sync_is_per_character()
    {
        world.Settings.Character(main.Id).GathererSync = true;
        world.Login(alt);
        alt[16, 0, 0] = Slot.Action(228);
        world.Settle();
        Assert.Equal(Slot.Empty, alt[17, 0, 0]);
    }

    [Fact]
    public void Mirrored_gatherer_edits_reach_the_shared_state_for_both_jobs()
    {
        world.Settings.Character(main.Id).GathererSync = true;
        main[0, 3, 0] = Slot.Action(1);
        main[16, 0, 1] = Slot.Action(227);
        main[17, 0, 1] = Slot.Action(210);
        StartFullAuto();
        main[16, 0, 0] = Slot.Action(228);
        world.Settle();
        Assert.Equal(Slot.Action(228), world.State.Bar(new BarKey(new GroupKey(16), 0))![0]);
        Assert.Equal(Slot.Action(211), world.State.Bar(new BarKey(new GroupKey(17), 0))![0]);
    }

    [Fact]
    public void Enabling_gatherer_sync_copies_the_chosen_job()
    {
        main[16, 0, 0] = Slot.Action(228);
        main[17, 0, 0] = Slot.Action(210);
        main[17, 2, 5] = Slot.Action(815);
        world.Login(main);
        world.Engine.EnableGathererSync(17);
        world.Settle();
        Assert.Equal(Slot.Action(227), main[16, 0, 0]);
        Assert.Equal(Slot.Action(240), main[16, 2, 5]);
        Assert.Equal(Slot.Action(210), main[17, 0, 0]);
    }

    [Fact]
    public void Unlocking_the_second_gatherer_fills_it_from_the_first()
    {
        world.Settings.Character(main.Id).GathererSync = true;
        main.Jobs.Remove(17);
        main[16, 0, 0] = Slot.Action(228);
        world.Login(main);
        main.Jobs.Add(17);
        main[17, 0, 0] = Slot.Action(210);
        world.Settle();
        Assert.Equal(Slot.Action(211), main[17, 0, 0]);
        Assert.Equal(Slot.Action(228), main[16, 0, 0]);
    }

    [Fact]
    public void Different_shared_bars_are_offered_once_and_a_refusal_is_remembered()
    {
        main[Reaper, 0, 0] = Slot.Action(1);
        main.ShareFlags = 0b11;
        StartFullAuto();
        alt.ShareFlags = 0b1;
        world.Login(alt);
        Assert.Equal(SyncQuestion.MatchShareFlags, world.Engine.Question);

        world.Engine.MatchShareFlags(false);
        world.Login(alt);
        Assert.Equal(SyncQuestion.None, world.Engine.Question);
        Assert.Equal(0b1u, alt.ShareFlags);
        Assert.Equal(0b11u, world.State.ShareFlags);
    }

    [Theory]
    [InlineData(false, 0b11u)]
    [InlineData(true, 0b1u)]
    public void Matching_shared_bars_never_overwrites_the_shared_state(bool gameIgnoresIt, uint expected)
    {
        main[Reaper, 0, 0] = Slot.Action(1);
        main.ShareFlags = 0b11;
        StartFullAuto();
        alt.ShareFlags = 0b1;
        world.Login(alt);
        world.Gateway.DelayShareFlags = gameIgnoresIt;
        world.Engine.MatchShareFlags(true);
        for (var i = 0; i < 5; i++) world.Settle();
        Assert.Equal(expected, alt.ShareFlags);
        Assert.Equal(0b11u, world.State.ShareFlags);
    }

    [Fact]
    public void Import_replaces_the_state_and_can_be_undone()
    {
        main[Reaper, 0, 0] = Slot.Action(1);
        world.Login(main);
        world.Engine.Push();
        var exported = StateSerializer.Write(world.State, false);
        Assert.DoesNotContain("Main", exported);

        main[Reaper, 0, 0] = Slot.Action(2);
        world.Settle();
        world.Engine.Push();
        world.Engine.Import(exported, true);

        Assert.Equal(Slot.Action(1), main[Reaper, 0, 0]);
        Assert.Contains(world.Backups.All, b => b.ContentId is null);
        Assert.Contains(world.Backups.All, b => b.ContentId == main.Id);
    }

    [Fact]
    public void Nothing_is_rewritten_when_nothing_changed()
    {
        main[Reaper, 0, 0] = Slot.Action(1);
        StartFullAuto();
        var writes = world.Gateway.Writes;
        var file = File.ReadAllText(world.StatePath);
        world.Login(main);
        world.Settle();
        Assert.Equal(writes, world.Gateway.Writes);
        Assert.Equal(file, File.ReadAllText(world.StatePath));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_edit_just_before_a_manual_sync_is_not_missed(bool push)
    {
        world.Settings.Character(main.Id).GathererSync = true;
        main[16, 0, 0] = Slot.Action(227);
        main[17, 0, 0] = Slot.Action(210);
        world.Login(main);
        world.Engine.Push();
        world.Settle();

        main[16, 0, 0] = Slot.Action(228);
        if (push) world.Engine.Push();
        else world.Engine.Pull();
        world.Settle();

        var expected = push ? (Slot.Action(228), Slot.Action(211)) : (Slot.Action(227), Slot.Action(210));
        Assert.Equal(expected, (main[16, 0, 0], main[17, 0, 0]));
    }

    [Fact]
    public void The_newest_fifteen_backups_are_kept_for_each_owner()
    {
        for (var i = 0; i < BackupStore.Kept + 3; i++)
        {
            world.Backups.SaveCharacter(main.Id, new SharedState());
            if (i < 5) world.Backups.SaveCharacter(alt.Id, new SharedState());
            world.Wait(TimeSpan.FromSeconds(1));
        }

        var kept = world.Backups.All.Where(b => b.ContentId == main.Id).ToList();
        Assert.Equal(BackupStore.Kept, kept.Count);
        Assert.Equal(world.Clock.Now - TimeSpan.FromSeconds(1), kept[0].TakenAt);
        Assert.Equal(5, world.Backups.All.Count(b => b.ContentId == alt.Id));
    }

    private static Slot Craft(uint id) => new(Slot.CraftActionType, id);

    private static HashSet<uint> AllCrafters => [.. CrafterActions.Jobs];

    private FakeCharacter Crafter(params uint[] jobs) => new(3, "Crafter", jobs.Length > 0 ? jobs : [.. CrafterActions.Jobs]);

    [Fact]
    public void Crafter_sync_mirrors_an_edit_to_every_crafter()
    {
        var crafter = Crafter();
        world.Settings.Character(crafter.Id).CrafterSync = true;
        world.Login(crafter);
        crafter[12, 0, 0] = Slot.Action(265);
        crafter[12, 0, 1] = Craft(100045);
        crafter[12, 0, 2] = new Slot(Slot.MacroType, 5);
        world.Settle();
        Assert.Equal(Slot.Action(264), crafter[13, 0, 0]);
        Assert.Equal(Slot.Action(265), crafter[12, 0, 0]);
        foreach (var job in CrafterActions.Jobs)
        {
            Assert.Equal(CrafterActions.Translate(Craft(100045), job), crafter[job, 0, 1]);
            Assert.Equal(new Slot(Slot.MacroType, 5), crafter[job, 0, 2]);
        }
    }

    [Fact]
    public void Enabling_crafter_sync_for_some_leaves_the_others_alone()
    {
        var crafter = Crafter();
        crafter[8, 0, 0] = Craft(100001);
        foreach (var job in CrafterActions.Jobs.Skip(1)) crafter[job, 0, 0] = Slot.Action(1);
        world.Login(crafter);

        world.Engine.EnableCrafterSync(8, new HashSet<uint> { 8, 9, 15 });
        world.Settle();
        Assert.Equal(Craft(100015), crafter[9, 0, 0]);
        Assert.Equal(Craft(100105), crafter[15, 0, 0]);
        Assert.Equal(Slot.Action(1), crafter[10, 0, 0]);

        crafter[10, 1, 0] = Craft(100030);
        crafter[15, 2, 0] = Craft(100105);
        world.Settle();
        Assert.Equal(Slot.Empty, crafter[8, 1, 0]);
        Assert.Equal(Craft(100001), crafter[8, 2, 0]);
        Assert.Equal(Slot.Empty, crafter[10, 2, 0]);
        Assert.Contains(world.Backups.All, b => b.ContentId == crafter.Id);
    }

    [Fact]
    public void Crafters_do_not_affect_gatherers()
    {
        world.Settings.Character(3).CrafterSync = true;
        world.Settings.Character(3).GathererSync = true;
        var crafter = Crafter([.. CrafterActions.Jobs, 16, 17]);
        world.Login(crafter);
        crafter[8, 0, 0] = Craft(100001);
        crafter[16, 1, 0] = Slot.Action(228);
        world.Settle();
        Assert.Equal(Slot.Empty, crafter[16, 0, 0]);
        Assert.Equal(Slot.Empty, crafter[9, 1, 0]);
        Assert.Equal(Slot.Action(211), crafter[17, 1, 0]);
    }

    [Fact]
    public void Locked_crafters_wait_and_are_filled_when_unlocked()
    {
        var crafter = Crafter(8, 9);
        crafter[8, 0, 0] = Craft(100001);
        world.Login(crafter);
        world.Engine.EnableCrafterSync(8, AllCrafters);
        world.Settle();
        Assert.Equal(Slot.Empty, crafter[10, 0, 0]);

        crafter.Jobs.Add(10);
        crafter.Jobs.Add(11);
        crafter[10, 0, 0] = Slot.Action(1); // The game's own defaults
        world.Settle();
        Assert.Equal(Craft(100030), crafter[10, 0, 0]);
        Assert.Equal(Craft(100075), crafter[11, 0, 0]);
        Assert.Equal(Craft(100001), crafter[8, 0, 0]);
    }

    [Fact]
    public void Matched_crafters_reach_other_characters()
    {
        var crafter = Crafter();
        foreach (var job in CrafterActions.Jobs) crafter[job, 0, 1] = CrafterActions.Translate(Craft(100001), job);
        world.Settings.Mode = OperatingMode.FullAuto;
        world.Settings.Character(crafter.Id).CrafterSync = true;
        world.Login(crafter);
        world.Engine.CreateState();
        world.Settle();
        crafter[8, 0, 0] = Craft(100002);
        world.Settle();

        var other = new FakeCharacter(4, "Other", 14);
        world.Login(other);
        Assert.Equal(Craft(100091), other[14, 0, 0]);
    }

    [Fact]
    public void After_a_pull_the_newest_crafter_wins_and_nothing_is_asked()
    {
        var crafter = Crafter();
        crafter[8, 0, 0] = Craft(100001);
        crafter[9, 0, 0] = Craft(100015);
        world.Settings.Mode = OperatingMode.FullAuto;
        world.Login(crafter);
        world.Engine.CreateState();
        world.Settle();
        crafter[9, 0, 0] = Craft(100016);
        world.Settle();

        world.Settings.Character(crafter.Id).CrafterSync = true;
        world.Login(crafter);
        world.Settle();
        foreach (var job in CrafterActions.Jobs)
            Assert.Equal(CrafterActions.Translate(Craft(100016), job), crafter[job, 0, 0]);
        Assert.Equal(SyncQuestion.None, world.Engine.Question);

        var writes = world.Gateway.Writes;
        var backups = world.Backups.All.Count;
        world.Login(crafter);
        Assert.Equal(writes, world.Gateway.Writes);
        Assert.Equal(backups, world.Backups.All.Count);
    }

    [Fact]
    public void Restoring_the_backup_from_before_crafter_sync_undoes_it()
    {
        var crafter = Crafter();
        world.Settings.Character(crafter.Id).GathererSync = true;
        crafter[8, 0, 0] = Craft(100001);
        crafter[9, 0, 0] = Craft(100016);
        world.Login(crafter);
        world.Engine.EnableCrafterSync(8, AllCrafters);
        world.Settle();
        Assert.Equal(Craft(100015), crafter[9, 0, 0]);

        world.Engine.Restore(world.Backups.All.First(b => b.ContentId == crafter.Id));
        world.Settle();

        Assert.Equal(Craft(100001), crafter[8, 0, 0]);
        Assert.Equal(Craft(100016), crafter[9, 0, 0]);
        Assert.Equal(Slot.Empty, crafter[10, 0, 0]);
        Assert.False(world.Settings.Character(crafter.Id).CrafterSync);
        Assert.True(world.Settings.Character(crafter.Id).GathererSync);
    }
}
