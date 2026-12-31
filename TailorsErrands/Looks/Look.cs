using System;
using System.Collections.Generic;
using System.Linq;

namespace TailorsErrands.Looks;

public enum PieceKind
{
    /// <summary>Not in the game data under this name.</summary>
    Unknown,
    Gear,
    Facewear,
    FashionAccessory,
}

/// <summary>In the order the window shows them.</summary>
public enum Slot
{
    MainHand,
    OffHand,
    Head,
    Body,
    Hands,
    Legs,
    Feet,
    Ears,
    Neck,
    Wrists,
    Ring,
    Facewear,
    FashionAccessory,
    Unknown,
}

// Look and LookPiece are written to the settings file. Renaming a property loses what players saved.

/// <summary>A look the player wants, matched to the game.</summary>
public sealed class Look
{
    public string Title { get; set; } = string.Empty;

    public string Author { get; set; } = string.Empty;

    /// <summary>Made in the atelier. If it started as the look of somebody else, <see cref="Author"/> is still that person.</summary>
    public bool Own { get; set; }

    /// <summary>Its page, or empty if it is not known.</summary>
    public string Link { get; set; } = string.Empty;

    public DateTime Added { get; set; }

    /// <summary>File name of the picture on its card, or empty if none was taken yet.</summary>
    public string Picture { get; set; } = string.Empty;

    /// <summary>All pieces of the page, also those the player removed. The look itself is made of the <see cref="Kept"/> ones.</summary>
    public List<LookPiece> Pieces { get; set; } = [];

    /// <summary>The pieces without those the player removed. Not a property, because those are written to the settings file.</summary>
    public IEnumerable<LookPiece> Kept() => this.Pieces.Where(piece => !piece.Removed);

    /// <summary>Removes what the player removed from this look before it was imported again.</summary>
    public void RemoveLike(Look before)
    {
        foreach (var removed in before.Pieces.Where(piece => piece.Removed))
        {
            if (this.Kept().FirstOrDefault(piece => piece.Kind == removed.Kind && piece.Name == removed.Name) is { } same)
                same.Removed = true;
        }
    }
}

public sealed class LookPiece
{
    public PieceKind Kind { get; set; }

    public Slot Slot { get; set; } = Slot.Unknown;

    /// <summary>Row in the Item, Glasses or Ornament sheet, depending on the kind.</summary>
    public uint Id { get; set; }

    /// <summary>The name in English, as it is on the page.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Rows in the Stain sheet, one for each channel. 0 is undyed.</summary>
    public List<uint> Dyes { get; set; } = [];

    /// <summary>Dyes on the page that the game does not know.</summary>
    public List<string> UnknownDyes { get; set; } = [];

    /// <summary>The player does not want it in the look. It keeps its place among the pieces, to come back to.</summary>
    public bool Removed { get; set; }

    /// <summary>A ring for the left hand, see <see cref="Spots"/>.</summary>
    public bool LeftHand { get; set; }
}
