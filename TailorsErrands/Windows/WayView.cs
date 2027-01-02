using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using TailorsErrands.Looks;
using TailorsErrands.Owned;
using TailorsErrands.Pages;
using TailorsErrands.Ways;

namespace TailorsErrands.Windows;

/// <summary>Every way to get a piece of a look, and other pieces that look the same. Takes the place of the pieces next to the card.</summary>
public sealed class WayView(Stage stage, WayTrail trail, PieceFacts pieces, WayBook book, Guidepost guidepost, NeedView needs, Session session, RunView runs)
{
    private const float Left = 578, Right = 1040, Top = 384, Bottom = 910;
    private const float Side = 40, Indent = 56; // of an icon, and of the words next to it
    private const string Use = "Use it";

    // What the player clicked in this frame, 0 for nothing.
    private uint next;
    private uint chosen;

    /// <summary>The line above the page.</summary>
    public void DrawHeading(float x, float middle)
    {
        if (stage.Button(trail.IsStart ? "‹ Look" : "‹ Back", true, ref x, middle))
            trail.Back();
        stage.Write("How to get it", Style.Title, Ink.Dark, x + 10, middle + 7);
    }

    /// <returns>Whether the player put another piece into the look.</returns>
    public bool Draw()
    {
        this.next = this.chosen = 0;
        this.DrawSubject();
        stage.List($"ways {trail.Item}", Left, Top, Right - Left, Bottom - Top, (x, y, end) => this.DrawWays(trail.Item, x, y + 4, end));
        if (this.next != 0)
            trail.GoOn(this.next);
        if (this.chosen == 0)
            return false;
        trail.Use(this.chosen);
        return true;
    }

    // The piece, or what the player went on to.
    private void DrawSubject()
    {
        const float Icon = 48, Words = Left + Icon + 18;
        var (name, icon) = trail.Shown;
        var end = Right - 6;
        if (trail.Alike.Contains(trail.Item))
            end = this.DrawUse(trail.Item, true, end, 346) - 8;
        stage.Icon(icon, Left + 4, 322, Icon);
        stage.Write(stage.Fit(name, Style.Status, end - Words), Style.Status, Ink.Dark, Words, 341);
        if (trail.State is { } known)
        {
            stage.State(known, Words, 365, end, true);
            if (stage.Fit(known.Words, Style.Detail, end - Words - 30) != known.Words && stage.Points(Words, 346, end - Words, 26))
                stage.Tooltip(known.Words);
        }

        stage.Wide("line", Left + 2, 376, Right - Left - 8, 30);
    }

    private float DrawWays(uint item, float x, float y, float end)
    {
        if (book.Finder is not { } finder)
            return stage.Write(book.Failed ? "Could not read how to get things. The game may have been updated." : "Looking it up...", Style.Field, Ink.Soft, x + 4, y + 26, end);

        // A piece the player already has is easier than any way.
        if (trail.OwnsLike)
        {
            y = this.DrawAlike(x, y, end) + 8;
            stage.Write("Or get this one", Style.Title, Ink.Dark, x + 4, y + 26);
            y += 36;
        }

        if (trail.About is { Length: > 0 } about)
            y = stage.Write(about, Style.Detail, Ink.Soft, x + 4, y + 22, end) - 12;

        var options = book.Of(item);
        if (options.Count == 0)
        {
            y = stage.Write(finder.IsGone(item) ? "Nobody can get it any more." : "No way to get it is known.", Style.Status, Ink.Dark, x + 4, y + 26, end);
            y = stage.Write(finder.IsGone(item) ? "It was only there for a time." : "It may be from an old event, season or patch.", Style.Detail, Ink.Soft, x + 4, y - 3, end) - 8;
        }

        for (var i = 0; i < options.Count; i++)
        {
            using var id = ImRaii.PushId(i);
            if (i > 0)
                this.DrawLine(x, y, end);
            y = this.DrawOption(finder, options[i], x, y, end);
        }

        return trail is { IsPiece: true, OwnsLike: false, Alike.Count: > 0 } ? this.DrawAlike(x, y + 8, end) : y;
    }

    /// <returns>Where the next one starts.</returns>
    private float DrawOption(WayFinder finder, Option option, float x, float y, float end)
    {
        var (way, reach) = (option.Way, option.Reach);
        var place = book.Judge!.PlacesFor([way])[0];
        float left = x + Indent, middle = y + 22, right = runs.DrawButton(session.Open!, session.Runs.ErrandFor(trail.Item, trail.Piece, option, place), end, middle);
        if (guidepost.ButtonFor(way, place, reach) is ({ Length: > 0 } label, var press))
        {
            right -= stage.WidthOfSmallButton(label);
            var at = right;
            if (stage.SmallButton(label, false, ref at, middle))
                press();
            right -= 5;
        }

        if (right < end)
            right -= 3;

        if (way.Container != 0)
            stage.Icon(way.Icon, x + 4, y + 4, Side);
        else
            stage.Symbol(way.Icon, x + 4, y + 4, Side);
        var baseline = stage.Write(way.Title, Style.Status, reach == Reach.Closed ? Ink.Soft : Ink.Dark, left, y + 22, right) - 3;
        foreach (var note in way.Notes)
            baseline = stage.Write(note, Style.Detail, Ink.Soft, left, baseline, EndAt(baseline));
        if (way is { IsMarket: true, IsSoldOut: false })
            baseline = stage.Write(guidepost.AboutPrices(way.World != 0, false), Style.Detail, Ink.Soft, left, baseline, EndAt(baseline));
        if (way.Materials)
            baseline = this.DrawMaterials(way.Prices, left, baseline + 2);
        else
            baseline = this.DrawPrices(finder, way.Prices, left, baseline, EndAt(baseline));
        if (place != null)
            baseline = this.DrawPlace(place, way.Places, left, baseline, EndAt(baseline));
        foreach (var need in way.Needs)
            baseline = needs.Draw(need, left, baseline, end);
        if (reach != Reach.Closed && place != null && book.Has(place.Visit) == false)
            baseline = needs.Draw(place.Visit, left, baseline, end);
        if (reach != Reach.Closed)
            baseline = needs.DrawQuests(way, left, baseline, end);
        baseline = this.DrawOthers(WayTrail.InsteadOf(option), left, baseline, end);

        // How to get what it comes in. A click tells more about it.
        if (way.Container != 0)
        {
            if (pieces.Find(PieceKind.Gear, way.Container) is { Having: > Having.Missing } known)
                baseline = stage.Signed(PieceFacts.MarkOf(Having.WithYou), $"You have it: {char.ToLowerInvariant(known.Where[0])}{known.Where[1..]}", Ink.Dark, left, baseline, end);
            var inner = book.Inside(way);
            foreach (var one in inner.Take(inner.Count > 4 ? 3 : 4))
                baseline = stage.Signed(PieceFacts.SignOf(one.Way), one.Reach == Reach.Closed ? book.Judge.ClosedBy(one.Way) : book.InShort(one), one.Reach == Reach.Open ? Ink.Dark : Ink.Soft, left, baseline, end);
            if (inner.Count > 4)
                baseline = stage.Write($"and {inner.Count - 3} more ways", Style.Detail, Ink.Soft, left + 29, baseline, end);
        }

        var bottom = MathF.Max(baseline - 6, y + Side + 14);
        if (way.Container != 0)
            this.GoOn(way.Container, x, y, end - x, bottom - y - 2);
        return bottom;

        // The lines next to the button are shorter.
        float EndAt(float line) => line - 19 < middle + 20 ? right : end;
    }

    private float DrawPrices(WayFinder finder, IReadOnlyList<Price> prices, float left, float baseline, float end)
    {
        foreach (var price in prices)
        {
            // Some prices have to be earned first.
            var canGoOn = !finder.IsCurrency(price.Item);
            var words = finder.InWords(price) + (canGoOn ? " ›" : string.Empty);
            var after = stage.Signed(new Sign(Mark.None, pieces.Shown(PieceKind.Gear, price.Item).Icon, true), words, Ink.Dark, left, baseline + 2, end);
            if (canGoOn)
                this.GoOn(price.Item, left - 4, baseline - 19, MathF.Min(end - left + 4, stage.WidthOf(words, Style.Detail) + 40), after - baseline + 2);
            baseline = after + 3;
        }

        return baseline;
    }

    // Side by side, because there can be many.
    private float DrawMaterials(IReadOnlyList<Price> materials, float left, float baseline)
    {
        const float Icon = 30, Step = 49;
        foreach (var (i, material) in materials.Index())
        {
            var (name, icon) = pieces.Shown(PieceKind.Gear, material.Item);
            float x = left + (i * Step), y = baseline - 16;
            stage.Icon(icon, x, y, Icon);
            stage.Write($"{material.Count}", Style.Detail, Ink.Dark, x + Icon + 3, y + 21);
            if (stage.Points(x, y, Step - 4, Icon))
                stage.Tooltip($"{material.Count} × {name}{(pieces.Find(PieceKind.Gear, material.Item) is { Having: > Having.Missing } known ? $"\nYou have some: {char.ToLowerInvariant(known.Where[0])}{known.Where[1..]}" : string.Empty)}");
        }

        return baseline + (materials.Count > 0 ? 38 : 0);
    }

    private float DrawPlace(Location best, IReadOnlyList<Location> places, float left, float baseline, float end)
    {
        const int Most = 12;
        var after = stage.Write($"{best}{(places.Count > 1 ? $" and {places.Count - 1} more" : string.Empty)}", Style.Detail, Ink.Dark, left, baseline, end);
        if (places.Count > 1 && stage.Points(left, baseline - 18, end - left, after - baseline))
            stage.Tooltip(string.Join("\n", places.Take(Most)) + (places.Count > Most ? $"\nand {places.Count - Most} more" : string.Empty));
        return after;
    }

    // The same for somebody who did something else instead.
    private float DrawOthers(List<string> instead, float left, float baseline, float end)
    {
        if (instead.Count == 0)
            return baseline;
        var after = stage.Write(instead.Count == 1 ? $"Or: {instead[0]}" : $"Or one of {instead.Count} other conditions", Style.Detail, Ink.Soft, left + 29, baseline, end);
        if (instead.Count > 1 && stage.Points(left, baseline - 19, end - left, after - baseline))
            stage.Tooltip(string.Join("\n", instead));
        return after;
    }

    private float DrawAlike(float x, float y, float end)
    {
        const int Most = 20;
        stage.Write("Looks the same", Style.Title, Ink.Dark, x + 4, y + 26);
        y += 36;
        foreach (var (i, other) in trail.Alike.Take(Most).Index())
        {
            using var id = ImRaii.PushId((int)other);
            if (i > 0)
                this.DrawLine(x, y, end);
            var (name, icon) = pieces.Shown(PieceKind.Gear, other);
            var owned = pieces.Find(PieceKind.Gear, other) is { Having: > Having.Missing };
            var left = x + Indent;
            var right = this.DrawUse(other, owned, end, y + 22) - 8;
            stage.Icon(icon, x + 4, y + 4, Side);
            stage.Write(stage.Fit(name, Style.Status, right - left), Style.Status, Ink.Dark, left, y + 22);
            var baseline = y + 46;
            if (pieces.Belongings != null)
                baseline = stage.State(pieces.StateOf(PieceKind.Gear, other, 0), left, baseline, right);
            if (trail.LackOf(other) is { Length: > 0 } lack)
                baseline = stage.Write(lack, Style.Detail, Ink.Warning, left, baseline, end);
            var bottom = MathF.Max(baseline - 6, y + Side + 14);
            this.GoOn(other, x, y, end - x, bottom - y - 2);
            y = bottom;
        }

        return trail.Alike.Count > Most ? stage.Write($"And {trail.Alike.Count - Most} more.", Style.Detail, Ink.Soft, x + 4, y + 22, end) - 8 : y;
    }

    /// <returns>Where the button starts.</returns>
    private float DrawUse(uint item, bool important, float end, float middle)
    {
        var start = end - stage.WidthOfSmallButton(Use);
        var at = start;
        if (stage.SmallButton(Use, important, ref at, middle))
            this.chosen = item;
        if (ImGui.IsItemHovered())
            stage.Tooltip("Puts this one into the look instead.\nThe dyes stay as they are.");
        return start;
    }

    // Leads to the page about something else.
    private void GoOn(uint item, float x, float y, float width, float height)
    {
        var (clicked, hovered, _) = stage.Area($"to {item}", x, y, width, height);
        if (hovered)
            stage.Glow(new Vector2(x, y), new Vector2(x + width, y + height), 8);
        if (clicked)
            this.next = item;
    }

    private void DrawLine(float x, float y, float end) => stage.Wide("line", x + 2, y - 6, end - x - 2, 30);
}
