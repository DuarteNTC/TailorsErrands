using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Lumina.Excel.Sheets;
using TailorsErrands.Plates;

namespace TailorsErrands.Windows;

/// <summary>All dyes of the game, next to each other by shade.</summary>
public sealed class DyePicker(Stage stage)
{
    private const float Left = GarmentPicker.Left;

    private readonly Lazy<List<List<Dye>>> shades = new(() => [.. Plugin.DataManager.GetExcelSheet<Stain>().Where(stain => stain.RowId != 0 && stain.Name.ByteLength > 0)
        .GroupBy(stain => stain.Shade).OrderBy(shade => shade.Key).Select(shade => shade.OrderBy(stain => stain.SubOrder).Select(Read).ToList())]);

    private readonly Dictionary<uint, Dye> known = [];

    /// <param name="Items">The dyes that make this colour.</param>
    private sealed record Dye(uint Id, string Name, Vector4 Colour, bool Metallic, string Items);

    public Vector4 ColourOf(uint dye) => this.Find(dye).Colour;

    public string NameOf(uint dye) => dye == 0 ? "Undyed" : this.Find(dye).Name;

    /// <returns>The dye the player clicked, 0 for none, or null.</returns>
    public uint? Draw(uint current)
    {
        const int Columns = 20;
        const float Side = 34, Step = 41.3f, Row = 41;
        uint? clicked = null;
        var x = GarmentPicker.Middle;
        if (stage.SmallButton("No dye", current == 0, ref x, 344))
            clicked = 0;
        var shown = current == 0 ? null : this.Find(current);
        var y = GarmentPicker.Top + 4;
        foreach (var shade in this.shades.Value)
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

    private static Dye Read(Stain stain) => new(stain.RowId, stain.Name.ToString().Trim(), Ink.Of(stain.Color), stain.IsMetallic,
        PlatePlan.DyesFor(stain) is [.., var item] ? Plugin.DataManager.GetExcelSheet<Item>().GetRowOrDefault(item)?.Name.ToString() ?? string.Empty : string.Empty);

    private Dye Find(uint id)
    {
        if (!this.known.TryGetValue(id, out var dye))
            this.known[id] = dye = Plugin.DataManager.GetExcelSheet<Stain>().TryGetRow(id, out var stain) ? Read(stain) : new Dye(id, $"Dye {id}", Vector4.One, false, string.Empty);
        return dye;
    }
}
