using System;
using System.Collections.Generic;
using System.Linq;
using TailorsErrands.Ways;

namespace TailorsErrands.Automation;

/// <summary>Everybody it takes to run an errand.</summary>
/// <param name="FactsOf">What the game says about a duty. A row in the ContentFinderCondition sheet.</param>
/// <param name="WorldName">By the row in the World sheet.</param>
/// <param name="PurseOf">The kind of money an item is. Null if it is none that a shopper knows.</param>
/// <param name="Hush">Keeps other plugins from answering the game's questions while it is true.</param>
/// <param name="ChooseReward">Gets what to take if a quest lets the player choose, and nothing once that is over.</param>
/// <param name="Report">Gets a line for the log.</param>
public sealed record Crew(IAdventurer Me, ITraveller Traveller, IMarketBoard Board, IDutyHelper Duties, IShopHelper Shopper, IQuestHelper Quests, IMarket Market, Func<uint, DutyFacts?> FactsOf, Func<uint, string> WorldName, Func<uint, Purse?> PurseOf, Action<bool> Hush,
    Action<IReadOnlyCollection<uint>> ChooseReward, Action<string> Report)
{
    public IJob Shopping(IReadOnlyList<Purchase> purchases) => new ShoppingTrip(purchases, this.Me, this.Traveller, this.Board, this.WorldName, this.Market.Learn, this.Hush, this.Report);

    public IJob Farm(DutyFacts duty, string name, Company with, IReadOnlyList<(uint Item, uint Count)> wanted) => new DutyFarm(duty, name, with, wanted, this.Me, this.Duties);

    /// <param name="person">A row in the ENpcBase sheet.</param>
    /// <param name="buys">False to only go there.</param>
    public IJob Visit(uint person, string name, IReadOnlyList<Ware> wares, bool buys) => new VendorTrip(wares, person, name, buys, this.Me, this.Traveller, this.Shopper);

    /// <param name="left">What is left to do for the quest. Null if it is done.</param>
    public IJob Quest(string name, IReadOnlyList<(uint Item, uint Count)> wanted, bool isReward, Func<QuestLine?> left, Func<uint, bool> isDone)
        => new QuestRun(name, wanted, isReward, left, isDone, this.ChooseReward, this.Me, this.Quests);

    /// <summary>Why the character cannot go shopping right now. Empty if they can.</summary>
    /// <param name="worlds">Where the things are for sale.</param>
    public string ObstacleToShopping(IReadOnlyList<uint> worlds) => this.Me.IsInDuty ? "You are in a duty at the moment."
        : this.Traveller.IsThere ? string.Empty
        : !worlds.Contains(this.Me.World) ? "Only the plugin MappingTheRealm can take you to another world, and it is not running."
        : !this.Board.IsOpen && !this.Board.IsNear ? ShoppingTrip.NoTraveller
        : string.Empty;
}
