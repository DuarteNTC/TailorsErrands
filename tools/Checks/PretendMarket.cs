using System;
using System.Collections.Generic;
using TailorsErrands.Ways;

/// <summary>A market board with the prices a check needs. At first it knows none.</summary>
internal sealed class PretendMarket : IMarket
{
    public Func<uint, Quote?> Knows { get; set; } = _ => null;

    /// <summary>Everything somebody wanted to know the price of.</summary>
    public HashSet<uint> Asked { get; } = [];

    /// <summary>What somebody saw at the market board.</summary>
    public List<(uint Item, uint Price)> Learned { get; } = [];

    public MarketState State { get; set; } = MarketState.Ready;

    public int Version { get; set; }

    public Quote? Find(uint item)
    {
        this.Asked.Add(item);
        return this.Knows(item);
    }

    public void Learn(uint item, uint price) => this.Learned.Add((item, price));
}
