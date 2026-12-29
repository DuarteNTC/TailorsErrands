using System;
using System.Collections.Generic;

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

    /// <summary>Its page, or empty if it is not known.</summary>
    public string Link { get; set; } = string.Empty;

    public DateTime Added { get; set; }

    public List<LookPiece> Pieces { get; set; } = [];
}

public sealed class LookPiece
{
    public PieceKind Kind { get; set; }

    public Slot Slot { get; set; } = Slot.Unknown;

    /// <summary>Row in the Item, Glasses or Ornament sheet, depending on the kind.</summary>
    public uint Id { get; set; }

    /// <summary>The name on the page, in English.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Rows in the Stain sheet, one for each channel. 0 is undyed.</summary>
    public List<uint> Dyes { get; set; } = [];

    /// <summary>Dyes on the page that the game does not know.</summary>
    public List<string> UnknownDyes { get; set; } = [];
}
