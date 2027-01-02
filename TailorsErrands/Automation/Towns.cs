using System.Collections.Generic;
using System.Linq;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace TailorsErrands.Automation;

/// <summary>Which places belong to the same town, such as both parts of Ul'dah and its inn.</summary>
public static class Towns
{
    // Rows in the sheet TerritoryIntendedUse.
    private const uint Town = 0, Inn = 2;

    /// <summary>Whether one of some places can be reached without leaving the town.</summary>
    /// <param name="here">Where the character is. Like the others, a row in the sheet TerritoryType.</param>
    public static bool HasOne(ExcelSheet<TerritoryType> territories, uint here, IEnumerable<uint> places)
    {
        if (!territories.TryGetRow(here, out var start))
            return false;
        var isTown = start.TerritoryIntendedUse.RowId is Town or Inn && start.PlaceNameZone.RowId != 0;
        return places.Distinct().Any(place => place == here
            || (isTown && territories.TryGetRow(place, out var other) && other.TerritoryIntendedUse.RowId == Town && other.PlaceNameZone.RowId == start.PlaceNameZone.RowId));
    }
}
