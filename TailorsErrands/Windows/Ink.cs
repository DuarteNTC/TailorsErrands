using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using TailorsErrands.Pages;

namespace TailorsErrands.Windows;

/// <summary>The colours of the design.</summary>
internal static class Ink
{
    public static readonly Vector4 Dark = Rgb(53, 26, 20);
    public static readonly Vector4 Link = Rgb(82, 43, 33);
    public static readonly Vector4 Search = Rgb(102, 64, 50);
    public static readonly Vector4 Soft = Rgb(115, 77, 63);
    public static readonly Vector4 Good = Rgb(66, 98, 36);
    public static readonly Vector4 Warning = Rgb(150, 66, 18);

    /// <summary>For words on purple.</summary>
    public static readonly Vector4 Thread = Rgb(253, 236, 214);

    /// <summary>Around what is chosen, the purple of the buttons.</summary>
    public static readonly Vector4 Chosen = Rgb(112, 62, 176);

    /// <summary>The colours of the marks for what the player has.</summary>
    public static readonly Vector4 Ready = Rgb(96, 150, 62), Elsewhere = Rgb(214, 156, 66);

    private static readonly (ImGuiCol What, Vector4 Colour)[] Colours =
    [
        (ImGuiCol.Text, Dark),
        (ImGuiCol.TextDisabled, Soft),
        (ImGuiCol.TextSelectedBg, Rgb(110, 66, 160) with { W = 0.35f }),
        (ImGuiCol.PopupBg, Rgb(247, 217, 184)),
        (ImGuiCol.Border, Rgb(134, 84, 58)),
        (ImGuiCol.BorderShadow, Vector4.Zero),
        (ImGuiCol.ChildBg, Vector4.Zero),
        (ImGuiCol.Header, Rgb(226, 180, 142)),
        (ImGuiCol.HeaderHovered, Rgb(226, 180, 142)),
        (ImGuiCol.HeaderActive, Rgb(212, 160, 120)),
        (ImGuiCol.CheckMark, Rgb(92, 48, 140)),
        (ImGuiCol.ScrollbarBg, Rgb(134, 84, 58) with { W = 0.12f }),
        (ImGuiCol.ScrollbarGrab, Rgb(134, 84, 58) with { W = 0.65f }),
        (ImGuiCol.ScrollbarGrabHovered, Rgb(134, 84, 58)),
        (ImGuiCol.ScrollbarGrabActive, Rgb(110, 62, 40)),
    ];

    /// <summary>For what ImGui draws by itself: menus, tooltips, scrollbars. Take it back with <see cref="Pop"/>.</summary>
    public static void Push(float scale)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, 8 * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.PopupBorderSize, MathF.Max(1, 1.6f * scale));
        ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarSize, 11 * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarRounding, 6 * scale);
        foreach (var (what, colour) in Colours)
            ImGui.PushStyleColor(what, colour);
    }

    public static void Pop()
    {
        ImGui.PopStyleColor(Colours.Length);
        ImGui.PopStyleVar(6);
    }

    public static Vector4 Of(Tone tone) => tone switch
    {
        Tone.Good => Good,
        Tone.Soft => Soft,
        Tone.Warning => Warning,
        _ => Dark,
    };

    /// <param name="rgb">0xRRGGBB, the way the sheet Stain has it.</param>
    public static Vector4 Of(uint rgb) => Rgb((int)(rgb >> 16) & 255, (int)(rgb >> 8) & 255, (int)rgb & 255);

    private static Vector4 Rgb(int red, int green, int blue) => new(red / 255f, green / 255f, blue / 255f, 1);
}
