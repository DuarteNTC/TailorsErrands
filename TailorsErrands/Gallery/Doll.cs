using System.Numerics;
using Dalamud.Bindings.ImGui;
using TailorsErrands.Looks;
using TailorsErrands.Pages;

namespace TailorsErrands.Gallery;

/// <summary>The player's character in a look, which the mouse can turn and move.</summary>
internal sealed class Doll(Easel easel, Figure figure)
{
    private const string Turn = "Drag to turn, right drag to move,", Zoom = "wheel to zoom, right click to reset";

    /// <param name="unfinished">The player is still changing the look.</param>
    /// <param name="cut">How much of the width of the picture is left out at each side.</param>
    public void Draw(Look look, float x, float y, float width, float height, bool unfinished = false, float cut = 0)
    {
        const float Rounding = 5;
        var ink = easel.Ink;
        easel.Box(x, y, width, height, Rounding, ink.Page);
        easel.Grip("character", x, y, width, height);
        if (figure.Draw(look, Easel.Round(easel.At(x, y)), Easel.Round(easel.At(x + width, y + height)), unfinished, cut))
        {
            // Not in the way once the player takes a closer look.
            if (ImGui.IsItemHovered() && !ImGui.IsItemActive() && figure.ShowsWhole)
            {
                var dark = Easel.Colour(new Vector4(0, 0, 0, 0.82f));
                ImGui.GetWindowDrawList().AddRectFilledMultiColor(easel.At(x, y + height - 86), Easel.Round(easel.At(x + width, y + height)), 0, 0, dark, dark);
                easel.Centred(Turn, Font.Text13, Vector4.One, x + (width / 2), y + height - 38);
                easel.Centred(Zoom, Font.Text13, Vector4.One, x + (width / 2), y + height - 20);
            }

            easel.Trim(x, y, width, height, Rounding, ink.Pane);
            return;
        }

        var middle = x + (width / 2);
        easel.Thing(Thing.Form, middle, y + (height * 0.42f), 1.25f, ink.Field, ink.Field, ink.Page, 0);
        easel.Paragraph(figure.Words, Font.Text14, ink.Text3, x + 16, y + (height * 0.42f) + 104, x + width - 16, true);
    }
}
