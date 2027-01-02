using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace TailorsErrands.Ways;

/// <summary>What a way to get something is like. The ones that usually take the least come first.</summary>
public enum WayKind
{
    Vendor,
    GrandCompany,
    Exchange,
    MarketBoard,
    Craft,
    Quest,
    Duty,

    /// <summary>A trade that takes another piece, which has to be got first.</summary>
    Upgrade,
    Levequest,
    Achievement,
    Fate,
    Monster,
    Treasure,
    DeepDungeon,
    FieldOperation,
    Venture,
    Voyage,
    PvpSeries,
    Relic,
    Event,
    OnlineStore,

    /// <summary>It comes in something, and nobody knows where that is from.</summary>
    Unknown,
}

/// <summary>What has to be handed over. The first item is gil.</summary>
public readonly record struct Price(uint Item, uint Count)
{
    public const uint Gil = 1;

    /// <summary>For more than one. Somebody can ask for a billion on the market board, and several of those would not fit in here.</summary>
    public Price Times(ulong many) => this with { Count = (uint)Math.Min(uint.MaxValue, this.Count * many) };
}

/// <summary>Where somebody stands, with the coordinates the map shows.</summary>
/// <param name="Person">Empty if it is about the place only.</param>
public sealed record Location(uint Territory, uint Map, float X, float Y, string Zone, string Person)
{
    /// <summary>The person. A row in the ENpcBase sheet, 0 if it is not about one or that is not known.</summary>
    public uint Npc { get; init; }

    /// <summary>To have been there before.</summary>
    public Need Visit => new(NeedKind.Zone, this.Territory, $"You have not been to {this.Zone} yet");

    /// <summary>Whether it is the same person at the same spot. The numbers of the zones can differ, for a zone that changed during the story.</summary>
    public bool IsNextTo(Location other)
        => this.Zone == other.Zone && this.Person == other.Person && MathF.Abs(this.X - other.X) < 1 && MathF.Abs(this.Y - other.Y) < 1;

    public override string ToString()
        => string.Create(CultureInfo.InvariantCulture, $"{(this.Person.Length > 0 ? $"{this.Person}, " : string.Empty)}{this.Zone} ({this.X:0.0}, {this.Y:0.0})");
}

public enum NeedKind
{
    /// <summary>A quest that must be done. The number is its row.</summary>
    Quest,

    /// <summary>A quest that must not be done yet, because it gives the piece only once.</summary>
    QuestOpen,

    /// <summary>Something else the game keeps track of. The number is the one it has there.</summary>
    Unlock,
    Achievement,

    /// <summary>A rank in a grand company: 100 times the company, plus the rank.</summary>
    Rank,

    /// <summary>A duty that must be unlocked. The number is its row in InstanceContent.</summary>
    Duty,

    /// <summary>A book with recipes that must have been read.</summary>
    Book,

    /// <summary>The level of a job: 1000 times its place in the game's list of levels, plus the level.</summary>
    Level,

    /// <summary>An event that must be on.</summary>
    Event,

    /// <summary>A PvP series that must be the current one.</summary>
    Series,

    /// <summary>A zone the character must have been to. The number is its row in TerritoryType.</summary>
    Zone,

    /// <summary>Somebody has to sell it on the market board, and nobody does.</summary>
    Listing,
}

/// <summary>Something the character must have done or reached.</summary>
/// <param name="Missing">What to say while it is not so. Empty if that is not worth a line.</param>
/// <param name="Met">What to say when it is so.</param>
/// <param name="Final">The player can not do anything about it, or only wait.</param>
public sealed record Need(NeedKind Kind, uint Id, string Missing, string Met = "", bool Final = false)
{
    /// <summary>The quest to do for it, 0 if it is not about one or that is not known.</summary>
    public uint Quest { get; init; } = Kind == NeedKind.Quest ? Id : 0;
}

/// <summary>What it takes to do a duty.</summary>
public enum Challenge
{
    /// <summary>It is not a duty.</summary>
    None,
    Dungeon,
    Trial,
    Raid,
    Alliance,

    /// <summary>Variant and criterion dungeons.</summary>
    Variant,

    /// <summary>For a party that prepares for it, at least while it is at the level the duty is made for.</summary>
    Extreme,
    Savage,
    Chaotic,
    Ultimate,
}

/// <summary>Whether a way is there for this character.</summary>
public enum Reach
{
    /// <summary>Nothing is in the way, as far as the game tells.</summary>
    Open,

    /// <summary>Something has to be done first.</summary>
    Locked,

    /// <summary>Not any more, or not at this time.</summary>
    Closed,
}

/// <summary>One way to get a piece, in words, and with what the window needs to help the player with it.</summary>
public sealed record Way(WayKind Kind, uint Icon, string Title, string Short)
{
    /// <summary>More about it, a line each.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    public IReadOnlyList<Price> Prices { get; init; } = [];

    /// <summary>The prices are the materials of a recipe: many, and most of them of little interest.</summary>
    public bool Materials { get; init; }

    public IReadOnlyList<Need> Needs { get; init; } = [];

    /// <summary>Where to go. All of them do, the ones that are easy to reach are first.</summary>
    public IReadOnlyList<Location> Places { get; init; } = [];

    /// <summary>To buy it on the market board. Something that comes in a coffer from there is not sold itself.</summary>
    public bool IsMarket => this.Kind == WayKind.MarketBoard && this.Container == 0;

    /// <summary>It is only on the market board, and nobody sells one.</summary>
    public bool IsSoldOut => this.Needs.Any(need => need.Kind == NeedKind.Listing);

    /// <summary>It takes real money.</summary>
    public bool IsPaid { get; init; } = Kind == WayKind.OnlineStore;

    /// <summary>The item the piece comes in, for example a coffer. 0 for none.</summary>
    public uint Container { get; init; }

    /// <summary>Ways to the container.</summary>
    public IReadOnlyList<Way> Inner { get; init; } = [];

    /// <summary>What else the player gets at the same time and for the same price, for example the other pieces in a coffer with a whole set.</summary>
    public IReadOnlyList<uint> With { get; init; } = [];

    /// <summary>How often a try gives it, in percent. If nobody knows, that is what is usual.</summary>
    public float Chance { get; init; } = 100;

    public Challenge Challenge { get; init; }

    /// <summary>The level a duty is made for.</summary>
    public uint Level { get; init; }

    /// <summary>Somebody far above that level can do the duty with fewer people.</summary>
    public bool Unrestricted { get; init; }

    /// <summary>Row in the Quest sheet for one that gives it, 0 for none.</summary>
    public uint Quest { get; init; }

    /// <summary>Row in the Achievement sheet for one that gives it, 0 for none.</summary>
    public uint Achievement { get; init; }

    /// <summary>Row in the Recipe sheet, 0 if it is not about one.</summary>
    public uint Recipe { get; init; }

    /// <summary>Row in the ContentFinderCondition sheet, 0 if it is not about one that the Duty Finder has.</summary>
    public uint Duty { get; init; }

    /// <summary>The world to buy it on. A row in the World sheet, 0 if the price is not known or it is not about the market board.</summary>
    public uint World { get; init; }

    /// <summary>A page on the internet, or empty.</summary>
    public string Link { get; init; } = string.Empty;

    /// <summary>Sorts ways of the same kind. Lower is better.</summary>
    public float Trouble { get; init; }

    /// <param name="has">Whether the character meets a need. Null if the game does not tell.</param>
    public Reach ReachFor(Func<Need, bool?> has)
    {
        var reach = Reach.Open;
        foreach (var need in this.Needs.Where(need => has(need) == false))
            reach = need.Final ? Reach.Closed : reach == Reach.Open ? Reach.Locked : reach;
        if (reach == Reach.Open && this.Places.Count > 0 && this.Places.All(place => has(place.Visit) == false))
            reach = Reach.Locked;
        if (this.Inner.Count == 0)
            return reach;
        var inner = this.Inner.Min(way => way.ReachFor(has)); // one of them is enough
        return inner > reach ? inner : reach;
    }
}
