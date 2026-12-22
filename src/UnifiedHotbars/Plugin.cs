using System.Diagnostics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Command;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiFileDialog;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using UnifiedHotbars.Core.Settings;
using UnifiedHotbars.Core.State;
using UnifiedHotbars.Core.Sync;
using UnifiedHotbars.Game;
using UnifiedHotbars.Ui;
using Action = System.Action;
using Activity = UnifiedHotbars.Core.Sync.Activity;

namespace UnifiedHotbars;

public sealed class Plugin : IDalamudPlugin, IUiHost
{
    private const string Command = "/uhb";
    private const string FileFilter = "Unified Hotbars{.json}";
    private const uint FirstJobIcon = 62100;

    private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(500);

    private readonly Configuration configuration;
    private readonly SyncEngine engine;
    private readonly FileDialogManager dialogs = new();
    private readonly WindowSystem windows = new("UnifiedHotbars");
    private readonly MainWindow mainWindow;
    private readonly IReadOnlyList<JobInfo> jobs;
    private TimeSpan sinceTick;
    private ulong namedCharacter;
    private bool broken;

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        pluginInterface.Create<Svc>();
        configuration = pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        jobs = FindJobs();

        var folder = pluginInterface.ConfigDirectory.FullName;
        engine = new SyncEngine(
            new GameHotbars(),
            configuration.Sync,
            new SharedStateStore(Path.Combine(folder, "shared-hotbars.json")),
            new BackupStore(Path.Combine(folder, "backups"), TimeProvider.System),
            TimeProvider.System);
        engine.ActivityAdded += OnActivity;

        mainWindow = new MainWindow(this);
        windows.AddWindow(mainWindow);
        windows.AddWindow(new QuestionWindow(this, mainWindow));

        pluginInterface.UiBuilder.Draw += Draw;
        pluginInterface.UiBuilder.OpenMainUi += mainWindow.Toggle;
        pluginInterface.UiBuilder.OpenConfigUi += mainWindow.Toggle;
        Svc.Framework.Update += OnUpdate;
        Svc.Commands.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = "Open Unified Hotbars. \"/uhb push\" saves this character's hotbars to the shared state, and \"/uhb pull\" loads them.",
        });
    }

    SyncEngine IUiHost.Engine => engine;
    SyncSettings IUiHost.Settings => configuration.Sync;
    string IUiHost.Version => typeof(Plugin).Assembly.GetName().Version?.ToString(3) ?? "";
    IReadOnlyList<JobInfo> IUiHost.Jobs => jobs;
    uint IUiHost.CurrentJob => Svc.PlayerState.ClassJob.RowId;
    ImFontPtr IUiHost.IconFont => UiBuilder.IconFont;

    bool IUiHost.ShowNotifications
    {
        get => configuration.ShowNotifications;
        set => configuration.ShowNotifications = value;
    }

    public void Dispose()
    {
        Svc.Commands.RemoveHandler(Command);
        Svc.Framework.Update -= OnUpdate;
        Svc.PluginInterface.UiBuilder.OpenConfigUi -= mainWindow.Toggle;
        Svc.PluginInterface.UiBuilder.OpenMainUi -= mainWindow.Toggle;
        Svc.PluginInterface.UiBuilder.Draw -= Draw;
        windows.RemoveAllWindows();
        engine.ActivityAdded -= OnActivity;
    }

    public void Save() => Svc.PluginInterface.SavePluginConfig(configuration);

    ImTextureID? IUiHost.PluginIcon =>
        Svc.Textures.GetFromManifestResource(typeof(Plugin).Assembly, "icon-small.png").GetWrapOrDefault()?.Handle;

    ImTextureID? IUiHost.JobIcon(uint jobId) =>
        Svc.Textures.GetFromGameIcon(new GameIconLookup(FirstJobIcon + jobId)).GetWrapOrDefault()?.Handle;

    void IUiHost.Export()
    {
        if (engine.Store.Load().State is not { } state) return;
        var text = StateSerializer.Write(state, false);
        dialogs.SaveFileDialog("Export hotbars", FileFilter, "unified-hotbars", ".json", (chosen, path) =>
        {
            if (chosen) Try("Hotbars exported.", () => File.WriteAllText(path, text));
        });
    }

    void IUiHost.Import(bool apply) => dialogs.OpenFileDialog("Import hotbars", FileFilter, (chosen, path) =>
    {
        if (chosen) Try(null, () => engine.Import(File.ReadAllText(path), apply));
    });

    void IUiHost.OpenFolder()
    {
        var folder = Svc.PluginInterface.ConfigDirectory;
        folder.Create();
        Process.Start(new ProcessStartInfo(folder.FullName) { UseShellExecute = true });
    }

    private static void Try(string? success, Action action)
    {
        try
        {
            action();
            if (success is not null) Notify(success, NotificationType.Success);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException)
        {
            Svc.Log.Warning(e, "File operation failed");
            Notify(e.Message, NotificationType.Error);
        }
    }

    private static void Notify(string text, NotificationType type) => Svc.Notifications.AddNotification(new Notification
    {
        Title = "Unified Hotbars",
        Content = text,
        Type = type,
        Minimized = false,
    });

    private static List<JobInfo> FindJobs() => Svc.Data.GetExcelSheet<ClassJob>()
        .Where(j => j.RowId > 0 && !j.Abbreviation.IsEmpty)
        .OrderBy(j => j.UIPriority)
        .Select(j => new JobInfo(j.RowId, Capitalise(j.Name.ExtractText()), RoleOf(j)))
        .ToList();

    private static JobRole RoleOf(ClassJob job)
    {
        const uint crafters = 33;
        const uint gatherers = 32;
        if (job.ClassJobCategory.RowId == crafters) return JobRole.Crafter;
        if (job.ClassJobCategory.RowId == gatherers) return JobRole.Gatherer;
        if (job.JobIndex == 0) return JobRole.Class;
        const uint magic = 31;
        return job.Role switch
        {
            1 => JobRole.Tank,
            2 => JobRole.Melee,
            4 => JobRole.Healer,
            _ => job.ClassJobCategory.RowId == magic ? JobRole.Caster : JobRole.Ranged,
        };
    }

    private static string Capitalise(string name) => System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name);

    private void Draw()
    {
        windows.Draw();
        dialogs.Draw();
    }

    private void OnUpdate(IFramework framework)
    {
        sinceTick += framework.UpdateDelta;
        if (sinceTick < TickInterval || broken) return;
        sinceTick = TimeSpan.Zero;
        try
        {
            engine.Tick();
            if (engine.ContentId != 0 && engine.ContentId != namedCharacter) RememberCharacter();
        }
        catch (Exception e)
        {
            // Carrying on after an unexpected error could damage hotbars, so stop until the plugin is reloaded.
            broken = true;
            Svc.Log.Error(e, "Hotbar sync stopped");
            Notify("Something went wrong, so syncing has stopped. See /xllog for details.", NotificationType.Error);
        }
    }

    /// <summary>Keeps names current, as characters can be renamed or moved to another world.</summary>
    private void RememberCharacter()
    {
        namedCharacter = engine.ContentId;
        var character = configuration.Sync.Character(namedCharacter);
        character.Name = Svc.PlayerState.CharacterName;
        character.World = Svc.PlayerState.HomeWorld.ValueNullable?.Name.ExtractText() ?? "";
        Save();
    }

    private void OnActivity(Activity activity)
    {
        if (activity.IsProblem) Svc.Log.Warning(activity.Text);
        else Svc.Log.Information(activity.Text);
        if (configuration.ShowNotifications && activity.Level != ActivityLevel.Quiet) Notify(activity.Text, activity.IsProblem ? NotificationType.Warning : NotificationType.Info);
    }

    private void OnCommand(string command, string arguments)
    {
        switch (arguments.Trim().ToLowerInvariant())
        {
            case "push":
                engine.Push();
                break;
            case "pull":
                engine.Pull();
                break;
            default:
                mainWindow.Toggle();
                break;
        }
    }
}
