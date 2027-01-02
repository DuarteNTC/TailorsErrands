using System;
using System.Collections.Generic;
using System.Linq;
using Lumina.Excel.Sheets;
using TailorsErrands.Looks;
using TailorsErrands.Owned;

namespace TailorsErrands.Plates;

/// <summary>The two colours of a piece, as rows in the Stain sheet. 0 is undyed.</summary>
public readonly record struct Colours(byte First, byte Second)
{
    public byte this[int channel] => channel == 0 ? this.First : this.Second;
}

/// <summary>A piece that can go on a glamour plate.</summary>
/// <param name="Storage">The glamour dresser or the armoire.</param>
/// <param name="Place">The game's number for its place in there. Pieces of an outfit have that of the outfit.</param>
public readonly record struct StoredPiece(Storage Storage, uint Place, uint Item, Colours Dyes);

/// <summary>What is in one slot of a plate.</summary>
/// <param name="Item">0 while it is empty.</param>
public readonly record struct PlateSlot(uint Item, Colours Dyes);

/// <summary>A colour to give to a piece on the plate.</summary>
/// <param name="Dye">Row in the Stain sheet, 0 takes the colour off.</param>
/// <param name="Item">The dye in the player's inventory that is used up.</param>
public sealed record Dyeing(int Channel, byte Dye, uint Item);

/// <param name="Slot">Where it goes on the plate.</param>
/// <param name="From">Null if it is on the plate already.</param>
public sealed record PlatePiece(int Slot, LookPiece Piece, StoredPiece? From, IReadOnlyList<Dyeing> Dyeings);

/// <summary>A colour of the look that a piece does not get.</summary>
/// <param name="Item">The dye to get for it, 0 if there is none.</param>
public sealed record MissingDye(LookPiece Piece, byte Dye, uint Item);

/// <summary>What it takes to put a look on a glamour plate. Knows nothing about the game's memory, see <see cref="GamePlateWindow"/> for that.</summary>
public sealed class PlatePlan
{
    /// <summary>A plate has a slot for each <see cref="Spot"/> up to the rings.</summary>
    public const int Slots = 12;

    public List<PlatePiece> Pieces { get; } = [];

    /// <summary>Pieces that are neither in the glamour dresser nor in the armoire nor on the plate.</summary>
    public List<LookPiece> NotStored { get; } = [];

    public List<MissingDye> MissingDyes { get; } = [];

    /// <summary>Slots of the plate that have something the look does not.</summary>
    public List<int> ToClear { get; } = [];

    /// <summary>The plate already is what this plan makes of it.</summary>
    public bool IsDone => this.ToClear.Count == 0 && this.Pieces.All(piece => piece.From == null && piece.Dyeings.Count == 0);

    /// <summary>Dyes that get used up, and how many of each.</summary>
    public IEnumerable<(uint Item, int Count)> UsedDyes
        => this.Pieces.SelectMany(piece => piece.Dyeings).CountBy(dyeing => dyeing.Item).Select(dye => (dye.Key, dye.Value));

    /// <summary>Dyes to get for <see cref="MissingDyes"/>, and how many of each.</summary>
    public IEnumerable<(uint Item, int Count)> LackingDyes
        => this.MissingDyes.Where(missing => missing.Item != 0).CountBy(missing => missing.Item).Select(dye => (dye.Key, dye.Value));

    /// <summary>Facewear and fashion accessories are not part of glamour plates.</summary>
    public static bool Takes(LookPiece piece) => piece.Kind is PieceKind.Gear or PieceKind.Unknown;

    /// <summary>The dyes that make a colour. Those that cannot be traded are in front, to be used up first.</summary>
    public static IReadOnlyList<uint> DyesFor(Stain colour)
        => [.. colour.Item.Where(dye => dye.RowId != 0 && dye.IsValid).OrderByDescending(dye => dye.Value.IsUntradable).Select(dye => dye.RowId)];

    /// <param name="stored">What is in the glamour dresser and the armoire, by item.</param>
    /// <param name="plate">What is on the plate now, or nothing if it does not matter.</param>
    /// <param name="channels">How many dyes an item takes.</param>
    /// <param name="makers">The dyes that make a colour, the ones to use up first in front.</param>
    /// <param name="dyes">Dyes in the player's inventory, and how many of each.</param>
    public static PlatePlan Of(Look look, ILookup<uint, StoredPiece> stored, IReadOnlyList<PlateSlot> plate, Func<uint, int> channels,
        Func<byte, IReadOnlyList<uint>> makers, IReadOnlyDictionary<uint, int> dyes)
    {
        var plan = new PlatePlan();
        var left = new Dictionary<uint, int>(dyes);
        foreach (var (piece, spot) in Spots.Of(look.Kept().Where(Takes)))
        {
            var slot = (int?)spot ?? Slots;
            if (piece.Kind != PieceKind.Gear || slot >= Slots)
            {
                plan.NotStored.Add(piece);
                continue;
            }

            // The copy that already has the most of its colours, so no dye is wasted. What is on the plate comes first, then the glamour dresser.
            var copies = stored[piece.Id].OrderBy(copy => copy.Storage).ThenBy(copy => copy.Place).Select(copy => (From: (StoredPiece?)copy, copy.Dyes));
            if (slot < plate.Count && plate[slot].Item == piece.Id)
                copies = copies.Prepend((null, plate[slot].Dyes));
            var best = copies.Select(copy => (copy.From, ToDye: ToDye(piece, copy.Dyes, channels(piece.Id)))).OrderBy(copy => copy.ToDye.Count).Take(1).ToList();
            if (best.Count == 0)
            {
                plan.NotStored.Add(piece);
                continue;
            }

            var dyeings = new List<Dyeing>();
            foreach (var (channel, dye) in best[0].ToDye)
            {
                var items = makers(dye);
                var item = items.FirstOrDefault(item => left.GetValueOrDefault(item) > 0);
                if (item == 0)
                {
                    plan.MissingDyes.Add(new MissingDye(piece, dye, items.LastOrDefault()));
                    continue;
                }

                left[item]--;
                dyeings.Add(new Dyeing(channel, dye, item));
            }

            plan.Pieces.Add(new PlatePiece(slot, piece, best[0].From, dyeings));
        }

        plan.ToClear.AddRange(Enumerable.Range(0, plate.Count).Where(slot => plate[slot].Item != 0 && plan.Pieces.All(piece => piece.Slot != slot)));
        return plan;
    }

    /// <summary>
    /// What to change about the colours of a piece. Only what the page of the look says something about: a dye the game does not know is saved as undyed,
    /// which is not a reason to take a colour off.
    /// </summary>
    /// <param name="has">Its colours now.</param>
    /// <param name="channels">How many dyes it takes.</param>
    public static List<(int Channel, byte Dye)> ToDye(LookPiece piece, Colours has, int channels)
    {
        var toDye = new List<(int, byte)>();
        for (var channel = 0; channel < Math.Min(channels, piece.Dyes.Count); channel++)
        {
            var dye = (byte)piece.Dyes[channel];
            if (dye != has[channel] && (dye != 0 || piece.UnknownDyes.Count == 0))
                toDye.Add((channel, dye));
        }

        return toDye;
    }
}
