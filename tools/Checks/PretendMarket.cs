using System;
using System.Collections.Generic;
using TailorsErrands.Ways;

/// <summary>A market board with the prices a check needs. At first it knows none.</summary>
internal sealed class PretendMarket : IMarket
{
    public Func<uint, Quote?> Knows { get; set; } = _ => null;

    /// <summary>Everything somebody wanted to know the price of.</summary>
    public HashSet<uint> Asked { get; } = [];

    public MarketState State { get; set; } = MarketState.Ready;

    public int Version { get; set; }

    public Quote? Find(uint item)
    {
        this.Asked.Add(item);
        return this.Knows(item);
    }
}
