using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Lumina.Excel.Sheets;
using TailorsErrands.Plates;

namespace TailorsErrands.Pages;

/// <param name="Shade">What the game puts together, a number.</param>
/// <param name="Items">The dyes that make this colour.</param>
public sealed record Dye(uint Id, string Name, Vector4 Colour, bool Metallic, byte Shade, string Items);

/// <summary>All dyes of the game.</summary>
public sealed class DyeBox
{
    private readonly Lazy<List<List<Dye>>> shades = new(() => [.. Plugin.DataManager.GetExcelSheet<Stain>().Where(stain => stain.RowId != 0 && stain.Name.ByteLength > 0)
        .GroupBy(stain => stain.Shade).OrderBy(shade => shade.Key).Select(shade => shade.OrderBy(stain => stain.SubOrder).Select(Read).ToList())]);

    private readonly Dictionary<uint, Dye> known = [];

    public IReadOnlyList<IReadOnlyList<Dye>> Shades => this.shades.Value;

    public Vector4 ColourOf(uint dye) => this.Find(dye).Colour;

    public string NameOf(uint dye) => dye == 0 ? "Undyed" : this.Find(dye).Name;

    public Dye Find(uint id)
    {
        if (!this.known.TryGetValue(id, out var dye))
            this.known[id] = dye = Plugin.DataManager.GetExcelSheet<Stain>().TryGetRow(id, out var stain) ? Read(stain) : new Dye(id, $"Dye {id}", Vector4.One, false, 0, string.Empty);
        return dye;
    }

    /// <param name="rgb">0xRRGGBB, the way the sheet Stain has it.</param>
    public static Vector4 Rgb(uint rgb) => new(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1);

    private static Dye Read(Stain stain) => new(stain.RowId, stain.Name.ToString().Trim(), Rgb(stain.Color), stain.IsMetallic, stain.Shade,
        PlatePlan.DyesFor(stain) is [.., var item] ? Plugin.DataManager.GetExcelSheet<Item>().GetRowOrDefault(item)?.Name.ToString() ?? string.Empty : string.Empty);
}
