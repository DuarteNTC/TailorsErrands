using System.Collections.Generic;
using TailorsErrands.Looks;
using TailorsErrands.Ways;

namespace TailorsErrands.Errands;

/// <summary>A piece of a look, and what else would do for it.</summary>
/// <param name="Item">The item to look for: the piece itself, or the one that unlocks it. 0 if there is none.</param>
/// <param name="Owned">Another piece the character has that looks the same, 0 for none.</param>
/// <param name="Alike">Every other piece that looks the same, takes the same dyes and fits the character.</param>
/// <param name="Dyes">For each colour the piece still has to get, the dyes that make it. The ones to use up first are in front.</param>
/// <param name="Excuse">Why there is no use in looking for the piece itself. Empty if there is.</param>
public sealed record Wanted(LookPiece Piece, uint Item, uint Owned, IReadOnlyList<uint> Alike, IReadOnlyList<IReadOnlyList<uint>> Dyes, string Excuse = "");

/// <summary>When an errand can be run. They are listed in this order.</summary>
public enum Turn
{
    Now,

    /// <summary>Something has to be unlocked or earned first.</summary>
    Later,

    /// <summary>Only while an event or a season is on.</summary>
    Closed,

    /// <summary>Only for real money.</summary>
    Paid,

    /// <summary>Nobody can do it, or nobody knows how.</summary>
    Never,
}

public enum ErrandKind
{
    /// <summary>To go somewhere or do something, as its way says.</summary>
    Get,

    /// <summary>To put another piece into the look that the character has already.</summary>
    Swap,

    /// <summary>To use the item that unlocks a piece.</summary>
    Unlock,

    /// <summary>To open a coffer the character has.</summary>
    Open,

    /// <summary>To take a piece back from a retainer.</summary>
    Fetch,
}

/// <summary>What an errand brings.</summary>
/// <param name="Item">It does not have to be the piece: also a coffer, something to trade for it, a dye, or another piece that looks the same.</param>
/// <param name="For">The pieces of the look it is for.</param>
public sealed record Gain(uint Item, uint Count, IReadOnlyList<LookPiece> For)
{
    /// <summary>What it costs, all of it together. Empty if it comes with something else.</summary>
    public IReadOnlyList<Price> Prices { get; init; } = [];

    /// <summary>Where the character has it already, or on which world to buy it if that is not the same for all. Empty for the rest.</summary>
    public string Where { get; init; } = string.Empty;

    /// <summary>For something on the market board: the world with the best offer. A row in the World sheet, 0 if no price is known.</summary>
    public uint World { get; init; }

    /// <summary>For a coffer: how often the piece is in it, in percent.</summary>
    public float Chance { get; init; } = 100;
}

/// <summary>What has to be paid on an errand.</summary>
/// <param name="Have">What is left of it after the errands before.</param>
/// <param name="From">What an errand before brings because this is missing: the same item, or one it comes in. 0 if none does.</param>
public readonly record struct Cost(Price Price, uint Have, uint From)
{
    public bool IsEnough => this.From != 0 || this.Have >= this.Price.Count;
}

/// <summary>One thing to do for a look: a visit, a duty, a quest.</summary>
public sealed record Errand(ErrandKind Kind, Turn Turn, string Title)
{
    /// <summary>What an errand with a way is called.</summary>
    /// <param name="hasPrice">For the market board: whether any price is known.</param>
    public static string TitleFor(Way way, Location? place, bool hasPrice)
        => IsVisit(way, place) ? $"Visit {place!.Person}" : !way.IsMarket ? way.Title : hasPrice ? "Buy on the market board" : "Look on the market board";

    /// <summary>It is about somebody who sells or trades things.</summary>
    public static bool IsVisit(Way way, Location? place) => place is { Person.Length: > 0 } && way.Kind is WayKind.Vendor or WayKind.GrandCompany or WayKind.Exchange or WayKind.Upgrade;

    public IReadOnlyList<Gain> Gains { get; init; } = [];

    /// <summary>Null for what takes no way, because the character has it already.</summary>
    public Way? Way { get; init; }

    /// <summary>Null if it is not about a place.</summary>
    public Location? Place { get; init; }

    /// <summary>More about it, a line each.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    public IReadOnlyList<Cost> Costs { get; init; } = [];

    /// <summary>What the character has not done yet, or what the game does not tell.</summary>
    public IReadOnlyList<Need> Needs { get; init; } = [];
}
