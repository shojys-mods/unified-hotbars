using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace UnifiedHotbars.Ui;

/// <summary>The plugin's own controls, drawn by hand so that they share one look.</summary>
internal sealed class Widgets(IUiHost host)
{
    private static float S => Theme.Scale;

    /// <summary>A rounded panel as wide as the space available and as tall as its content.</summary>
    public void Card(Action content, Vector4? edge = null)
    {
        var padding = new Vector2(16, 14) * S;
        var draw = ImGui.GetWindowDrawList();
        var start = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;

        // The background needs the height of the content, so it is drawn second on a layer underneath.
        draw.ChannelsSplit(2);
        draw.ChannelsSetCurrent(1);
        ImGui.SetCursorScreenPos(start + padding);
        using (ImRaii.Group())
        {
            rightEdge.Push(start.X + width - padding.X);
            using (ImRaii.TextWrapPos(ImGui.GetCursorPosX() + width - (padding.X * 2))) content();
            rightEdge.Pop();
        }

        var end = new Vector2(start.X + width, ImGui.GetItemRectMax().Y + padding.Y);
        draw.ChannelsSetCurrent(0);
        draw.AddRectFilled(start, end, Theme.Pack(Theme.Card), 8 * S);
        draw.AddRect(start, end, Theme.Pack(edge ?? Theme.Border, edge is null ? 1f : 0.55f), 8 * S);
        draw.ChannelsMerge();
        ImGui.SetCursorScreenPos(start);
        ImGui.Dummy(new Vector2(width, end.Y - start.Y + (4 * S)));
    }

    private readonly Stack<float> rightEdge = new();

    /// <summary>Moves to where an item of this width ends at the right side of the current card.</summary>
    public void AlignRight(float width)
    {
        ImGui.SameLine();
        ImGui.SetCursorScreenPos(ImGui.GetCursorScreenPos() with { X = rightEdge.Peek() - width });
    }

    public void PageTitle(string title, string subtitle)
    {
        ImGui.SetWindowFontScale(1.35f);
        ImGui.TextUnformatted(title);
        ImGui.SetWindowFontScale(1f);
        MutedText(subtitle);
        ImGui.Dummy(new Vector2(0, 2 * S));
    }

    public void Heading(string text) => ImGui.TextColored(Theme.Gold, text);

    public void MutedText(string text)
    {
        using var colour = ImRaii.PushColor(ImGuiCol.Text, Theme.Muted);
        ImGui.TextWrapped(text);
    }

    public Vector2 IconSize(FontAwesomeIcon icon)
    {
        using var font = ImRaii.PushFont(host.IconFont);
        return ImGui.CalcTextSize(icon.ToIconString());
    }

    public void DrawIcon(ImDrawListPtr draw, FontAwesomeIcon icon, Vector2 centre, Vector4 colour)
    {
        using var font = ImRaii.PushFont(host.IconFont);
        var text = icon.ToIconString();
        draw.AddText(centre - (ImGui.CalcTextSize(text) / 2), Theme.Pack(colour), text);
    }

    public float ButtonWidth(string label, FontAwesomeIcon icon = FontAwesomeIcon.None) =>
        ImGui.CalcTextSize(label).X + (28 * S) + (icon == FontAwesomeIcon.None ? 0 : 24 * S);

    /// <param name="primary">Filled with the accent colour, for the main action of a card.</param>
    public bool Button(string id, string label, FontAwesomeIcon icon = FontAwesomeIcon.None, bool primary = false, bool enabled = true, string? tooltip = null)
    {
        var size = new Vector2(ButtonWidth(label, icon), 32 * S);
        var (clicked, hovered, start) = Hit(id, size, enabled);
        var draw = ImGui.GetWindowDrawList();
        var alpha = enabled ? 1f : 0.4f;
        var fill = primary ? hovered ? Vector4.Lerp(Theme.Gold, Vector4.One, 0.2f) : Theme.Gold : hovered ? Theme.ControlHover : Theme.Control;
        var ink = (primary ? Theme.OnAccent : Theme.Text) with { W = alpha };
        draw.AddRectFilled(start, start + size, Theme.Pack(fill, alpha), 6 * S);
        var textX = start.X + (14 * S);
        if (icon != FontAwesomeIcon.None)
        {
            DrawIcon(draw, icon, new Vector2(textX + (8 * S), start.Y + (size.Y / 2)), ink);
            textX += 24 * S;
        }

        draw.AddText(new Vector2(textX, start.Y + ((size.Y - ImGui.GetTextLineHeight()) / 2)), Theme.Pack(ink), label);
        Tooltip(tooltip);
        return clicked;
    }

    public bool IconButton(string id, FontAwesomeIcon icon, string tooltip, bool enabled = true)
    {
        var size = new Vector2(28, 28) * S;
        var (clicked, hovered, start) = Hit(id, size, enabled);
        var draw = ImGui.GetWindowDrawList();
        if (hovered) draw.AddRectFilled(start, start + size, Theme.Pack(Theme.ControlHover), 6 * S);
        DrawIcon(draw, icon, start + (size / 2), (hovered ? Theme.Text : Theme.Muted) with { W = enabled ? 1f : 0.35f });
        Tooltip(tooltip);
        return clicked;
    }

    /// <summary>A button that asks once more before it acts.</summary>
    public bool ConfirmButton(string id, string label, FontAwesomeIcon icon, string question, string confirm, bool enabled = true, string? tooltip = null)
    {
        using var scope = ImRaii.PushId(id);
        if (Button("open", label, icon, enabled: enabled, tooltip: tooltip)) ImGui.OpenPopup("confirm");
        var yes = false;
        Popup("confirm", () =>
        {
            using (ImRaii.TextWrapPos(300 * S)) ImGui.TextWrapped(question);
            yes = Button("yes", confirm, primary: true);
            ImGui.SameLine();
            if (Button("no", "Cancel") || yes) ImGui.CloseCurrentPopup();
        });
        return yes;
    }

    /// <summary>A small window for a decision. Darker than the page and edged in gold, so it stands apart from it.</summary>
    public void Popup(string id, Action content)
    {
        var colours = ImRaii.PushColor(ImGuiCol.PopupBg, Theme.Sidebar).Push(ImGuiCol.Border, Theme.Gold with { W = 0.7f });
        var styles = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(16, 14) * S)
            .Push(ImGuiStyleVar.PopupRounding, 8 * S)
            .Push(ImGuiStyleVar.PopupBorderSize, MathF.Max(1f, MathF.Round(1.5f * S)));
        using var popup = ImRaii.Popup(id);

        // Only the popup itself takes this look, not the tooltips shown from inside it.
        styles.Dispose();
        colours.Dispose();
        if (popup) content();
    }

    /// <summary>A quiet full-width row that shows or hides the rest of a list.</summary>
    public bool ShowMore(string id, int hidden, bool expanded)
    {
        var label = expanded ? "Show less" : $"Show {hidden} more";
        var size = new Vector2(rightEdge.Peek() - ImGui.GetCursorScreenPos().X, 30 * S);
        var (clicked, hovered, start) = Hit(id, size, true);
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(start, start + size, Theme.Pack(hovered ? Theme.Control : Theme.Sidebar), 6 * S);
        var ink = hovered ? Theme.Text : Theme.Muted;
        var text = ImGui.CalcTextSize(label);
        var x = start.X + ((size.X - text.X - (22 * S)) / 2);
        DrawIcon(draw, expanded ? FontAwesomeIcon.ChevronUp : FontAwesomeIcon.ChevronDown, new Vector2(x + (7 * S), start.Y + (size.Y / 2)), ink);
        draw.AddText(new Vector2(x + (22 * S), start.Y + ((size.Y - text.Y) / 2)), Theme.Pack(ink), label);
        return clicked;
    }

    public const float ToggleWidth = 40;

    /// <summary>A labelled switch. Clicking the label works too.</summary>
    public bool Toggle(string id, string label, bool value, string? description = null, bool enabled = true)
    {
        var track = new Vector2(ToggleWidth, 22) * S;
        var labelSize = ImGui.CalcTextSize(label);
        var size = new Vector2(track.X + (label.Length > 0 ? (10 * S) + labelSize.X : 0), Math.Max(track.Y, labelSize.Y));
        var (clicked, hovered, start) = Hit(id, size, enabled);
        var draw = ImGui.GetWindowDrawList();
        var alpha = enabled ? 1f : 0.4f;
        var fill = value ? Theme.Green : hovered ? Theme.ControlHover : Theme.Control;
        draw.AddRectFilled(start, start + track, Theme.Pack(fill, alpha), track.Y / 2);
        var radius = (track.Y / 2) - (3 * S);
        var knob = new Vector2(start.X + (value ? track.X - (track.Y / 2) : track.Y / 2), start.Y + (track.Y / 2));
        draw.AddCircleFilled(knob, radius, Theme.Pack(value ? Theme.OnAccent : Theme.Text, alpha), 24);
        draw.AddText(new Vector2(start.X + track.X + (10 * S), start.Y + ((track.Y - labelSize.Y) / 2)), Theme.Pack(Theme.Text, alpha), label);
        if (description is not null) MutedText(description);
        return clicked;
    }

    public float SegmentsWidth(IReadOnlyList<string> labels) => labels.Sum(l => ImGui.CalcTextSize(l).X + (22 * S)) + (4 * S);

    /// <summary>One choice out of a few, side by side. Returns the choice that was clicked, or -1.</summary>
    /// <param name="selected">The current choice, or -1 for none.</param>
    public int Segments(string id, IReadOnlyList<string> labels, int selected, Func<int, Vector4> colour)
    {
        using var scope = ImRaii.PushId(id);
        var inset = 2 * S;
        var start = ImGui.GetCursorScreenPos();
        var size = new Vector2(SegmentsWidth(labels), 28 * S);
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(start, start + size, Theme.Pack(Theme.Sidebar), 6 * S);
        var result = -1;
        var x = start.X + inset;
        for (var i = 0; i < labels.Count; i++)
        {
            var text = ImGui.CalcTextSize(labels[i]);
            var part = new Vector2(text.X + (22 * S), size.Y - (inset * 2));
            ImGui.SetCursorScreenPos(new Vector2(x, start.Y + inset));
            if (ImGui.InvisibleButton($"s{i}", part)) result = i;
            var hovered = Hand();
            var min = new Vector2(x, start.Y + inset);
            if (i == selected) draw.AddRectFilled(min, min + part, Theme.Pack(colour(i), 0.2f), 5 * S);
            else if (hovered) draw.AddRectFilled(min, min + part, Theme.Pack(Theme.Control), 5 * S);
            var ink = i == selected ? Vector4.Lerp(colour(i), Vector4.One, 0.15f) : hovered ? Theme.Text : Theme.Muted;
            draw.AddText(min + ((part - text) / 2), Theme.Pack(ink), labels[i]);
            x += part.X;
        }

        ImGui.SetCursorScreenPos(start);
        ImGui.Dummy(size);
        return result;
    }

    /// <summary>A small square that is either on or off.</summary>
    public bool Chip(string id, string label, bool on, string tooltip)
    {
        var size = new Vector2(38, 34) * S;
        var (clicked, hovered, start) = Hit(id, size, true);
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(start, start + size, on ? Theme.Pack(Theme.Gold, hovered ? 0.32f : 0.2f) : Theme.Pack(hovered ? Theme.Control : Theme.Sidebar), 6 * S);
        draw.AddRect(start, start + size, Theme.Pack(on ? Theme.Gold : Theme.Border, on ? 0.8f : 1f), 6 * S);
        var text = ImGui.CalcTextSize(label);
        draw.AddText(start + ((size - text) / 2), Theme.Pack(on ? Theme.Gold : Theme.Muted), label);
        Tooltip(tooltip);
        return clicked;
    }

    /// <summary>A job's icon in a square that is either on or off.</summary>
    public bool JobChip(uint job, bool on, string tooltip, bool enabled = true)
    {
        var size = new Vector2(38, 38) * S;
        var (clicked, hovered, start) = Hit($"job{job}", size, enabled);
        var draw = ImGui.GetWindowDrawList();
        var alpha = enabled ? 1f : 0.4f;
        draw.AddRectFilled(start, start + size, on ? Theme.Pack(Theme.Gold, hovered ? 0.32f : 0.2f) : Theme.Pack(hovered ? Theme.Control : Theme.Sidebar), 6 * S);
        draw.AddRect(start, start + size, Theme.Pack(on ? Theme.Gold : Theme.Border, on ? 0.8f * alpha : 1f), 6 * S);
        var inset = new Vector2(6, 6) * S;
        if (host.JobIcon(job) is { } icon)
            draw.AddImage(icon, start + inset, start + size - inset, Vector2.Zero, Vector2.One, Theme.Pack(Vector4.One, on ? alpha : enabled ? 0.65f : 0.25f));
        Tooltip(tooltip);
        return clicked;
    }

    public float PillWidth(string label) => ImGui.CalcTextSize(label).X + (18 * S);

    public void Pill(string label, Vector4 colour)
    {
        var text = ImGui.CalcTextSize(label);
        var size = new Vector2(PillWidth(label), text.Y + (6 * S));
        var start = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(start, start + size, Theme.Pack(colour, 0.16f), size.Y / 2);
        draw.AddText(start + ((size - text) / 2), Theme.Pack(colour), label);
        ImGui.Dummy(size);
    }

    /// <summary>A large card that is one of several choices.</summary>
    public bool ChoiceCard(string id, FontAwesomeIcon icon, string title, string text, Vector4 colour, bool selected, Vector2 size)
    {
        var (clicked, hovered, start) = Hit(id, size, true);
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(start, start + size, Theme.Pack(hovered ? Theme.CardHover : Theme.Card), 8 * S);
        if (selected) draw.AddRectFilled(start, start + size, Theme.Pack(colour, 0.08f), 8 * S);
        draw.AddRect(start, start + size, Theme.Pack(selected ? colour : Theme.Border), 8 * S, ImDrawFlags.None, selected ? 2f * S : 1f);

        var badge = start + (new Vector2(32, 34) * S);
        draw.AddCircleFilled(badge, 17 * S, Theme.Pack(colour, 0.16f), 32);
        DrawIcon(draw, icon, badge, colour);
        draw.AddText(new Vector2(badge.X + (28 * S), badge.Y - (ImGui.GetTextLineHeight() / 2)), Theme.Pack(Theme.Text), title);
        if (selected) DrawIcon(draw, FontAwesomeIcon.CheckCircle, new Vector2(start.X + size.X - (20 * S), badge.Y), colour);

        var textAt = start + (new Vector2(15, 64) * S);
        draw.AddText(ImGui.GetFont(), ImGui.GetFontSize(), textAt, Theme.Pack(Theme.Muted), text, size.X - (30 * S));
        return clicked;
    }

    public void Tooltip(string? text)
    {
        if (text is null || !ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) return;
        using var padding = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(10, 8) * S);
        using var tooltip = ImRaii.Tooltip();
        using var wrap = ImRaii.TextWrapPos(320 * S);
        ImGui.TextUnformatted(text);
    }

    private static (bool Clicked, bool Hovered, Vector2 Start) Hit(string id, Vector2 size, bool enabled)
    {
        var start = ImGui.GetCursorScreenPos();
        using var disabled = ImRaii.Disabled(!enabled);
        var clicked = ImGui.InvisibleButton(id, size);
        return (clicked, enabled && Hand(), start);
    }

    private static bool Hand()
    {
        if (!ImGui.IsItemHovered()) return false;
        ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        return true;
    }
}
