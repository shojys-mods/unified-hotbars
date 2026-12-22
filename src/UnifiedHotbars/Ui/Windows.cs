using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using UnifiedHotbars.Core.Sync;

namespace UnifiedHotbars.Ui;

internal sealed class MainWindow : Window
{
    private readonly MainView view;
    private IDisposable? theme;

    public MainWindow(IUiHost host) : base("Unified Hotbars###UnifiedHotbarsMain", ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        view = new MainView(host);
        Size = new Vector2(920, 640);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(880, 480), MaximumSize = new Vector2(1600, 1400) };
    }

    public override void PreDraw() => theme = Theme.Push();

    public override void PostDraw() => theme?.Dispose();

    public override void Draw()
    {
        Theme.SealTitleBar();
        view.Draw();
    }
}

/// <summary>Asks a question on its own when the main window is closed, for example at login.</summary>
internal sealed class QuestionWindow : Window
{
    private readonly IUiHost host;
    private readonly MainWindow main;
    private readonly Widgets ui;
    private readonly QuestionPanel panel;
    private (ulong, SyncQuestion) dismissed;
    private IDisposable? theme;

    public QuestionWindow(IUiHost host, MainWindow main) : base(
        "Unified Hotbars###UnifiedHotbarsQuestion",
        ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings)
    {
        this.host = host;
        this.main = main;
        ui = new Widgets(host);
        panel = new QuestionPanel(host, ui);
        ShowCloseButton = false;
        RespectCloseHotkey = false;
        IsOpen = true;
    }

    private (ulong, SyncQuestion) Asked => (host.Engine.ContentId, host.Engine.Question);

    public override bool DrawConditions() => panel.HasQuestion && !main.IsOpen && dismissed != Asked;

    public override void PreDraw()
    {
        theme = Theme.Push();
        ImGui.SetNextWindowPos(ImGui.GetMainViewport().GetCenter(), ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));
    }

    public override void PostDraw() => theme?.Dispose();

    public override void Draw()
    {
        Theme.SealTitleBar();
        var scale = Theme.Scale;
        var asked = Asked;
        ImGui.SetCursorPos(ImGui.GetCursorPos() + (new Vector2(18, 16) * scale));
        ImGui.BeginGroup();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + (440 * scale));
        panel.Draw();
        ImGui.SameLine();
        if (ui.Button("later", "Not now", FontAwesomeIcon.Clock, tooltip: "The question stays in the main window: /uhb")) dismissed = asked;
        ImGui.PopTextWrapPos();
        ImGui.EndGroup();
        ImGui.SameLine();
        ImGui.Dummy(new Vector2(10, 16) * scale);
        ImGui.Dummy(new Vector2(476, 8) * scale);
    }
}
