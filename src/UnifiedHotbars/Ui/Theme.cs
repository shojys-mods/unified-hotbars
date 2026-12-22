using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using UnifiedHotbars.Core.Settings;

namespace UnifiedHotbars.Ui;

internal static class Theme
{
    public static readonly Vector4 Window = Rgb(0x15171E);
    public static readonly Vector4 Sidebar = Rgb(0x101218);
    public static readonly Vector4 Card = Rgb(0x1D2029);
    public static readonly Vector4 CardHover = Rgb(0x252935);
    public static readonly Vector4 Control = Rgb(0x2B303D);
    public static readonly Vector4 ControlHover = Rgb(0x363C4C);
    public static readonly Vector4 Border = Rgb(0x2C313F);
    public static readonly Vector4 Text = Rgb(0xE8EAF0);
    public static readonly Vector4 Muted = Rgb(0x979EB0);
    public static readonly Vector4 OnAccent = Rgb(0x17140C);

    public static readonly Vector4 Gold = Rgb(0xE3B962);
    public static readonly Vector4 Green = Rgb(0x6FCB93);
    public static readonly Vector4 Blue = Rgb(0x74ADF0);
    public static readonly Vector4 Red = Rgb(0xEC7F7F);

    /// <summary>Follows the player's font size, so everything grows together.</summary>
    public static float Scale => ImGui.GetFontSize() / 17f;

    public static Vector4 ColourOf(SyncMode mode) => mode switch
    {
        SyncMode.Auto => Green,
        SyncMode.PushPull => Blue,
        SyncMode.Off => Muted,
        _ => Gold,
    };

    public static uint Pack(Vector4 colour, float alpha = 1f) => ImGui.GetColorU32(colour with { W = colour.W * alpha });

    public static IDisposable Push()
    {
        var s = Scale;
        var colours = ImRaii.PushColor(ImGuiCol.WindowBg, Window)
            .Push(ImGuiCol.ChildBg, Vector4.Zero)
            .Push(ImGuiCol.PopupBg, Card)
            .Push(ImGuiCol.Border, Border)
            .Push(ImGuiCol.Text, Text)
            .Push(ImGuiCol.TextDisabled, Muted)
            .Push(ImGuiCol.TitleBg, Sidebar)
            .Push(ImGuiCol.TitleBgActive, Sidebar)
            .Push(ImGuiCol.TitleBgCollapsed, Sidebar)
            .Push(ImGuiCol.FrameBg, Control)
            .Push(ImGuiCol.FrameBgHovered, ControlHover)
            .Push(ImGuiCol.FrameBgActive, ControlHover)
            .Push(ImGuiCol.Button, Control)
            .Push(ImGuiCol.ButtonHovered, ControlHover)
            .Push(ImGuiCol.ButtonActive, Border)
            .Push(ImGuiCol.Header, Control)
            .Push(ImGuiCol.HeaderHovered, ControlHover)
            .Push(ImGuiCol.HeaderActive, ControlHover)
            .Push(ImGuiCol.ScrollbarBg, Vector4.Zero)
            .Push(ImGuiCol.ScrollbarGrab, Control)
            .Push(ImGuiCol.ScrollbarGrabHovered, ControlHover)
            .Push(ImGuiCol.ScrollbarGrabActive, ControlHover);
        var styles = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Vector2.Zero)
            .Push(ImGuiStyleVar.WindowRounding, 8 * s)
            .Push(ImGuiStyleVar.WindowBorderSize, 1f)
            .Push(ImGuiStyleVar.ChildRounding, 0f)
            .Push(ImGuiStyleVar.PopupRounding, 6 * s)
            .Push(ImGuiStyleVar.FrameRounding, 6 * s)
            .Push(ImGuiStyleVar.FramePadding, new Vector2(10, 6) * s)
            .Push(ImGuiStyleVar.ItemSpacing, new Vector2(8, 8) * s)
            .Push(ImGuiStyleVar.ScrollbarSize, 10 * s)
            .Push(ImGuiStyleVar.ScrollbarRounding, 6 * s);
        return new Both(colours, styles);
    }

    /// <summary>
    /// Fills the join under the title bar. Call first when drawing a window. ImGui softens the edges of the
    /// title bar and the body, so when they meet part way through a pixel the game shows through both.
    /// </summary>
    public static void SealTitleBar()
    {
        var draw = ImGui.GetWindowDrawList();
        var start = ImGui.GetWindowPos();
        var join = start.Y + ImGui.GetFrameHeight();
        var min = new Vector2(start.X + 1, MathF.Floor(join) - 1);
        var max = new Vector2(start.X + ImGui.GetWindowWidth() - 1, MathF.Ceiling(join));
        draw.PushClipRect(min, max, false);
        draw.AddRectFilled(min, max, Pack(Sidebar));
        draw.PopClipRect();
    }

    private static Vector4 Rgb(uint hex) => new((hex >> 16 & 0xFF) / 255f, (hex >> 8 & 0xFF) / 255f, (hex & 0xFF) / 255f, 1f);

    private sealed class Both(IDisposable first, IDisposable second) : IDisposable
    {
        public void Dispose()
        {
            second.Dispose();
            first.Dispose();
        }
    }
}
