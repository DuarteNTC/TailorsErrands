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

public enum Freshness
{
    Never,

    /// <summary>Read in an earlier session. The player may have changed it since, with the plugin off.</summary>
    Earlier,

    /// <summary>Read since the character logged in, and followed from then on.</summary>
    Current,
}

/// <summary>A storage that the game only shows once the player opened it.</summary>
/// <param name="Name">The retainer's name, or empty.</param>
/// <param name="Read">When it was last read, if that is known.</param>
public sealed record Source(Storage Storage, string Name, Freshness Freshness, DateTime? Read, int Items)
{
    public string Title => this.Storage switch
    {
        Storage.GlamourDresser => "Glamour dresser",
        Storage.Armoire => "Armoire",
        Storage.Saddlebag => "Saddlebag",
        _ => this.Name.Length > 0 ? $"Retainer {this.Name}" : "Retainer",
    };

    /// <summary>What the player can do to have it read.</summary>
    public string HowTo => this.Storage switch
    {
        Storage.GlamourDresser or Storage.Armoire => "Open it, for example in an inn room.",
        Storage.Saddlebag => "Press Sync outside of duties, or open it yourself.",
        _ => "Call this retainer at a summoning bell.",
    };
}

/// <summary>What a character has, and where. Knows nothing about the game's memory, see <see cref="OwnedItems"/> for that.</summary>
public sealed class Belongings
{
    private const uint Collectable = 500_000;
    private const uint HighQuality = 1_000_000;
    private const uint EventItems = 2_000_000;

    private readonly Dictionary<uint, SortedSet<Place>> places = [];
    private readonly HashSet<(PieceKind Kind, uint Id)> unlocked = [];

    /// <summary>Glamour dresser, armoire, saddlebag and every retainer.</summary>
    public List<Source> Sources { get; } = [];

    /// <summary>One line about how far the sync is. A missing piece may be in a storage that was never read.</summary>
    public string SyncState
    {
        get
        {
            var current = this.Sources.Count(source => source.Freshness == Freshness.Current);
            if (current == this.Sources.Count)
                return "Everything is up to date.";
            var never = this.Sources.Where(source => source.Freshness == Freshness.Never).Select(source => source.Title).ToList();
            return $"{current} of {this.Sources.Count} up to date.{(never.Count > 0 ? $" Never read: {string.Join(", ", never)}." : "")}";
        }
    }

    public int Items => this.places.Count;

    /// <summary>Item numbers in storages carry the quality: high quality and collectable items have their own range.</summary>
    public static uint BaseItem(uint item) => item switch
    {
        >= EventItems => 0,
        >= HighQuality => item - HighQuality,
        >= Collectable => item - Collectable,
        _ => item,
    };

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
    public (Having Having, string Where) Of(PieceKind kind, uint id, uint unlockItem)
    {
        if (this.unlocked.Contains((kind, id)))
            return (Having.Ready, "Unlocked");
        var item = kind == PieceKind.Gear ? id : kind == PieceKind.Unknown ? 0 : unlockItem;
        if (!this.places.TryGetValue(item, out var known))
            return (Having.Missing, "Missing");

        var where = string.Join(", ", known);
        if (kind != PieceKind.Gear)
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
