using System.Numerics;
using TailorsErrands.Pages;

namespace TailorsErrands.Windows;

/// <summary>All dyes of the game, next to each other by shade.</summary>
public sealed class DyePicker(Stage stage, DyeBox dyes)
{
    private const float Left = GarmentPicker.Left;

    /// <returns>The dye the player clicked, 0 for none, or null.</returns>
    public uint? Draw(uint current)
    {
        const int Columns = 20;
        const float Side = 34, Step = 41.3f, Row = 41;
        uint? clicked = null;
        var x = GarmentPicker.Middle;
        if (stage.SmallButton("No dye", current == 0, ref x, 344))
            clicked = 0;
        var shown = current == 0 ? null : dyes.Find(current);
        var y = GarmentPicker.Top + 4;
        foreach (var shade in dyes.Shades)
        {
            for (var i = 0; i < shade.Count; i++)
            {
                var (dye, left, top) = (shade[i], Left + 2 + (i % Columns * Step), y + (i / Columns * Row));
                var (here, hovered, _) = stage.Area($"dye {dye.Id}", left - 2, top - 2, Side + 4, Side + 4);
                stage.Box(left, top, Side, Side, 6, dye.Colour);
                if (dye.Metallic)
                    stage.Gloss(left, top, Side, Side);
                if (dye.Id == current)
                    stage.Frame(left, top, Side, Side, 6);
                if (hovered)
                {
                    stage.Glow(new Vector2(left, top), new Vector2(left + Side, top + Side), 6);
                    shown = dye;
                }

                if (here)
                    clicked = dye.Id;
            }

            y += ((shade.Count + Columns - 1) / Columns * Row) + 5;
        }

        // The one under the mouse, or the one that is on the piece.
        if (shown != null)
        {
            var room = GarmentPicker.Right - x - 12;
            stage.Write(stage.Fit(shown.Name, Style.Status, room), Style.Status, Ink.Dark, x + 12, 339);
            stage.Write(stage.Fit(shown.Items, Style.Detail, room), Style.Detail, Ink.Soft, x + 12, 363);
        }

        return clicked;
    }
}
