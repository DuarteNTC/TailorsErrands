using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using TailorsErrands.Errands;
using TailorsErrands.Looks;
using TailorsErrands.Owned;
using TailorsErrands.Ways;

namespace TailorsErrands.Pages;

/// <summary>What is left to do for a look, the easiest first, and the words for it.</summary>
public sealed class ErrandPlan(PieceFacts pieces, WayBook book, EnglishNames names)
{
    private bool unseen; // there are pieces whose colours are not known
    private (Look? Look, int Pieces, Belongings? With, Judge? Judge) plannedFor;
    private Look? failedFor;
    private double took; // milliseconds

    public IReadOnlyList<Errand> Errands { get; private set; } = [];

    /// <summary>The look the plan is for.</summary>
    public Look? Look => this.plannedFor.Look;

    /// <summary>Why there is no plan. Empty if there is one.</summary>
    public string Trouble => pieces.Belongings == null || book.Finder == null
        ? book.Failed ? "Could not read how to get things. The game may have been updated." : book.Finder == null ? "Looking it up..." : "Log in with a character to see what is left to do."
        : this.failedFor == this.plannedFor.Look ? "Could not plan this look. The log of Dalamud has the reason." : string.Empty;

    /// <summary>Something could be where the plugin has never looked. Empty if it looked everywhere.</summary>
    public string NeverRead
    {
        get
        {
            var never = pieces.Belongings?.Sources.Where(source => source.Freshness == Freshness.Never).Select(source => source.Title.ToLowerInvariant()).ToList() ?? [];
            return never.Count > 0 && this.Errands.Count > 0 ? $"Not seen yet: {string.Join(", ", never)}. If a piece may be there, press Sync first." : string.Empty;
        }
    }

    /// <summary>What to do at the end.</summary>
    public string End => $"{(this.Errands.Count == 0 ? "Press" : "Once you have everything, press")} Craft glamour plate to put it together.";

    /// <summary>Empty if it is known for every piece.</summary>
    public string UnseenDyes => this.unseen ? "Open the glamour dresser to see whether the pieces in there need a dye." : string.Empty;

    /// <summary>What all errands cost together that can be done at some time, in gil.</summary>
    public long Gil => this.Errands.Where(errand => errand.Turn <= Turn.Later).SelectMany(errand => errand.Costs).Where(cost => cost.Price.Item == Price.Gil).Sum(cost => (long)cost.Price.Count);

    public static string HeadingFor(Turn turn) => turn switch
    {
        Turn.Now => "You can do this now",
        Turn.Later => "Something is missing first",
        Turn.Closed => "Not at this time",
        Turn.Paid => "Only for real money",
        _ => "Out of reach",
    };

    /// <summary>Only those that can be done are counted. 0 for the others.</summary>
    public int NumberOf(Errand errand) => errand.Turn <= Turn.Later ? this.Errands.TakeWhile(other => other != errand).Count(other => other.Turn <= Turn.Later) + 1 : 0;

    /// <summary>How many errands there are for a look. Null while that is not known.</summary>
    public int? Count(Look look)
    {
        this.Plan(look);
        return this.plannedFor is { With: not null, Judge: not null } && this.failedFor != look ? this.Errands.Count(errand => errand.Turn != Turn.Never) : null;
    }

    /// <summary>Writes the plan to the log, because it is hard to tell from a picture what was known.</summary>
    public void Report(Look look)
        => Plugin.Log.Information("Errands for {Look}, planned in {Time:0.0} ms: {Errands}", look.Title, this.took,
            string.Join("; ", this.Errands.Select(errand => $"{errand.Turn} {errand.Title}{(errand.Place == null ? "" : $" @ {errand.Place.Zone}")} [{string.Join(", ", errand.Gains.Select(gain => $"{gain.Count}x{gain.Item}"))}]")));

    /// <summary>Everything can change while the page is open, so it is planned again whenever something did.</summary>
    public void Plan(Look look)
    {
        var made = new HashCode();
        foreach (var piece in look.Kept())
        {
            made.Add((piece.Kind, piece.Id));
            piece.Dyes.ForEach(made.Add);
        }

        var wanted = (look, made.ToHashCode(), pieces.Belongings, book.Judge);
        if (this.plannedFor == wanted)
            return;
        this.plannedFor = wanted;
        this.Errands = [];
        if (wanted is not { Belongings: { } belongings, Judge: { } judge })
            return;
        try
        {
            var start = Stopwatch.GetTimestamp();
            this.Errands = Planner.For(pieces.WantedFor(look, out this.unseen), judge, belongings);
            this.took = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            this.failedFor = null;
        }
        catch (Exception ex)
        {
            if (this.failedFor != look) // once is enough
                Plugin.Log.Error(ex, "Could not plan the errands for {Look}", look.Title);
            this.failedFor = look;
        }
    }

    /// <summary>Puts what an errand found into the look, in place of the pieces it is for.</summary>
    public void Use(Gain gain)
    {
        foreach (var piece in gain.For)
            (piece.Id, piece.Name) = (gain.Item, names.Of(PieceKind.Gear, gain.Item));
    }

    /// <summary>Where to go, without the person if the title has the name already.</summary>
    public static string PlaceOf(Errand errand) => errand.Place is not { } place ? string.Empty
        : errand.Title.EndsWith(place.Person, StringComparison.Ordinal) ? (place with { Person = string.Empty }).ToString() : place.ToString();

    /// <summary>It would look as if the price was forgotten.</summary>
    public static bool IsFree(Errand errand, Gain gain)
        => gain.Prices.Count == 0 && errand.Way?.Kind is WayKind.Vendor or WayKind.GrandCompany or WayKind.Exchange or WayKind.Upgrade;

    /// <summary>What it has to do with the look, if that is not clear from its name.</summary>
    public string About(Gain gain)
    {
        var others = gain.For.Where(piece => pieces.ItemOf(piece.Kind, piece.Id) != gain.Item).Select(piece => pieces.Shown(piece).Name).Distinct().ToList();
        var said = new List<string>();
        if (gain.Where.Length > 0)
            said.Add(gain.Where.Replace("Use the item that unlocks it: ", string.Empty, StringComparison.Ordinal));
        if (others.Count > 0 && gain.Item != 0)
            said.Add(gain.For.Any(piece => piece.Kind == PieceKind.Gear && book.Finder!.LikeIt(piece.Id).Contains(gain.Item)) ? $"looks the same as {others[0]}" : $"for {Together(others)}");
        if (gain.Chance < 100)
            said.Add(Words.Chance(gain.Chance).ToLowerInvariant());
        return Words.First(string.Join(", ", said));

        static string Together(List<string> all) => all.Count switch
        {
            1 => all[0],
            <= 3 => $"{string.Join(", ", all.SkipLast(1))} and {all[^1]}",
            _ => $"{all[0]}, {all[1]} and {all.Count - 2} more",
        };
    }

    /// <summary>The name of a piece can differ from the one of the item that unlocks it.</summary>
    public (string Name, uint Icon) Shown(Gain gain)
    {
        var (name, icon) = gain.Item == 0 || pieces.ItemOf(gain.For[0].Kind, gain.For[0].Id) == gain.Item ? pieces.Shown(gain.For[0]) : pieces.Shown(PieceKind.Gear, gain.Item);
        return (gain.Count > 1 ? $"{gain.Count} × {name}" : name, icon);
    }

    /// <summary>What an errand costs, and how much of it the character has.</summary>
    public State StateOf(Errand errand, Cost cost)
    {
        var judge = book.Judge!;
        var isSum = errand.Gains.Count(gain => gain.Prices.Any(price => price.Item == cost.Price.Item)) > 1;
        var from = cost.From != 0 ? this.Errands.ToList().FindIndex(other => other.Gains.Any(gain => gain.Item == cost.From)) + 1 : 0;
        var have = from > 0 ? $"from errand {from}" : cost.Have == 0 ? "you have none" : $"you have {Words.Number(cost.Have)}{(cost.Have < judge.CountOf(cost.Price.Item) ? " left" : string.Empty)}";
        return new State(new Sign(Mark.None, pieces.Shown(PieceKind.Gear, cost.Price.Item).Icon, true), $"{judge.Finder.InWords(cost.Price)}{(isSum ? " in all" : string.Empty)}, {have}", cost.IsEnough ? Tone.Plain : Tone.Warning);
    }

    /// <summary>Empty if it is not something to make.</summary>
    public string MaterialsOf(Errand errand) => errand.Way is not { Materials: true } way ? string.Empty
        : $"You have {way.Prices.Count(price => book.Judge!.CountOf(price.Item) >= price.Count)} of its {way.Prices.Count} materials";
}
