using System.Collections.Generic;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace TailorsErrands.Looks;

/// <summary>
/// A look as the game's numbers for models and dyes, ready to be put on a character. Slots without a piece stay empty. It leaves out what the game does not
/// show in its own windows either, because later changes of the look are put on by the game itself.
/// </summary>
public sealed class Outfit
{
    // Rows in the sheet ClassJobCategory.
    private const uint DiscipleOfTheLand = 32, DiscipleOfTheHand = 33;

    /// <summary>Head, body, hands, legs, feet, ears, neck, wrists, right ring, left ring.</summary>
    public ulong[] Gear { get; } = new ulong[10];

    /// <summary>Main hand, off hand, and a third one that only some jobs use.</summary>
    public ulong[] Weapons { get; } = new ulong[3];

    public ushort Glasses { get; private set; }

    /// <param name="wearer">Pieces for another race or sex are left out.</param>
    public static Outfit Of(IEnumerable<LookPiece> pieces, ExcelSheet<Item> items, Wearer? wearer = null)
    {
        var outfit = new Outfit();
        ulong otherHand = 0;
        var isTool = false;
        foreach (var (piece, spot) in Spots.Of(pieces))
        {
            if (piece.Kind == PieceKind.Facewear)
                outfit.Glasses = (ushort)piece.Id;
            if (piece.Kind != PieceKind.Gear || !items.TryGetRow(piece.Id, out var item))
                continue;
            if (wearer is { } who && item.EquipRestriction.ValueNullable is { } wearers && !Wardrobe.Fits(wearers, who))
                continue;

            ulong first = item.DyeCount > 0 && piece.Dyes.Count > 0 ? (byte)piece.Dyes[0] : 0u;
            ulong second = item.DyeCount > 1 && piece.Dyes.Count > 1 ? (byte)piece.Dyes[1] : 0u;
            switch (spot)
            {
                case Spot.MainHand:
                    outfit.Weapons[0] = Weapon(item.ModelMain);
                    otherHand = Weapon(item.ModelSub); // the second blade, the quiver and so on
                    isTool = item.ClassJobUse.ValueNullable?.ClassJobCategory.RowId is DiscipleOfTheLand or DiscipleOfTheHand;
                    break;
                case Spot.OffHand:
                    outfit.Weapons[1] = Weapon(item.ModelMain);
                    break;
                case >= Spot.Head and <= Spot.LeftRing:
                    outfit.Gear[spot.Value - Spot.Head] = Armour(item.ModelMain);
                    break;
            }

            ulong Armour(ulong model) => (model & 0xFF_FFFF) | (first << 24) | (second << 32);
            ulong Weapon(ulong model) => model == 0 ? 0 : (model & 0xFFFF_FFFF_FFFF) | (first << 48) | (second << 56);
        }

        if (outfit.Weapons[1] == 0)
            outfit.Weapons[1] = otherHand;
        if (isTool)
            outfit.Weapons[1] = 0; // the second tool only shows up while it is used
        return outfit;
    }
}
