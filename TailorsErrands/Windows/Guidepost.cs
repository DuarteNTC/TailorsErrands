using System;
using Dalamud.Utility;
using TailorsErrands.Ways;

namespace TailorsErrands.Windows;

/// <summary>What every page about ways has: the button that helps the most with one, and what has to be done before it.</summary>
public sealed class Guidepost(Stage stage, WayBook book, IGuide guide)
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

    /// <summary>Writes whether something is done or reached, and what is left to do for it.</summary>
    /// <returns>The next line.</returns>
    public float DrawNeed(Need need, float left, float baseline, float end)
    {
        var (mark, words, colour) = book.Has(need) switch
        {
            true => ("mark-good", need.Met, Ink.Good),
            false => ("mark-none", need.Missing, need.Final ? Ink.Warning : Ink.Dark),
            _ => ("mark-wait", need.Missing, Ink.Soft),
        };
        if (words.Length == 0)
            return baseline;
        var after = stage.Signed(new Sign(mark), words, colour, left, baseline, end);
        if (mark == "mark-wait" && need.Kind == NeedKind.Achievement && stage.Points(left, baseline - 19, end - left, after - baseline))
            stage.Tooltip("The game only knows after you opened your achievements once.");
        return mark == "mark-none" && !need.Final && book.Judge?.QuestsFor(need) is { } line
            ? this.DrawQuests(line, line.Left > 1 ? string.Empty : need.Kind == NeedKind.Quest ? "It starts with " : $"The quest {line.Next} opens it: ", left, after, end) : after;
    }

    /// <summary>Writes how many quests are left, and where the next one is. A click shows that on the map.</summary>
    /// <param name="last">What to say about the place if it is only one.</param>
    /// <returns>The next line.</returns>
    public float DrawQuests(QuestLine line, string last, float left, float baseline, float end)
    {
        const float Indent = 29;
        var place = line.Place == null ? string.Empty : $"{line.Place} ›";
        var words = line.Left > 1 ? $"{Words.Number((uint)line.Left)} quests to go. Next: {line.Next}{(place.Length > 0 ? $", {place}" : string.Empty)}"
            : place.Length > 0 ? last + place : last.TrimEnd(' ', ':');
        if (words.Length == 0 || (line.Left == 1 && place.Length == 0 && last.StartsWith("It ", StringComparison.Ordinal)))
            return baseline;
        var after = stage.Write(words, Style.Detail, Ink.Soft, left + Indent, baseline, end);
        if (line.Place == null)
            return after;
        float top = baseline - 19, height = after - baseline;
        var (clicked, hovered, _) = stage.Area($"quest {line.Next}", left + Indent - 4, top, end - left - Indent + 4, height);
        if (hovered)
            stage.Glow(new(left + Indent - 4, top), new(end, top + height), 8);
        if (clicked)
            guide.ShowOnMap(line.Place);
        return after;
    }
}
