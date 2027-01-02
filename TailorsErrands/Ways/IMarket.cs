using System;

namespace TailorsErrands.Ways;

/// <summary>The cheapest one that is for sale somewhere.</summary>
/// <param name="Price">For one, with the tax the buyer pays.</param>
/// <param name="World">Where that is. A row in the World sheet.</param>
/// <param name="Seen">When somebody last looked at the market board there (UTC). Null if that is not known.</param>
public sealed record Listing(uint Price, uint World, DateTime? Seen);

/// <summary>What the market boards have of an item. Each is null if nobody sells one there.</summary>
/// <param name="Here">On the world the character is on.</param>
/// <param name="Near">The cheapest one in the data center of that world.</param>
/// <param name="Far">The cheapest one in its region.</param>
public sealed record Quote(Listing? Here, Listing? Near, Listing? Far)
{
    /// <summary>The one to buy: the cheapest, unless that saves too little for a trip to another world, or even to another data center. Null if nobody sells one at all.</summary>
    /// <param name="gil">What the character has. The more that is, the less a few thousand matter.</param>
    public Listing? BestFor(uint gil)
    {
        var best = this.Here;
        if (this.Near != null && IsWorthIt(this.Near, Math.Max(5_000, gil / 100)))
            best = this.Near;
        if (this.Far != null && IsWorthIt(this.Far, Math.Max(50_000, gil / 20)))
            best = this.Far;
        return best;

        bool IsWorthIt(Listing other, uint least) => best == null || best.Price - (long)other.Price >= least || (best.Price > gil && other.Price <= gil);
    }
}

/// <summary>Where the prices are.</summary>
public enum MarketState
{
    /// <summary>The player does not want them, or nobody is logged in.</summary>
    Off,

    /// <summary>On the way.</summary>
    Asking,

    /// <summary>There was no answer.</summary>
    Silent,

    /// <summary>All there, as far as anybody knows them.</summary>
    Ready,
}

/// <summary>Knows what things cost on the market board. Call it on the main thread.</summary>
public interface IMarket
{
    MarketState State { get; }

    /// <summary>Changes whenever there is something new to know.</summary>
    int Version { get; }

    /// <summary>What an item costs. Null while that is not known. It is looked up in the background then.</summary>
    /// <param name="item">Something that can be sold there.</param>
    Quote? Find(uint item);

    /// <summary>Takes in what the character sees on the market board where they are. Nothing is newer than that.</summary>
    /// <param name="price">For one, with tax. 0 if nobody sells one there.</param>
    void Learn(uint item, uint price);
}
