using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Interface.Utility.Raii;
using TailorsErrands.Errands;
using TailorsErrands.Looks;
using TailorsErrands.Pages;
using TailorsErrands.Ways;

namespace TailorsErrands.Windows;

/// <summary>What is left to do for a look, the easiest first. Takes the place of the pieces next to the card.</summary>
public sealed class ErrandView(Stage stage, Session session, WayBook book, Guidepost guidepost, NeedView needs, RunView runs)
{
    private const float Left = 578, Top = 364, Width = 462, Height = 546; // where the pieces are, too
    private const float Side = 40, Indent = 56; // of a symbol, and of the words next to it
    private const uint Bags = 2, SummoningBell = 60425;
    private const string Use = "Use it", Free = "free";

    private readonly ErrandPlan plan = session.Plan;
    private readonly PieceFacts pieces = session.Pieces;

    // What the player clicked in this frame.
    private (LookPiece Piece, uint Item)? asked;
    private Gain? chosen;

    /// <returns>Whether the player put another piece into the look.</returns>
    public bool Draw(Look look)
    {
        this.plan.Plan(look);
        (this.asked, this.chosen) = (null, null);
        stage.List($"errands {look.Added.Ticks}", Left, Top, Width, Height, this.DrawAll);
        if (this.asked is { } about)
            session.Trail.Open(look, about.Piece, about.Item);
        if (this.chosen is not { } gain)
            return false;
        this.plan.Use(gain);
        return true;
    }

    private float DrawAll(float x, float y, float end)
    {
        if (this.plan.Trouble is { Length: > 0 } trouble)
            return stage.Write(trouble, Style.Field, Ink.Soft, x + 4, y + 26, end);
        if (this.plan.NeverRead is { Length: > 0 } never)
            y = stage.State(new State(new Sign(Mark.Wait), never, Tone.Soft), x + 4, y + 24, end) - 12;

        foreach (var (i, errand) in this.plan.Errands.Index())
        {
            using var id = ImRaii.PushId(i);
            if (i == 0 || this.plan.Errands[i - 1].Turn != errand.Turn)
            {
                stage.Write(ErrandPlan.HeadingFor(errand.Turn), Style.Title, Ink.Dark, x + 4, y + 26);
                y += 36;
            }
            else
            {
                stage.Wide("line", x + 2, y - 6, end - x - 2, 30);
            }

            y = this.DrawErrand(errand, this.plan.NumberOf(errand) is > 0 and var number ? $"{number}. " : string.Empty, x, y, end) + 2;
        }

        return this.DrawEnd(x, y, end);
    }

    /// <returns>Where the next one starts.</returns>
    private float DrawErrand(Errand errand, string number, float x, float y, float end)
    {
        float left = x + Indent, middle = y + 22, right = runs.DrawButton(this.plan.Look!, errand, end, middle);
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
            stage.Part(Stage.NameOf(Mark.Missing), x + 6, y + 6);
        else
            stage.Symbol(way?.Icon ?? (errand.Kind == ErrandKind.Fetch ? SummoningBell : Bags), x + 4, y + 4, Side);
        var baseline = stage.Write(number + errand.Title, Style.Status, errand.Turn is Turn.Closed or Turn.Never ? Ink.Soft : Ink.Dark, left, y + 22, right) - 3;
        if (errand.Place != null)
            baseline = stage.Write(ErrandPlan.PlaceOf(errand), Style.Detail, Ink.Dark, left, baseline, EndAt(baseline));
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
            baseline = stage.State(this.plan.StateOf(errand, cost), left, baseline + 2, end) + 3;
        if (this.plan.MaterialsOf(errand) is { Length: > 0 } materials)
            baseline = stage.Write(materials, Style.Detail, Ink.Soft, left, baseline, end);
        foreach (var need in errand.Needs)
            baseline = needs.Draw(need, left, baseline, end);
        if (way != null)
            baseline = needs.DrawQuests(way, left, baseline, end);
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
            stage.Icon(this.pieces.Shown(PieceKind.Gear, price.Item).Icon, end - 23, y + 10, 21);
            right -= 8;
        }
        else if (ErrandPlan.IsFree(errand, gain))
        {
            // Without this it looks as if the price was forgotten.
            right = end - 4 - stage.WidthOf(Free, Style.Detail);
            stage.Write(Free, Style.Detail, Ink.Soft, right, y + 26);
            right -= 8;
        }

        var (name, icon) = this.plan.Shown(gain);
        var about = this.plan.About(gain);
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

    private float DrawEnd(float x, float y, float end)
    {
        if (this.plan.Errands.Count == 0)
            y = stage.Write("There is nothing left to get for this look.", Style.Status, Ink.Dark, x + 4, y + 26, end) - 14;
        else
            stage.Wide("line", x + 2, y - 6, end - x - 2, 30);
        if (this.plan.UnseenDyes is { Length: > 0 } unseen)
            y = stage.State(new State(new Sign(Mark.Wait), unseen, Tone.Soft), x + 4, y + 22, end) - 14;
        return stage.Write(this.plan.End, Style.Detail, Ink.Soft, x + 4, y + 22, end) - 10;
    }
}
