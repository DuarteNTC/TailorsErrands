using Dalamud.Game;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace TailorsErrands.Looks;

/// <summary>The names looks are saved and given to others with, whatever the language of the game is.</summary>
public sealed class EnglishNames(IDataManager data)
{
    public string Of(PieceKind kind, uint id) => kind switch
    {
        PieceKind.Gear => data.GetExcelSheet<Item>(ClientLanguage.English).GetRowOrDefault(id)?.Name.ToString(),
        PieceKind.Facewear => data.GetExcelSheet<Glasses>(ClientLanguage.English).GetRowOrDefault(id)?.Name.ToString(),
        PieceKind.FashionAccessory => data.GetExcelSheet<Ornament>(ClientLanguage.English).GetRowOrDefault(id)?.Singular.ToString(),
        _ => null,
    } ?? string.Empty;

    /// <param name="dye">Row in the Stain sheet.</param>
    public string OfDye(uint dye) => data.GetExcelSheet<Stain>(ClientLanguage.English).GetRowOrDefault(dye)?.Name.ToString().Trim() ?? string.Empty;
}
