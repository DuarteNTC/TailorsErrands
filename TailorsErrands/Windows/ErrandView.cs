using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using Dalamud.Interface.Utility.Raii;
using TailorsErrands.Errands;
using TailorsErrands.Looks;
using TailorsErrands.Owned;
using TailorsErrands.Ways;

namespace TailorsErrands.Windows;

/// <summary>What is left to do for a look, the easiest first. Takes the place of the pieces next to the card.</summary>
public sealed class ErrandView(Stage stage, PieceList pieces, WayBook book, Guidepost guidepost, WayView ways, RunView runs, EnglishNames names)
{
    private const float Left = 578, Top = 364, Width = 462, Height = 546; // where the pieces are, too
    private const float Side = 40, Indent = 56; // of a symbol, and of the words next to it
    private const uint Bags = 2, SummoningBell = 60425;
    private const string Use = "Use it", Free = "free";

    private List<Errand> errands = [];
    private bool unseen; // there are pieces whose colours are not known
    private (Look? Look, int Pieces, Belongings? With, Judge? Judge) plannedFor;
    private Look? failedFor;
    private double took; // milliseconds

    // What the player clicked in this frame.
    private (LookPiece Piece, uint Item)? asked;
    private Gain? chosen;

    /// <summary>How many errands there are for a look. Null while that is not known.</summary>
    public int? Count(Look look)
    {
        this.Plan(look);
        return this.plannedFor is { With: not null, Judge: not null } && this.failedFor != look ? this.errands.Count(errand => errand.Turn != Turn.Never) : null;
    }

    /// <summary>Writes the plan to the log, because it is hard to tell from a picture what was known.</summary>
    public void Report(Look look)
        => Plugin.Log.Information("Errands for {Look}, planned in {Time:0.0} ms: {Errands}", look.Title, this.took,
            string.Join("; ", this.errands.Select(errand => $"{errand.Turn} {errand.Title}{(errand.Place == null ? "" : $" @ {errand.Place.Zone}")} [{string.Join(", ", errand.Gains.Select(gain => $"{gain.Count}x{gain.Item}"))}]")));

    /// <returns>Whether the player put another piece into the look.</returns>
    public bool Draw(Look look)
    {
        this.Plan(look);
        (this.asked, this.chosen) = (null, null);
        stage.List($"errands {look.Added.Ticks}", Left, Top, Width, Height, this.DrawAll);
        if (this.asked is { } about)
            ways.Open(look, about.Piece, about.Item);
        if (this.chosen is not { } gain)
            return false;
        foreach (var piece in gain.For)
            (piece.Id, piece.Name) = (gain.Item, names.Of(PieceKind.Gear, gain.Item));
        return true;
    }

    // Everything can change while the page is open, so it is planned again whenever something did.
    private void Plan(Look look)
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
        this.errands = [];
        if (wanted is not { Belongings: { } belongings, Judge: { } judge })
            return;
        try
        {
            var start = Stopwatch.GetTimestamp();
            this.errands = Planner.For(pieces.WantedFor(look, out this.unseen), judge, belongings);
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

    private float DrawAll(float x, float y, float end)
    {
        if (pieces.Belongings is not { } belongings || book.Finder == null)
        {
            var why = book.Failed ? "Could not read how to get things. The game may have been updated." : book.Finder == null ? "Looking it up..." : "Log in with a character to see what is left to do.";
            return stage.Write(why, Style.Field, Ink.Soft, x + 4, y + 26, end);
        }

        if (this.failedFor == this.plannedFor.Look)
            return stage.Write("Could not plan this look. The log of Dalamud has the reason.", Style.Field, Ink.Soft, x + 4, y + 26, end);

        // Something could be where the plugin has never looked.
        var never = belongings.Sources.Where(source => source.Freshness == Freshness.Never).Select(source => source.Title.ToLowerInvariant()).ToList();
        if (never.Count > 0 && this.errands.Count > 0)
            y = stage.Signed(new Sign("mark-wait"), $"Not seen yet: {string.Join(", ", never)}. If a piece may be there, press Sync first.", Ink.Soft, x + 4, y + 24, end) - 12;

        var number = 0;
        foreach (var (i, errand) in this.errands.Index())
        {
            using var id = ImRaii.PushId(i);
            if (i == 0 || this.errands[i - 1].Turn != errand.Turn)
            {
                stage.Write(HeadingFor(errand.Turn), Style.Title, Ink.Dark, x + 4, y + 26);
                y += 36;
            }
            else
            {
                stage.Wide("line", x + 2, y - 6, end - x - 2, 30);
            }

            if (errand.Turn is Turn.Now or Turn.Later)
                number++;
            y = this.DrawErrand(errand, errand.Turn is Turn.Now or Turn.Later ? $"{number}. " : string.Empty, x, y, end) + 2;
        }

        return this.DrawEnd(x, y, end);
    }

    private static string HeadingFor(Turn turn) => turn switch
    {
        Turn.Now => "You can do this now",
        Turn.Later => "Something is missing first",
        Turn.Closed => "Not at this time",
        Turn.Paid => "Only for real money",
        _ => "Out of reach",
    };

    /// <returns>Where the next one starts.</returns>
    private float DrawErrand(Errand errand, string number, float x, float y, float end)
    {
        float left = x + Indent, middle = y + 22, right = runs.DrawButton(this.plannedFor.Look!, errand, end, middle);
        var way = errand.Way;
        if (way != null && guidepost.ButtonFor(way, errand.Place, errand.Turn switch { Turn.Closed or Turn.Never => Reach.Closed, _ => book.Judge!.ReachOf(way) }) is ({ Length: > 0 } label, var press))
        {
            right -= stage.WidthOfSmallButton(label);
            var at = right;
            if (stage.SmallButton(label, false, ref at, middle))
                press();
            right -= 5;
        }

        if (right < end)
            right -= 3;

        if (way == null && errand.Turn == Turn.Never)
            stage.Part("mark-none", x + 6, y + 6);
        else
            stage.Symbol(way?.Icon ?? (errand.Kind == ErrandKind.Fetch ? SummoningBell : Bags), x + 4, y + 4, Side);
        var baseline = stage.Write(number + errand.Title, Style.Status, errand.Turn is Turn.Closed or Turn.Never ? Ink.Soft : Ink.Dark, left, y + 22, right) - 3;
        if (errand.Place is { } place)
            baseline = stage.Write(errand.Title.EndsWith(place.Person, StringComparison.Ordinal) ? (place with { Person = string.Empty }).ToString() : place.ToString(), Style.Detail, Ink.Dark, left, baseline, EndAt(baseline));
        foreach (var note in errand.Notes)
            baseline = stage.Write(note, Style.Detail, Ink.Soft, left, baseline, EndAt(baseline));
        if (way is { IsMarket: true, IsSoldOut: false })
        {
            foreach (var isKnown in errand.Gains.Select(gain => gain.Prices.Count > 0).Distinct())
                baseline = stage.Write(guidepost.AboutPrices(isKnown, errand.Gains.Count > 1), Style.Detail, Ink.Soft, left, baseline, EndAt(baseline));
        }

        var row = MathF.Max(baseline - 14, y + 34);
        foreach (var (i, gain) in errand.Gains.Index())
        {
            using var id = ImRaii.PushId(i);
            row = this.DrawGain(errand, gain, left, row, end);
        }

        baseline = row + 21;
        foreach (var cost in errand.Costs)
            baseline = this.DrawCost(cost, errand.Gains.Count(gain => gain.Prices.Any(price => price.Item == cost.Price.Item)) > 1, left, baseline, end);
        if (way is { Materials: true })
            baseline = stage.Write($"You have {way.Prices.Count(price => book.Judge!.CountOf(price.Item) >= price.Count)} of its {way.Prices.Count} materials", Style.Detail, Ink.Soft, left, baseline, end);
        foreach (var need in errand.Needs)
            baseline = guidepost.DrawNeed(need, left, baseline, end);
        if (way != null && book.Judge!.QuestsTo(way.Quest) is { Left: > 1 } line)
            baseline = guidepost.DrawQuests(line, string.Empty, left - 29, baseline, end);
        return MathF.Max(baseline - 8, y + Side + 14);

        // The lines next to the button are shorter.
        float EndAt(float line) => line - 19 < middle + 20 ? right : end;
    }

    /// <summary>One thing an errand brings. A click tells more about it.</summary>
    /// <returns>Where the next one starts.</returns>
    private float DrawGain(Errand errand, Gain gain, float left, float y, float end)
    {
        const float Icon = 34, Gap = 9;
        float words = left + Icon + Gap, right = end;
        if (errand.Kind == ErrandKind.Swap)
        {
            right = end - stage.WidthOfSmallButton(Use);
            var at = right;
            if (stage.SmallButton(Use, true, ref at, y + 21))
                this.chosen = gain;
            right -= 8;
        }
        else if (errand.Gains.Count > 1 && gain.Prices is [var price])
        {
            // The number and the sign of the money. The sum below has the name.
            var amount = Words.Number(price.Count);
            right = end - 28 - stage.WidthOf(amount, Style.Detail);
            stage.Write(amount, Style.Detail, Ink.Soft, right, y + 26);
            stage.Icon(pieces.Shown(PieceKind.Gear, price.Item).Icon, end - 23, y + 10, 21);
            right -= 8;
        }
        else if (gain.Prices.Count == 0 && errand.Way?.Kind is WayKind.Vendor or WayKind.GrandCompany or WayKind.Exchange or WayKind.Upgrade)
        {
            // Without this it looks as if the price was forgotten.
            right = end - 4 - stage.WidthOf(Free, Style.Detail);
            stage.Write(Free, Style.Detail, Ink.Soft, right, y + 26);
            right -= 8;
        }

        var (name, icon) = this.Shown(gain);
        var about = this.About(errand, gain);
        var lines = stage.Wrap(name, Style.Detail, right - words).Select(line => (Line: line, Colour: Ink.Dark)).ToList();
        if (about.Length > 0)
            lines.AddRange(stage.Wrap(about, Style.Detail, right - words).Select(line => (line, Ink.Soft)));
        var bottom = y + MathF.Max(Icon + 8, 4 + (22 * lines.Count));
        if (errand.Kind != ErrandKind.Swap && gain.For[0].Kind != PieceKind.Unknown)
        {
            var (clicked, hovered, _) = stage.Area("gain", left - 4, y, end - left + 4, bottom - y);
            if (hovered)
                stage.Glow(new Vector2(left - 4, y), new Vector2(end, bottom), 8);
            if (clicked)
                this.asked = (gain.For[0], gain.Item);
        }

        stage.Icon(icon, left, y + 4, Icon);
        foreach (var (i, (line, colour)) in lines.Index())
            stage.Write(line, Style.Detail, colour, words, y + (lines.Count > 1 ? 18 : 27) + (22 * i));
        return bottom;
    }

    // What it has to do with the look, if that is not clear from its name.
    private string About(Errand errand, Gain gain)
    {
        var others = gain.For.Where(piece => pieces.ItemOf(piece.Kind, piece.Id) != gain.Item).Select(piece => pieces.Shown(piece).Name).Distinct().ToList();
        var said = new List<string>();
        if (gain.Where.Length > 0)
            said.Add(gain.Where.Replace("Use the item that unlocks it: ", string.Empty, StringComparison.Ordinal));
        if (others.Count > 0 && gain.Item != 0)
            said.Add(gain.For.Any(piece => piece.Kind == PieceKind.Gear && book.Finder!.LikeIt(piece.Id).Contains(gain.Item)) ? $"looks the same as {others[0]}" : $"for {Together(others)}");
        if (gain.Chance < 100)
            said.Add(Words.Chance(gain.Chance).ToLowerInvariant());
        var about = string.Join(", ", said);
        return about.Length == 0 ? about : char.ToUpperInvariant(about[0]) + about[1..];

        static string Together(List<string> all) => all.Count switch
        {
            1 => all[0],
            <= 3 => $"{string.Join(", ", all.SkipLast(1))} and {all[^1]}",
            _ => $"{all[0]}, {all[1]} and {all.Count - 2} more",
        };
    }

    // The name of a piece can differ from the one of the item that unlocks it.
    private (string Name, uint Icon) Shown(Gain gain)
    {
        var (name, icon) = gain.Item == 0 || pieces.ItemOf(gain.For[0].Kind, gain.For[0].Id) == gain.Item ? pieces.Shown(gain.For[0]) : pieces.Shown(PieceKind.Gear, gain.Item);
        return (gain.Count > 1 ? $"{gain.Count} × {name}" : name, icon);
    }

    private float DrawCost(Cost cost, bool isSum, float left, float baseline, float end)
    {
        var judge = book.Judge!;
        var from = cost.From != 0 ? this.errands.FindIndex(errand => errand.Gains.Any(gain => gain.Item == cost.From)) + 1 : 0;
        var have = from > 0 ? $"from errand {from}" : cost.Have == 0 ? "you have none" : $"you have {Words.Number(cost.Have)}{(cost.Have < judge.CountOf(cost.Price.Item) ? " left" : string.Empty)}";
        var words = $"{judge.Finder.InWords(cost.Price)}{(isSum ? " in all" : string.Empty)}, {have}";
        return stage.Signed(new Sign(string.Empty, pieces.Shown(PieceKind.Gear, cost.Price.Item).Icon, true), words, cost.IsEnough ? Ink.Dark : Ink.Warning, left, baseline + 2, end) + 3;
    }

    private float DrawEnd(float x, float y, float end)
    {
        if (this.errands.Count == 0)
            y = stage.Write("There is nothing left to get for this look.", Style.Status, Ink.Dark, x + 4, y + 26, end) - 14;
        else
            stage.Wide("line", x + 2, y - 6, end - x - 2, 30);
        if (this.unseen)
            y = stage.Signed(new Sign("mark-wait"), "Open the glamour dresser to see whether the pieces in there need a dye.", Ink.Soft, x + 4, y + 22, end) - 14;
        return stage.Write($"{(this.errands.Count == 0 ? "Press" : "Once you have everything, press")} Craft glamour plate to put it together.", Style.Detail, Ink.Soft, x + 4, y + 22, end) - 10;
    }
}
