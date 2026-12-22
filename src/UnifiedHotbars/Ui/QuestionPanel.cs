using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using UnifiedHotbars.Core.Model;
using UnifiedHotbars.Core.State;
using UnifiedHotbars.Core.Sync;

namespace UnifiedHotbars.Ui;

/// <summary>Shows whatever the sync engine needs the player to decide.</summary>
internal sealed class QuestionPanel(IUiHost host, Widgets ui)
{
    public bool HasQuestion => host.Engine.Question != SyncQuestion.None;

    public void Draw()
    {
        switch (host.Engine.Question)
        {
            case SyncQuestion.CreateState:
                CreateState();
                break;
            case SyncQuestion.ChooseSide:
                ChooseSide();
                break;
            case SyncQuestion.MatchShareFlags:
                MatchShareFlags();
                break;
        }
    }

    private void CreateState()
    {
        var state = host.Engine.Store.Load();
        ui.Heading(state.Status == StateStatus.Invalid ? "The shared hotbars file cannot be read" : "There are no shared hotbars yet");
        ImGui.TextWrapped(state.Status == StateStatus.Invalid
            ? $"{state.Error} Automatic sync is paused. You can replace the file with this character's hotbars. A copy of the old file is kept."
            : "Automatic sync needs a starting point. Copy this character's hotbars to the shared state? Your other characters will receive them when they log in.");
        if (ui.Button("create", "Copy this character", FontAwesomeIcon.CloudUploadAlt, true)) host.Engine.CreateState();
    }

    private void ChooseSide()
    {
        ui.Heading("This character differs from the shared state");
        ImGui.TextWrapped("Some hotbars that now sync automatically do not match. Which version should be kept? Nothing is synchronised for them until you choose.");
        if (ui.Button("shared", "Use the shared state", FontAwesomeIcon.CloudDownloadAlt, true)) host.Engine.ChooseSide(true);
        ImGui.SameLine();
        if (ui.Button("mine", "Use this character", FontAwesomeIcon.CloudUploadAlt)) host.Engine.ChooseSide(false);
    }

    private void MatchShareFlags()
    {
        ui.Heading("Different hotbars are set to shared");
        ImGui.TextWrapped("The contents are already in sync, but this character shows a different mix of shared and job hotbars.");
        if (host.Engine.StateShareFlags is { } flags) ui.MutedText($"Shared elsewhere: {Describe(flags)}.");
        if (ui.Button("match", "Match the shared state", FontAwesomeIcon.Check, true)) host.Engine.MatchShareFlags(true);
        ImGui.SameLine();
        if (!ui.Button("keep", "Keep as it is")) return;
        host.Engine.MatchShareFlags(false);
        host.Save();
    }

    private static string Describe(uint flags)
    {
        static string List(uint bits) => string.Join(", ", Enumerable.Range(0, HotbarLayout.NormalBars).Where(i => (bits & (1u << i)) != 0).Select(i => i + 1));
        var normal = List(flags & ((1u << HotbarLayout.NormalBars) - 1));
        var cross = List(flags >> HotbarLayout.NormalBars);
        return $"hotbars {(normal.Length > 0 ? normal : "none")}; cross hotbars {(cross.Length > 0 ? cross : "none")}";
    }
}
