using System.Collections.Generic;
using Lumina.Excel.Sheets;

namespace TailorsErrands.Ways;

/// <summary>What a price on the market board means for the way there.</summary>
public sealed partial class WayFinder
{
    private const float ToWorld = 3, ToDataCenter = 15; // minutes

    /// <summary>Adds what is known about the price to the way over the market board.</summary>
    /// <param name="gil">What the character has.</param>
    public Way WithPrice(Way way, uint item, Quote quote, uint gil)
    {
        if (quote.BestFor(gil) is not { } best)
            return way with { Short = "Market board, once somebody sells one", Needs = [.. way.Needs, new Need(NeedKind.Listing, 0, "Nobody in your region sells one right now")] };
        var isHere = best == quote.Here;
        var isNear = !isHere && best == quote.Near;
        var name = this.NameOfWorld(best.World);
        var place = isHere ? $"On {name}, where you are" : isNear ? $"On {name}" : $"On {name}, in another data center"; // the game's list of worlds does not say in which one
        var notes = new List<string> { best.Seen is { } seen ? $"{place}, seen {Words.Ago(seen)}" : place };
        if (!isHere)
            notes.Add(quote.Here is { } here ? $"{Words.Gil(here.Price)} on {this.NameOfWorld(here.World)}, where you are" : "Nobody sells one where you are");
        else if (quote.Near is { } near && near.Price < best.Price)
            notes.Add($"{Words.Gil(near.Price)} on {this.NameOfWorld(near.World)}");
        if (this.MostOf(item) > 1)
            notes.Add("The price is for one, but stacks are only sold whole");
        return way with
        {
            Title = "Buy it on the market board",
            Short = $"{Words.Gil(best.Price)}, market board{(isHere ? string.Empty : $" of {name}")}",
            Notes = notes,
            Prices = [new Price(Price.Gil, best.Price)],
            World = best.World,
            Trouble = isHere ? 0 : isNear ? ToWorld : ToDataCenter,
        };
    }

    private string NameOfWorld(uint world) => this.game.GetExcelSheet<World>()!.GetRowOrDefault(world)?.Name.ToString() ?? "another world";
}
