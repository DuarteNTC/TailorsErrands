using System.Collections.Generic;
using System.Linq;
using Lumina;
using Lumina.Excel.Sheets;

namespace TailorsErrands.Automation;

/// <summary>A kind of money, as the plugin Knightshopper sorts it. The numbers are those it uses.</summary>
public enum Purse
{
    BicolorGemstones,
    CompanySeals,
    Gil,
    Hunt,
    Mgp,
    Pvp,
    Scrips,
    Tomestones,
    Firmament,
    Cosmocredits,
    OccultCrescent,
}

/// <summary>Finds the kind of money an item is.</summary>
public static class Purses
{
    // Rows in the Item sheet. The checks compare them with the names.
    private static readonly Dictionary<Purse, uint[]> Known = new()
    {
        [Purse.Gil] = [1],
        [Purse.CompanySeals] = [20, 21, 22],
        [Purse.Pvp] = [25, 36656],
        [Purse.Hunt] = [27, 10307, 26533],
        [Purse.Mgp] = [29],
        [Purse.BicolorGemstones] = [26807],
        [Purse.Firmament] = [28063],
        [Purse.Scrips] = [33913, 33914, 41784, 41785],
        [Purse.Cosmocredits] = [45690, 45691, 48146, 48147, 48148],
        [Purse.OccultCrescent] = [45043, 45044, 47868, 51975, 51976],
    };

    /// <summary>By item. The tomestones change with the patches, so those are read from the game.</summary>
    public static Dictionary<uint, Purse> Read(GameData game)
    {
        var purses = Known.SelectMany(purse => purse.Value.Select(item => (Item: item, Purse: purse.Key))).ToDictionary(one => one.Item, one => one.Purse);
        foreach (var tomestone in game.GetExcelSheet<TomestonesItem>()!.Where(tomestone => tomestone.Tomestones.RowId != 0 && tomestone.Item.RowId != 0))
            purses[tomestone.Item.RowId] = Purse.Tomestones;
        return purses;
    }
}
