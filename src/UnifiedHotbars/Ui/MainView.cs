using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using UnifiedHotbars.Core.Model;
using UnifiedHotbars.Core.Settings;
using UnifiedHotbars.Core.State;
using UnifiedHotbars.Core.Sync;

namespace UnifiedHotbars.Ui;

internal enum Page
{
    Overview,
    Jobs,
    Bars,
    Characters,
    Data,
}

/// <summary>The content of the main window: navigation on the left, one page on the right.</summary>
internal sealed class MainView
{
    /// <summary>How many backups are listed before "show more".</summary>
    private const int BackupsShown = 4;

    private static readonly string[] ModeLabels = ["Default", "Auto", "Push/Pull", "Off"];
    private static readonly SyncMode[] Modes = [SyncMode.Inherit, SyncMode.Auto, SyncMode.PushPull, SyncMode.Off];

    private static readonly (Page Page, string Label, FontAwesomeIcon Icon)[] Navigation =
    [
        (Page.Overview, "Overview", FontAwesomeIcon.Home),
        (Page.Jobs, "Jobs", FontAwesomeIcon.Briefcase),
        (Page.Bars, "Hotbars", FontAwesomeIcon.Th),
        (Page.Characters, "Characters", FontAwesomeIcon.Users),
        (Page.Data, "Data & backups", FontAwesomeIcon.Database),
    ];

    private static readonly (JobRole Role, string Label)[] Roles =
    [
        (JobRole.Tank, "Tanks"), (JobRole.Healer, "Healers"), (JobRole.Melee, "Melee"), (JobRole.Ranged, "Physical ranged"),
        (JobRole.Caster, "Casters"), (JobRole.Gatherer, "Gatherers"), (JobRole.Crafter, "Crafters"), (JobRole.Class, "Base classes"),
    ];

    private readonly IUiHost host;
    private readonly Widgets ui;
    private readonly QuestionPanel question;
    private readonly Dictionary<uint, int?> differences = [];
    private int differencesRevision = -1;
    private readonly HashSet<uint> chosenCrafters = [];
    private uint sourceCrafter;
    private ulong? scope;
    private bool showAllBackups;

    public MainView(IUiHost host)
    {
        this.host = host;
        ui = new Widgets(host);
        question = new QuestionPanel(host, ui);
    }

    public Page Current { get; set; }

    private static float S => Theme.Scale;
    private SyncEngine Engine => host.Engine;
    private SyncSettings Settings => host.Settings;
    private bool LoggedIn => Engine.ContentId != 0;

    /// <summary>The rules being edited: everyone's, or those of one character that has its own.</summary>
    private RuleSet Rules => (scope is { } id ? Settings.Characters.GetValueOrDefault(id)?.OwnRules : null) ?? Settings.Rules;

    public void Draw()
    {
        using var spacing = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        var width = 196 * S;
        using (var sidebar = ImRaii.Child("sidebar", new Vector2(width, 0)))
        {
            if (sidebar) DrawSidebar(width);
        }

        ImGui.SameLine();
        using var padding = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(20, 18) * S);
        using var page = ImRaii.Child($"page{Current}", Vector2.Zero, false, ImGuiWindowFlags.AlwaysUseWindowPadding);
        if (!page) return;
        using var pageSpacing = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(8, 8) * S);
        if (question.HasQuestion) ui.Card(question.Draw, Theme.Gold);
        switch (Current)
        {
            case Page.Overview:
                DrawOverview();
                break;
            case Page.Jobs:
                DrawJobs();
                break;
            case Page.Bars:
                DrawBars();
                break;
            case Page.Characters:
                DrawCharacters();
                break;
            case Page.Data:
                DrawData();
                break;
        }
    }

    private void DrawSidebar(float width)
    {
        var draw = ImGui.GetWindowDrawList();
        var start = ImGui.GetWindowPos();
        var size = ImGui.GetWindowSize();
        draw.AddRectFilled(start, start + size, Theme.Pack(Theme.Sidebar), 8 * S, ImDrawFlags.RoundCornersBottomLeft);

        var logo = start + (new Vector2(14, 17) * S);
        if (host.PluginIcon is { } icon) draw.AddImage(icon, logo, logo + (new Vector2(40, 40) * S));
        draw.AddText(logo + (new Vector2(48, 2) * S), Theme.Pack(Theme.Text), "Unified Hotbars");
        draw.AddText(logo + (new Vector2(48, 20) * S), Theme.Pack(Theme.Muted), $"v{host.Version}");

        ImGui.SetCursorPosY(76 * S);
        foreach (var (target, label, glyph) in Navigation)
        {
            var item = new Vector2(width - (20 * S), 36 * S);
            ImGui.SetCursorPosX(10 * S);
            var at = ImGui.GetCursorScreenPos();
            if (ImGui.InvisibleButton(label, item)) Current = target;
            var hovered = ImGui.IsItemHovered();
            var selected = Current == target;
            if (hovered) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (selected || hovered) draw.AddRectFilled(at, at + item, Theme.Pack(selected ? Theme.Control : Theme.Card), 6 * S);
            if (selected) draw.AddRectFilled(at + (new Vector2(0, 9) * S), at + new Vector2(3 * S, item.Y - (9 * S)), Theme.Pack(Theme.Gold), 2 * S);
            var ink = selected ? Theme.Text : hovered ? Theme.Text : Theme.Muted;
            ui.DrawIcon(draw, glyph, at + (new Vector2(24, 18) * S), selected ? Theme.Gold : ink);
            draw.AddText(at + new Vector2(44 * S, (item.Y - ImGui.GetTextLineHeight()) / 2), Theme.Pack(ink), label);
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (4 * S));
        }

        // Who is logged in, and whether anything needs attention.
        var card = start + new Vector2(10 * S, size.Y - (66 * S));
        draw.AddRectFilled(card, card + new Vector2(width - (20 * S), 56 * S), Theme.Pack(Theme.Card), 8 * S);
        var (status, colour) = Status();
        var name = LoggedIn ? Settings.Character(Engine.ContentId).Name : "Not logged in";
        draw.PushClipRect(card, card + new Vector2(width - (28 * S), 56 * S), true);
        draw.AddText(card + (new Vector2(12, 9) * S), Theme.Pack(Theme.Text), name);
        draw.AddCircleFilled(card + (new Vector2(16, 38) * S), 4 * S, Theme.Pack(colour), 16);
        draw.AddText(card + (new Vector2(26, 29) * S), Theme.Pack(Theme.Muted), status);
        draw.PopClipRect();
    }

    private (string Text, Vector4 Colour) Status()
    {
        if (!LoggedIn) return ("Waiting", Theme.Muted);
        if (question.HasQuestion) return ("Needs your choice", Theme.Gold);
        if (Settings.Mode == OperatingMode.FullAuto) return ("Syncing", Theme.Green);
        if (Settings.Mode == OperatingMode.SemiAuto && Settings.Character(Engine.ContentId).AutoSync) return ("Syncing", Theme.Green);
        return ("Push/Pull", Theme.Blue);
    }

    private void DrawOverview()
    {
        ui.PageTitle("Overview", "How your hotbars move between characters.");

        var gap = 10 * S;
        var card = new Vector2((ImGui.GetContentRegionAvail().X - (gap * 2)) / 3, 138 * S);
        Mode(OperatingMode.FullAuto, FontAwesomeIcon.Bolt, "Full auto", "Every change is saved, and every character is updated when it logs in.", Theme.Green);
        ImGui.SameLine(0, gap);
        Mode(OperatingMode.SemiAuto, FontAwesomeIcon.UserCheck, "Semi-auto", "Only characters you choose sync automatically. The rest use push and pull.", Theme.Gold);
        ImGui.SameLine(0, gap);
        Mode(OperatingMode.PushPull, FontAwesomeIcon.HandPointer, "Push/Pull", "Nothing moves until you press a button.", Theme.Blue);
        ImGui.Dummy(new Vector2(0, 2 * S));

        void Mode(OperatingMode mode, FontAwesomeIcon icon, string title, string text, Vector4 colour)
        {
            if (!ui.ChoiceCard(title, icon, title, text, colour, Settings.Mode == mode, card)) return;
            Settings.Mode = mode;
            host.Save();
        }

        ui.Card(() =>
        {
            var snapshot = Engine.Store.Load();
            ui.Heading("Shared state");
            if (snapshot.State is { UpdatedAt: { } updated } state)
            {
                var latest = state.Groups.Values.MaxBy(g => g.UpdatedAt)!;
                ImGui.TextWrapped($"Last changed {Ago(updated)}{(latest.UpdatedBy.Length > 0 ? $" by {latest.UpdatedBy}" : "")}.");
            }
            else
            {
                ImGui.TextWrapped(snapshot.Status == StateStatus.Invalid ? $"The file cannot be used. {snapshot.Error}" : "Nothing has been saved yet.");
            }

            if (ui.Button("push", "Push this character", FontAwesomeIcon.CloudUploadAlt, true, LoggedIn, "Save this character's hotbars to the shared state. Jobs that are off are skipped.")) Engine.Push();
            ImGui.SameLine();
            if (ui.Button("pull", "Pull to this character", FontAwesomeIcon.CloudDownloadAlt, false, LoggedIn && snapshot.State is not null, "Replace this character's hotbars with the shared state. A backup is made first.")) Engine.Pull();
        });

        ui.Card(() =>
        {
            ui.Heading("Recent activity");
            var any = false;
            foreach (var entry in Engine.RecentActivity.Take(8))
            {
                any = true;
                ImGui.TextColored(Theme.Muted, entry.At.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture));
                ImGui.SameLine(0, 12 * S);
                using var colour = ImRaii.PushColor(ImGuiCol.Text, entry.IsProblem ? Theme.Red : Theme.Text);
                ImGui.TextWrapped(entry.Text);
            }

            if (!any) ui.MutedText("Nothing has happened since the plugin started.");
        });
    }

    private void DrawJobs()
    {
        ui.PageTitle("Jobs", "Choose how each job syncs. These choices override the mode on the overview.");
        DrawScope();

        ui.Card(() =>
        {
            ui.Heading("Everything else");
            ui.MutedText("Used by every job set to Default below. Here, Default means the mode on the overview.");
            if (ModePicker("default", Rules.DefaultMode) is { } mode) Change(() => Rules.DefaultMode = mode);
        });

        ui.Card(() =>
        {
            ui.Heading("Shared by all jobs");
            JobRow(RuleSet.SharedHotbars, "Shared hotbars", FontAwesomeIcon.Th);
            JobRow(RuleSet.SharedCrossHotbars, "Shared cross hotbars", FontAwesomeIcon.Gamepad);
        });

        foreach (var (role, label) in Roles)
        {
            var jobs = host.Jobs.Where(j => j.Role == role).ToList();
            if (jobs.Count == 0) continue;
            ui.Card(() =>
            {
                ui.Heading(label);
                ui.AlignRight(ui.SegmentsWidth(ModeLabels));
                var modes = jobs.Select(j => Rules.ModeOf(j.Id) is var m && Rules.JobModes.ContainsKey(j.Id) ? m : SyncMode.Inherit).Distinct().ToList();
                if (ModePicker(label, modes.Count == 1 ? modes[0] : null) is { } mode) Change(() => jobs.ForEach(j => SetMode(j.Id, mode)));
                ui.Tooltip("Sets the whole group.");
                foreach (var job in jobs) JobRow(job.Id, job.Name, null);
            });
        }
    }

    private void JobRow(uint target, string name, FontAwesomeIcon? icon)
    {
        using var id = ImRaii.PushId((int)target);
        var draw = ImGui.GetWindowDrawList();
        var start = ImGui.GetCursorScreenPos();
        var height = 30 * S;
        var picture = 26 * S;
        if (icon is { } glyph) ui.DrawIcon(draw, glyph, start + new Vector2(picture / 2, height / 2), Theme.Muted);
        else if (host.JobIcon(target) is { } texture) draw.AddImage(texture, start + new Vector2(0, (height - picture) / 2), start + new Vector2(picture, (height + picture) / 2));
        draw.AddText(start + new Vector2(picture + (10 * S), (height - ImGui.GetTextLineHeight()) / 2), Theme.Pack(Theme.Text), name);
        ImGui.Dummy(new Vector2(picture + (10 * S) + ImGui.CalcTextSize(name).X, height));

        var segments = ui.SegmentsWidth(ModeLabels);
        var button = 28 * S;
        var gap = 6 * S;
        var controls = segments + ((button + gap) * 2);

        // The status and buttons describe the logged-in character, under whichever rules it really follows.
        var active = LoggedIn && Settings.Resolve(Engine.ContentId, target) != SyncMode.Off;
        var (status, colour) = active ? Difference(target) : ("", Theme.Muted);
        if (status.Length > 0)
        {
            ui.AlignRight(controls + ui.PillWidth(status) + (10 * S));
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (3 * S));
            ui.Pill(status, colour);
        }

        ui.AlignRight(controls);
        ImGui.SetCursorScreenPos(ImGui.GetCursorScreenPos() with { Y = start.Y + S });
        if (ui.IconButton("push", FontAwesomeIcon.CloudUploadAlt, "Push from this character", active)) Engine.Push(target);
        ImGui.SameLine(0, gap);
        if (ui.IconButton("pull", FontAwesomeIcon.CloudDownloadAlt, "Pull to this character", active)) Engine.Pull(target);
        ImGui.SameLine(0, gap);
        var set = Rules.JobModes.TryGetValue(target, out var own) ? own : SyncMode.Inherit;
        if (ModePicker("mode", set) is { } mode) Change(() => SetMode(target, mode));
    }

    private (string Text, Vector4 Colour) Difference(uint target)
    {
        if (differencesRevision != Engine.Revision)
        {
            differences.Clear();
            differencesRevision = Engine.Revision;
        }

        if (!differences.TryGetValue(target, out var count)) differences[target] = count = Engine.Differences(target);
        return count switch
        {
            null => ("", Theme.Muted),
            0 => ("In sync", Theme.Green),
            1 => ("1 difference", Theme.Gold),
            _ => ($"{count} differences", Theme.Gold),
        };
    }

    /// <summary>"Default" is stored as no entry, so the job keeps following the default when that changes.</summary>
    private void SetMode(uint target, SyncMode mode)
    {
        if (mode == SyncMode.Inherit) Rules.JobModes.Remove(target);
        else Rules.JobModes[target] = mode;
    }

    private SyncMode? ModePicker(string id, SyncMode? current)
    {
        var clicked = ui.Segments(id, ModeLabels, current is { } mode ? Array.IndexOf(Modes, mode) : -1, i => Theme.ColourOf(Modes[i]));
        return clicked < 0 ? null : Modes[clicked];
    }

    private void DrawBars()
    {
        ui.PageTitle("Hotbars", "Pick which hotbars take part. Anything not highlighted is never touched.");
        DrawScope();
        BarCard("Job hotbars", "Each job's own version of a hotbar.", false, false);
        BarCard("Shared hotbars", "The version used by every job when a hotbar is set to shared.", true, false);
        BarCard("Job cross hotbars", "Each job's own cross hotbar sets.", false, true);
        BarCard("Shared cross hotbars", "The cross hotbar sets used by every job.", true, true);
        ui.Card(() =>
        {
            if (ui.Toggle("pvp", "Sync PvP hotbars", Rules.SyncPvP, "PvP hotbars follow the mode of their job.")) Change(() => Rules.SyncPvP = !Rules.SyncPvP);
        });
    }

    private void BarCard(string title, string text, bool shared, bool cross)
    {
        var first = cross ? HotbarLayout.NormalBars : 0;
        var count = cross ? HotbarLayout.CrossBars : HotbarLayout.NormalBars;
        var all = ((1u << count) - 1) << first;
        var mask = shared ? Rules.SharedBars : Rules.JobBars;
        void Set(uint value) => Change(() =>
        {
            if (shared) Rules.SharedBars = value;
            else Rules.JobBars = value;
        });

        using var id = ImRaii.PushId(title);
        ui.Card(() =>
        {
            ui.Heading(title);
            ui.AlignRight(ui.SegmentsWidth(["All", "None"]));
            var clicked = ui.Segments("all", ["All", "None"], (mask & all) == all ? 0 : (mask & all) == 0 ? 1 : -1, i => i == 0 ? Theme.Gold : Theme.Muted);
            if (clicked == 0) Set(mask | all);
            if (clicked == 1) Set(mask & ~all);
            ui.MutedText(text);
            for (var i = 0; i < count; i++)
            {
                if (i > 0) ImGui.SameLine(0, 6 * S);
                var bit = 1u << (first + i);
                var on = (mask & bit) != 0;
                if (ui.Chip($"bar{i}", (i + 1).ToString(CultureInfo.InvariantCulture), on, on ? "Included" : "Left alone")) Set(mask ^ bit);
            }
        });
    }

    /// <summary>Chooses between everyone's rules and those of a character with its own.</summary>
    private void DrawScope()
    {
        if (scope is { } chosen && Settings.Characters.GetValueOrDefault(chosen)?.OwnRules is null) scope = null;
        var own = Settings.Characters.Where(c => c.Value.OwnRules is not null).ToList();
        if (own.Count == 0) return;

        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Muted, "Editing rules for");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(260 * S);
        using var padding = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(8, 8) * S);
        using var combo = ImRaii.Combo("##scope", scope is { } id ? FullName(Settings.Characters[id]) : "Everyone");
        if (!combo) return;
        if (ImGui.Selectable("Everyone", scope is null)) scope = null;
        foreach (var (key, character) in own)
            if (ImGui.Selectable($"{FullName(character)}##{key}", scope == key)) scope = key;
    }

    private void DrawCharacters()
    {
        ui.PageTitle("Characters", "Characters appear here after they log in once with the plugin on.");
        if (Settings.Characters.Count == 0) ui.Card(() => ui.MutedText("No characters yet."));

        ulong? forget = null;
        foreach (var (id, character) in Settings.Characters.OrderByDescending(c => c.Key == Engine.ContentId).ThenBy(c => c.Value.Name).ToList())
        {
            using var scopeId = ImRaii.PushId(id.ToString(CultureInfo.InvariantCulture));
            var here = id == Engine.ContentId;
            ui.Card(() =>
            {
                ImGui.TextUnformatted(character.Name);
                ImGui.SameLine();
                ImGui.TextColored(Theme.Muted, character.World);
                if (here)
                {
                    ImGui.SameLine(0, 12 * S);
                    ui.Pill("Logged in", Theme.Green);
                }
                else
                {
                    ui.AlignRight(28 * S);
                    if (ui.IconButton("forget", FontAwesomeIcon.Times, "Remove from this list. Its hotbars are not changed.")) forget = id;
                }

                var semi = Settings.Mode == OperatingMode.SemiAuto;
                if (ui.Toggle("auto", "Sync automatically", character.AutoSync, semi ? null : "Only used in semi-auto mode.", semi))
                    Change(() => character.AutoSync = !character.AutoSync);
                DrawGathererSync(character, here);
                DrawCrafterSync(character, here);
                if (ui.Toggle("own", "Use its own rules", character.OwnRules is not null, "Gives this character separate job and hotbar choices, starting from a copy of everyone's."))
                {
                    Change(() => character.OwnRules = character.OwnRules is null ? Settings.Rules.Clone() : null);
                    if (character.OwnRules is not null) scope = id;
                }
            });
        }

        if (forget is { } gone) Change(() => Settings.Characters.Remove(gone));
    }

    private void DrawGathererSync(CharacterSettings character, bool here)
    {
        // Turning it on has to copy one job over the other straight away, which needs the character present.
        var possible = here || character.GathererSync;
        const string text = "Keeps Miner and Botanist the same, using each job's equivalent actions.";
        if (ui.Toggle("gatherer", "Gatherer sync", character.GathererSync, possible ? text : $"{text} Log in to this character to turn it on.", possible))
        {
            if (character.GathererSync) Change(() => character.GathererSync = false);
            else ImGui.OpenPopup("gatherers");
        }

        using var padding = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(14, 12) * S);
        using var popup = ImRaii.Popup("gatherers");
        if (!popup) return;
        using (ImRaii.TextWrapPos(330 * S)) ImGui.TextWrapped("Which job's hotbars should both start from? The other job's hotbars are replaced. A backup is made first.");
        Start("Miner", GathererActions.Miner);
        ImGui.SameLine();
        Start("Botanist", GathererActions.Botanist);

        void Start(string name, uint job)
        {
            if (!ui.Button(name, $"Keep {name}")) return;
            Change(() => Engine.EnableGathererSync(job));
            ImGui.CloseCurrentPopup();
        }
    }

    private void DrawCrafterSync(CharacterSettings character, bool here)
    {
        var on = character.CrafterSync;
        var possible = here || on;
        const string text = "Keeps your crafters the same, using each job's version of every skill. You choose which ones.";
        if (ui.Toggle("crafter", "Crafter sync", on, possible ? text : $"{text} Log in to this character to turn it on.", possible))
        {
            if (on) Change(() => character.CrafterSync = false);
            else OpenCrafters(character);
        }

        if (on)
        {
            var draw = ImGui.GetWindowDrawList();
            var picture = 24 * S;
            foreach (var job in CrafterActions.Jobs.Where(j => !character.CraftersLeftOut.Contains(j)))
            {
                var at = ImGui.GetCursorScreenPos() + new Vector2(0, 4 * S);
                if (host.JobIcon(job) is { } icon) draw.AddImage(icon, at, at + new Vector2(picture, picture));
                ImGui.Dummy(new Vector2(picture, 32 * S));
                ui.Tooltip(JobName(job));
                ImGui.SameLine(0, 4 * S);
            }

            ImGui.SameLine(0, 12 * S);
            if (ui.Button("change", "Change crafters", FontAwesomeIcon.PencilAlt, enabled: here, tooltip: here ? null : "Log in to this character to change them.")) OpenCrafters(character);
        }

        using var padding = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(14, 12) * S);
        using var popup = ImRaii.Popup("crafters");
        if (popup) DrawCrafterChoice();
    }

    private void OpenCrafters(CharacterSettings character)
    {
        chosenCrafters.Clear();
        chosenCrafters.UnionWith(CrafterActions.Jobs.Where(j => !character.CraftersLeftOut.Contains(j)));
        sourceCrafter = host.CurrentJob;
        ImGui.OpenPopup("crafters");
    }

    /// <summary>Which crafters take part is chosen before anything is replaced.</summary>
    private void DrawCrafterChoice()
    {
        using var wrap = ImRaii.TextWrapPos(364 * S);
        ui.Heading("Crafters to match");
        foreach (var job in CrafterActions.Jobs)
        {
            using var id = ImRaii.PushId("match");
            if (job > CrafterActions.FirstJob) ImGui.SameLine(0, 6 * S);
            var note = Engine.IsUnlocked(job) ? "" : ". Not unlocked yet, so it is filled in when it is.";
            if (!ui.JobChip(job, chosenCrafters.Contains(job), JobName(job) + note)) continue;
            if (!chosenCrafters.Remove(job)) chosenCrafters.Add(job);
        }

        bool CanStart(uint job) => chosenCrafters.Contains(job) && Engine.IsUnlocked(job);
        if (!CanStart(sourceCrafter)) sourceCrafter = CrafterActions.Jobs.FirstOrDefault(CanStart);
        ui.Heading("Start from");
        foreach (var job in CrafterActions.Jobs)
        {
            using var id = ImRaii.PushId("source");
            if (job > CrafterActions.FirstJob) ImGui.SameLine(0, 6 * S);
            if (ui.JobChip(job, job == sourceCrafter, JobName(job), CanStart(job))) sourceCrafter = job;
        }

        var ready = sourceCrafter != 0 && chosenCrafters.Count > 1;
        ui.MutedText(ready
            ? $"The other crafters' hotbars are replaced with {JobName(sourceCrafter)}'s. A backup is made first."
            : "Choose at least two crafters, including one you have unlocked.");
        if (ui.Button("apply", $"Match {chosenCrafters.Count} crafters", FontAwesomeIcon.Check, true, ready))
        {
            Change(() => Engine.EnableCrafterSync(sourceCrafter, chosenCrafters));
            ImGui.CloseCurrentPopup();
        }

        ImGui.SameLine();
        if (ui.Button("cancel", "Cancel")) ImGui.CloseCurrentPopup();
    }

    private string JobName(uint job) => host.Jobs.FirstOrDefault(j => j.Id == job)?.Name ?? "";

    private void DrawData()
    {
        ui.PageTitle("Data & backups", "Move your hotbars to another machine, or go back to an earlier version.");
        var hasState = Engine.Store.Load().State is not null;

        ui.Card(() =>
        {
            ui.Heading("Share");
            ui.MutedText("The exported file holds only hotbars. It does not include character names.");
            if (ui.Button("export", "Export", FontAwesomeIcon.FileExport, true, hasState)) host.Export();
            ImGui.SameLine();
            if (ui.Button("import", "Import", FontAwesomeIcon.FileImport, tooltip: "Replace the shared state. The current one is backed up.")) host.Import(false);
            ImGui.SameLine();
            if (ui.Button("apply", "Import and pull", FontAwesomeIcon.CloudDownloadAlt, false, LoggedIn, "Replace the shared state, then load it onto this character.")) host.Import(true);
            ui.MutedText("Shared macros are stored by the game on each machine, so slots that use them are only right where the same macros exist.");
        });

        ui.Card(() =>
        {
            if (ui.Toggle("notify", "Show notifications", host.ShowNotifications, "Tell me when hotbars are updated or something goes wrong.")) Change(() => host.ShowNotifications = !host.ShowNotifications);
            if (ui.Button("folder", "Open data folder", FontAwesomeIcon.FolderOpen)) host.OpenFolder();
        });

        ui.Card(DrawBackups);
    }

    private void DrawBackups()
    {
        var all = Engine.Backups.All;
        ui.Heading(all.Count == 0 ? "Backups" : $"Backups ({all.Count})");
        ui.MutedText($"Made before anything is replaced. Up to {BackupStore.Kept} are kept for the shared state, and up to {BackupStore.Kept} for each character.");
        if (all.Count == 0) ui.MutedText("No backups yet.");

        Backup? restore = null;
        foreach (var backup in showAllBackups ? all : all.Take(BackupsShown))
        {
            var name = backup.ContentId switch
            {
                null => "Shared state",
                { } id when Settings.Characters.TryGetValue(id, out var character) => FullName(character),
                _ => "Another character",
            };
            var possible = backup.ContentId is null || backup.ContentId == Engine.ContentId;
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Muted, backup.TakenAt.ToLocalTime().ToString("G", CultureInfo.CurrentCulture));
            ImGui.SameLine(190 * S);
            ImGui.TextUnformatted(name);
            ui.AlignRight(ui.ButtonWidth("Restore", FontAwesomeIcon.History));
            var effect = backup.ContentId is null
                ? "Replace the shared state with this backup? The current one is backed up first."
                : "Put these hotbars back on this character? Jobs that sync automatically will share them.";
            if (ui.ConfirmButton(backup.Path, "Restore", FontAwesomeIcon.History, effect, "Restore", possible, possible ? null : "Log in to this character to restore it."))
                restore = backup;
        }

        if (all.Count > BackupsShown && ui.ShowMore("more", all.Count - BackupsShown, showAllBackups)) showAllBackups = !showAllBackups;
        if (restore is not null) Change(() => Engine.Restore(restore));
    }

    private void Change(Action change)
    {
        change();
        differencesRevision = -1;
        host.Save();
    }

    private static string FullName(CharacterSettings c) => c.World.Length > 0 ? $"{c.Name} ({c.World})" : c.Name;

    private static string Ago(DateTimeOffset time) => (DateTimeOffset.UtcNow - time) switch
    {
        { TotalMinutes: < 1 } => "just now",
        { TotalMinutes: < 2 } => "1 minute ago",
        { TotalHours: < 1 } t => $"{(int)t.TotalMinutes} minutes ago",
        { TotalHours: < 2 } => "1 hour ago",
        { TotalDays: < 1 } t => $"{(int)t.TotalHours} hours ago",
        _ => $"on {time.ToLocalTime().ToString("d MMMM yyyy", CultureInfo.CurrentCulture)}",
    };
}
