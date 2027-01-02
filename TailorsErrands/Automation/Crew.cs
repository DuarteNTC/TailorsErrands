using System;
using System.Collections.Generic;
using System.Linq;
using TailorsErrands.Ways;

namespace TailorsErrands.Automation;

/// <summary>Everybody it takes to run an errand.</summary>
/// <param name="FactsOf">What the game says about a duty. A row in the ContentFinderCondition sheet.</param>
/// <param name="WorldName">By the row in the World sheet.</param>
/// <param name="Hush">Keeps other plugins from answering the game's questions while it is true.</param>
/// <param name="Report">Gets a line for the log.</param>
public sealed record Crew(IAdventurer Me, ITraveller Traveller, IMarketBoard Board, IDutyHelper Duties, IMarket Market, Func<uint, DutyFacts?> FactsOf, Func<uint, string> WorldName, Action<bool> Hush,
    Action<string> Report)
{
    public IJob Shopping(IReadOnlyList<Purchase> purchases) => new ShoppingTrip(purchases, this.Me, this.Traveller, this.Board, this.WorldName, this.Market.Learn, this.Hush, this.Report);

    public IJob Farm(DutyFacts duty, string name, Company with, IReadOnlyList<(uint Item, uint Count)> wanted) => new DutyFarm(duty, name, with, wanted, this.Me, this.Duties);

    /// <summary>Why the character cannot go shopping right now. Empty if they can.</summary>
    /// <param name="worlds">Where the things are for sale.</param>
    public string ObstacleToShopping(IReadOnlyList<uint> worlds) => this.Me.IsInDuty ? "You are in a duty at the moment."
        : this.Traveller.IsThere ? string.Empty
        : !worlds.Contains(this.Me.World) ? "Only the plugin MappingTheRealm can take you to another world, and it is not running."
        : !this.Board.IsOpen && !this.Board.IsNear ? ShoppingTrip.NoTraveller
        : string.Empty;
}
