using System;
using Dalamud.Utility;
using TailorsErrands.Ways;

namespace TailorsErrands.Pages;

/// <summary>What every page about ways has: the button that helps the most with one, and what has to be done before it.</summary>
public sealed class Guidepost(WayBook book, IGuide guide)
{
    /// <summary>One for each way is enough: the window of the game that helps the most.</summary>
    /// <param name="place">Where to go, null if it is not about a place.</param>
    /// <returns>An empty label if there is none.</returns>
    public (string Label, Action Press) ButtonFor(Way way, Location? place, Reach reach) => way switch
    {
        { Recipe: not 0 and var recipe } => ("Recipe", () => guide.ShowRecipe(recipe)),
        { Duty: not 0 and var duty } when reach == Reach.Open => ("Duty Finder", () => guide.ShowDuty(duty)),
        { Link: { Length: > 0 } link } => ("Store page", () => Util.OpenLink(link)),
        _ when place != null && reach != Reach.Closed => ("Map", () => guide.ShowOnMap(place)),
        _ => (string.Empty, () => { }),
    };

    /// <summary>Where the prices on the market board are from, or why there is none.</summary>
    /// <param name="isKnown">Whether there is one.</param>
    /// <param name="many">It is about more than one thing.</param>
    public string AboutPrices(bool isKnown, bool many)
    {
        var price = many ? "prices" : "price";
        return isKnown ? $"{Words.First(price)} with tax, from Universalis" : book.Prices switch
        {
            MarketState.Asking => $"Asking Universalis for the {price}...",
            MarketState.Silent => $"No {price}, Universalis does not answer",
            MarketState.Ready => many ? "Universalis does not know every price" : "Universalis does not know the price",
            _ => many ? "The prices are not known before you look" : "The price is not known before you look",
        };
    }

    public void ShowOnMap(Location place) => guide.ShowOnMap(place);

    /// <summary>Whether something is done or reached. The words are empty if there is nothing to say.</summary>
    public State StateOf(Need need) => book.Has(need) switch
    {
        true => new State(new Sign(Mark.Good), need.Met, Tone.Good),
        false => new State(new Sign(Mark.Missing), need.Missing, need.Final ? Tone.Warning : Tone.Plain),
        _ => new State(new Sign(Mark.Wait), need.Missing, Tone.Soft),
    };

    /// <summary>More about what is not known. Empty if there is nothing to explain.</summary>
    public static string ExplanationOf(Need need, State state)
        => state.Sign.Mark == Mark.Wait && need.Kind == NeedKind.Achievement ? "The game only knows after you opened your achievements once." : string.Empty;

    /// <summary>The quests that are left before something, and where the next one is.</summary>
    public (string Words, Location? Place) QuestsFor(Need need, State state)
        => state.Sign.Mark == Mark.Missing && !need.Final && book.Judge?.QuestsFor(need) is { } line
            ? Quests(line, line.Left > 1 ? string.Empty : need.Kind == NeedKind.Quest ? "It starts with " : $"The quest {line.Next} opens it: ") : default;

    /// <summary>The same for a way that leads through several quests.</summary>
    public (string Words, Location? Place) QuestsTo(Way way) => book.Judge!.QuestsTo(way.Quest) is { Left: > 1 } line ? Quests(line, string.Empty) : default;

    /// <param name="last">What to say about the place if it is only one.</param>
    private static (string Words, Location? Place) Quests(QuestLine line, string last)
    {
        var place = line.Place == null ? string.Empty : $"{line.Place} ›";
        var words = line.Left > 1 ? $"{Words.Number((uint)line.Left)} quests to go. Next: {line.Next}{(place.Length > 0 ? $", {place}" : string.Empty)}"
            : place.Length > 0 ? last + place : last.TrimEnd(' ', ':');
        return line.Left == 1 && place.Length == 0 && last.StartsWith("It ", StringComparison.Ordinal) ? default : (words, line.Place);
    }
}
