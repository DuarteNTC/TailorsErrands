using System;
using System.Collections.Generic;
using System.Linq;
using TailorsErrands.Looks;

namespace TailorsErrands.Owned;

/// <summary>Best first: what is in the first two can go on a glamour plate right away.</summary>
public enum Storage
{
    GlamourDresser,
    Armoire,
    Equipped,
    ArmouryChest,
    Inventory,
    Saddlebag,
    Retainer,
}

/// <param name="Retainer">The retainer's name, or empty if the game has not told it yet.</param>
public readonly record struct Place(Storage Storage, string Retainer = "")
{
    public override string ToString() => this.Storage switch
    {
        Storage.GlamourDresser => "in the glamour dresser",
        Storage.Armoire => "in the armoire",
        Storage.Equipped => "equipped",
        Storage.ArmouryChest => "in the armoury chest",
        Storage.Inventory => "in your inventory",
        Storage.Saddlebag => "in the saddlebag",
        _ => this.Retainer.Length > 0 ? $"with your retainer {this.Retainer}" : "with a retainer",
    };
}

/// <summary>Worst first.</summary>
public enum Having
{
    Missing,

    /// <summary>The player has the item that unlocks this facewear or accessory, but has not used it.</summary>
    ToUnlock,
    WithRetainer,
    WithYou,

    /// <summary>In the glamour dresser or armoire, or unlocked.</summary>
    Ready,
}

/// <summary>What a character has, and where. Knows nothing about the game's memory, see <see cref="OwnedItems"/> for that.</summary>
public sealed class Belongings
{
    private const uint Collectable = 500_000;
    private const uint HighQuality = 1_000_000;
    private const uint EventItems = 2_000_000;

    private readonly Dictionary<uint, SortedSet<Place>> places = [];
    private readonly HashSet<(PieceKind Kind, uint Id)> unlocked = [];

    /// <summary>Storages the game has not shown yet on this character, so a missing piece may be in there.</summary>
    public List<string> NotSeen { get; } = [];

    public int Items => this.places.Count;

    /// <summary>Item numbers in storages carry the quality: high quality and collectable items have their own range.</summary>
    public static uint BaseItem(uint item) => item switch
    {
        >= EventItems => 0,
        >= HighQuality => item - HighQuality,
        >= Collectable => item - Collectable,
        _ => item,
    };

    /// <summary>The numbers of the bits that are set, lowest first.</summary>
    public static IEnumerable<uint> BitsOf(uint[] words)
    {
        for (var i = 0; i < words.Length * 32; i++)
        {
            if ((words[i / 32] >> (i % 32) & 1) != 0)
                yield return (uint)i;
        }
    }

    public void Add(uint item, Place place)
    {
        item = BaseItem(item);
        if (item == 0)
            return;
        if (!this.places.TryGetValue(item, out var known))
            this.places[item] = known = new SortedSet<Place>(Order);
        known.Add(place);
    }

    public void AddUnlocked(PieceKind kind, uint id) => this.unlocked.Add((kind, id));

    /// <param name="unlockItem">The item that unlocks this facewear or accessory, 0 if there is none or it is not known yet.</param>
    public (Having Having, string Where) Of(LookPiece piece, uint unlockItem)
    {
        if (this.unlocked.Contains((piece.Kind, piece.Id)))
            return (Having.Ready, "Unlocked");
        var item = piece.Kind == PieceKind.Gear ? piece.Id : piece.Kind == PieceKind.Unknown ? 0 : unlockItem;
        if (!this.places.TryGetValue(item, out var known))
            return (Having.Missing, "Missing");

        var where = string.Join(", ", known);
        if (piece.Kind != PieceKind.Gear)
            return (Having.ToUnlock, $"Use the item that unlocks it: {where}");
        var having = known.Min.Storage switch
        {
            Storage.GlamourDresser or Storage.Armoire => Having.Ready,
            Storage.Retainer => Having.WithRetainer,
            _ => Having.WithYou,
        };
        return (having, char.ToUpperInvariant(where[0]) + where[1..]);
    }

    private static readonly IComparer<Place> Order = Comparer<Place>.Create((a, b) =>
        a.Storage != b.Storage ? a.Storage.CompareTo(b.Storage) : string.CompareOrdinal(a.Retainer, b.Retainer));
}
