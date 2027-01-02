using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Interface.Utility.Raii;
using TailorsErrands.Looks;
using TailorsErrands.Owned;
using TailorsErrands.Pages;
using TailorsErrands.Ways;

namespace TailorsErrands.Gallery;

/// <summary>Every way to get a piece of a look, and other pieces that look the same. The thread splits up, one end for each.</summary>
internal sealed class WaysPage(Easel easel, Session session, WayBook book, Guidepost guidepost)
{
    private const float Left = 250, Top = 90, Bottom = 696, Cards = 256; // where the cards start, next to the thread
    private const float AirX = 14, AirY = 11, Least = 104, Gap = 14; // of a card. The pieces of cloth need some room, too.
    private const string Use = "Use it", AboutUse = "Puts this one into the look instead.\nThe dyes stay as they are.";

    private readonly WayTrail trail = session.Trail;
    private readonly PieceFacts pieces = session.Pieces;
    private readonly List<(float Middle, Thing Thing, bool Works)> ends = [];

    // What the player clicked in this frame, 0 for nothing.
    private uint next;
    private uint chosen;

    private Palette Ink => easel.Ink;

    /// <summary>For the line above the page.</summary>
    public string CountWords => book.Finder == null || book.Of(this.trail.Item) is not { Count: > 0 and var many } ? string.Empty : many == 1 ? "1 way" : $"{many} ways";

    public void Draw()
    {
        this.next = this.chosen = 0;
        easel.Box(Left, Top, 1240 - Left, Bottom - Top, 0, this.Ink.Page);
        this.DrawSubject();
        easel.List($"ways {this.trail.Item}", Left, Top + 78, 1240 - Left, Bottom - Top - 78, this.DrawWays, 16);
        if (this.next != 0)
            this.trail.GoOn(this.next);
        if (this.chosen == 0)
            return;
        this.trail.Use(this.chosen);
        session.Configuration.Save();
    }

    // The piece, or what the player went on to.
    private void DrawSubject()
    {
        const float Side = 54, Words = Left + 16 + Side + 14;
        var (name, icon) = this.trail.Shown;
        var end = 1224f;
        if (this.trail.Alike.Contains(this.trail.Item))
        {
            end -= easel.WidthOfButton(Use);
            if (easel.Button(Use, Role.Primary, end, Top + 28, tooltip: AboutUse))
                this.chosen = this.trail.Item;
            end -= 12;
        }

        easel.Item(icon, Left + 16, Top + 15, Side);
        var stop = MathF.Max(easel.Line(name, Font.Bold18, this.Ink.Text, Words, Top + 31, end), Words + 190);
        if (this.trail.State is { } known)
            stop = MathF.Max(stop, Words + 24 + easel.WidthOf(easel.Fit(known.Words, Font.Text15, end - Words - 24), Font.Text15));
        if (this.trail.State is { } state)
            easel.Said(state, Words, Top + 45, end, Font.Text15);
        if (book.Finder == null || this.trail.About is not { Length: > 0 } about || end - stop < 160)
            return;
        var lines = easel.Wrap(about, Font.Italic14, end - stop - 24);
        var shown = lines.Count <= 3 ? about : string.Join(" ", lines.Take(2)) + "...";
        var height = Math.Min(3, lines.Count) * 20;
        easel.Paragraph(shown, Font.Italic14, this.Ink.Text3, stop + 24, Top + 42 - (height / 2), end);
        if (shown != about && easel.Points(stop, Top + 10, end - stop, 64))
            easel.Tooltip(about);
    }

    private float DrawWays(float x, float y, float end)
    {
        var (left, top) = (x + Cards, y);
        if (book.Finder is not { } finder)
            return easel.Paragraph(book.Failed ? "Could not read how to get things. The game may have been updated." : "Looking it up...", Font.Text16, this.Ink.Text2, x + 84, y + 20, end);

        // A piece the player already has is easier than any way.
        this.ends.Clear();
        y += 12;
        if (this.trail.OwnsLike)
        {
            y = this.DrawAlike(left, y, end) + 4;
            y = this.Heading("Or get this one", left, y);
        }

        var options = book.Of(this.trail.Item);
        if (options.Count == 0)
        {
            var isGone = finder.IsGone(this.trail.Item);
            y = this.Card(left, y, end, Thing.Form, false, string.Empty, 0, at =>
            {
                easel.Write(isGone ? "Nobody can get it any more." : "No way to get it is known.", Font.Bold16, this.Ink.Text, left + AirX, at + 10);
                return easel.Paragraph(isGone ? "It was only there for a time." : "It may be from an old event, season or patch.", Font.Text14, this.Ink.Text3, left + AirX, at + 24, end - AirX);
            });
        }

        foreach (var (i, option) in options.Index())
        {
            using var id = ImRaii.PushId(i);
            y = this.DrawOption(finder, option, left, y, end);
        }

        if (this.trail is { IsPiece: true, OwnsLike: false, Alike.Count: > 0 })
            y = this.DrawAlike(left, y, end);
        this.DrawThread(x, top);
        return y;
    }

    // From the piece at the top to every card.
    private void DrawThread(float x, float top)
    {
        if (this.ends.Count == 0)
            return;
        var last = this.ends[^1].Middle;
        var curves = this.ends.Select(end => new[] { new Curve(new(46, -8), new(46, end.Middle - top - 10), new(70, end.Middle - top), new(120, end.Middle - top)), new Curve(new(120, end.Middle - top), new(140, end.Middle - top), new(160, end.Middle - top), new(176, end.Middle - top)) }).ToList();
        foreach (var curve in curves)
            easel.Thread(curve, new Vector2(x, top), 23, this.Ink.Page);
        easel.Shaded(() => curves.ForEach(curve => easel.Thread(curve, new Vector2(x, top), 11, Vector4.One)), place => ColourAt(place.Y));
        foreach (var (i, (middle, thing, works)) in this.ends.Index())
        {
            var map = new Cloth(easel, x, middle - 60, 250, 120);
            map.Isle(new Isle(182, 60, 56, 46), 51 + (i * 3), works ? Progress.On : Progress.Off, shade: place => ColourAt(middle - 60 + place.Y));
            map.Put(thing, 182, 58, 0.62f, works ? ColourAt(middle) : this.Ink.Field, works ? null : this.Ink.Text3);
        }

        Vector4 ColourAt(float y) => this.Ink.Thread((y - top) / MathF.Max(1, last - top));
    }

    private float Heading(string words, float x, float y)
    {
        easel.Write(words, Font.Bold14, this.Ink.Text3, x + 2, y + 8);
        return y + 24;
    }

    /// <summary>A card with a button at its right.</summary>
    /// <param name="opens">The item whose page a click on the card opens, 0 for none.</param>
    /// <param name="draw">Gets the height to start at, and returns where it stopped.</param>
    /// <returns>Where the next one starts.</returns>
    private float Card(float x, float y, float end, Thing thing, bool works, string id, uint opens, Func<float, float> draw)
    {
        var bottom = y;
        easel.Behind(
            () =>
            {
                bottom = MathF.Max(draw(y + AirY) + AirY, y + Least);
                if (opens == 0)
                    return false;
                var (clicked, hovered, _) = easel.Area($"to {id}", x, y, end - x, bottom - y);
                if (clicked)
                    this.next = opens;
                return hovered;
            },
            hovered => easel.Card(x, y, end - x, bottom - y, hovered ? this.Ink.Accent : null, hovered ? this.Ink.Field : null));
        this.ends.Add(((y + bottom) / 2, thing, works));
        return bottom + Gap;
    }

    private float DrawOption(WayFinder finder, Option option, float x, float y, float end)
    {
        var (way, reach) = (option.Way, option.Reach);
        var place = book.Judge!.PlacesFor([way])[0];
        return this.Card(x, y, end, RoutePage.ThingFor(way), reach != Reach.Closed, $"{way.Container}", way.Container, top =>
        {
            float left = x + AirX, right = end - AirX, at = top;
            var errand = session.Runs.ErrandFor(this.trail.Item, this.trail.Piece, option, place);
            if (session.Runs.OfferFor(errand) is { } offer)
            {
                right -= easel.WidthOfButton(offer.Label);
                if (easel.Button(offer.Label, Role.Primary, right, top, works: offer.Works, id: "run", tooltip: offer.Explanation))
                    session.Runs.Ask(session.Open!, errand);
                right -= 8;
            }

            if (guidepost.ButtonFor(way, place, reach) is ({ Length: > 0 } label, var press))
            {
                right -= easel.WidthOfButton(label);
                if (easel.Button(label, Role.Normal, right, top))
                    press();
                right -= 8;
            }

            if (right < end - AirX)
                right -= 4;

            var stop = easel.Line(way.Title, Font.Bold16, reach == Reach.Closed ? this.Ink.Text3 : this.Ink.Text, left, at + 10, right - (way.Container != 0 ? 20 : 0));
            if (way.Container != 0)
                easel.Icon(Sketch.Right, stop + 12, at + 10, 16, this.Ink.Accent);
            at += 24;
            foreach (var note in way.Notes)
                at = easel.Paragraph(note, Font.Text14, this.Ink.Text3, left, at, EndAt(at));
            if (way.Materials)
                at = this.DrawMaterials(way.Prices, left, at + 3);
            else
                at = this.DrawPrices(finder, way, left, at, EndAt(at));
            if (place != null)
                at = this.DrawPlace(place, way.Places, left, at, EndAt(at));
            foreach (var need in way.Needs)
                at = this.DrawNeed(need, left, at, EndAt(at));
            if (reach != Reach.Closed && place != null && book.Has(place.Visit) == false)
                at = this.DrawNeed(place.Visit, left, at, EndAt(at));
            if (reach != Reach.Closed)
                at = this.DrawQuests(guidepost.QuestsTo(way), left, at, EndAt(at));
            at = this.DrawOthers(WayTrail.InsteadOf(option), left, at, end - AirX);
            return way.Container != 0 ? this.DrawInside(way, left, at, end - AirX) : at;

            // The lines next to the button are shorter.
            float EndAt(float line) => line < top + 30 ? right : end - AirX;
        });
    }

    // How to get what it comes in.
    private float DrawInside(Way way, float x, float y, float end)
    {
        if (this.pieces.Find(PieceKind.Gear, way.Container) is { Having: > Having.Missing } known)
            y = easel.Said(new State(PieceFacts.MarkOf(Having.WithYou), $"You have it: {char.ToLowerInvariant(known.Where[0])}{known.Where[1..]}", Tone.Plain), x, y, end) + 2;
        var inner = book.Inside(way);
        foreach (var one in inner.Take(inner.Count > 4 ? 3 : 4))
        {
            easel.Line(one.Reach == Reach.Closed ? book.Judge!.ClosedBy(one.Way) : book.InShort(one), Font.Text14, one.Reach == Reach.Open ? this.Ink.Text2 : this.Ink.Text3, x, y + 10, end);
            y += 20;
        }

        return inner.Count > 4 ? easel.Paragraph($"and {inner.Count - 3} more ways", Font.Text14, this.Ink.Text3, x, y, end) : y;
    }

    private float DrawPrices(WayFinder finder, Way way, float x, float y, float end)
    {
        foreach (var price in way.Prices)
        {
            // Some prices have to be earned first.
            var canGoOn = !finder.IsCurrency(price.Item);
            var words = easel.Fit(finder.InWords(price), Font.Bold14, end - x - 48);
            var width = easel.WidthOf(words, Font.Bold14);
            var hovered = false;
            if (canGoOn)
            {
                (var clicked, hovered, _) = easel.Area($"price {price.Item}", x - 3, y, width + 54, 24);
                if (clicked)
                    this.next = price.Item;
            }

            easel.Item(this.pieces.Shown(PieceKind.Gear, price.Item).Icon, x, y + 2, 20);
            easel.Write(words, Font.Bold14, hovered ? this.Ink.Accent : this.Ink.Text2, x + 27, y + 12);
            if (canGoOn)
                easel.Icon(Sketch.Right, x + 27 + width + 11, y + 12, 14, hovered ? this.Ink.Accent : this.Ink.Text4);
            else if (way.IsMarket)
                easel.Line("with tax, from Universalis", Font.Text14, this.Ink.Text4, x + 27 + width + 7, y + 12, end);
            y += 25;
        }

        return way is { IsMarket: true, IsSoldOut: false, World: 0 } ? easel.Paragraph(guidepost.AboutPrices(false, false), Font.Text14, this.Ink.Text3, x, y, end) : y;
    }

    // Side by side, because there can be many.
    private float DrawMaterials(IReadOnlyList<Price> materials, float x, float y)
    {
        const float Side = 26, Step = 50;
        foreach (var (i, material) in materials.Index())
        {
            var (name, icon) = this.pieces.Shown(PieceKind.Gear, material.Item);
            var at = x + (i * Step);
            easel.Item(icon, at, y, Side);
            easel.Write($"{material.Count}", Font.Text14, this.Ink.Text2, at + Side + 5, y + (Side / 2));
            if (easel.Points(at, y, Step - 4, Side))
                easel.Tooltip($"{material.Count} × {name}{(this.pieces.Find(PieceKind.Gear, material.Item) is { Having: > Having.Missing } known ? $"\nYou have some: {char.ToLowerInvariant(known.Where[0])}{known.Where[1..]}" : string.Empty)}");
        }

        return materials.Count > 0 ? y + Side + 6 : y;
    }

    private float DrawPlace(Location best, IReadOnlyList<Location> places, float x, float y, float end)
    {
        const int Most = 12;
        var after = easel.Paragraph($"{best}{(places.Count > 1 ? $" and {places.Count - 1} more" : string.Empty)}", Font.Text14, this.Ink.Text3, x, y, end);
        if (places.Count > 1 && easel.Points(x, y, end - x, after - y))
            easel.Tooltip(string.Join("\n", places.Take(Most)) + (places.Count > Most ? $"\nand {places.Count - Most} more" : string.Empty));
        return after;
    }

    private float DrawNeed(Need need, float x, float y, float end)
    {
        var state = guidepost.StateOf(need);
        if (state.Words.Length == 0)
            return y;
        var after = easel.Said(state, x, y, end, wraps: true) + 2;
        if (Guidepost.ExplanationOf(need, state) is { Length: > 0 } explanation && easel.Points(x, y, end - x, after - y))
            easel.Tooltip(explanation);
        return this.DrawQuests(guidepost.QuestsFor(need, state), x + 24, after, end);
    }

    // A click shows the next one on the map.
    private float DrawQuests((string Words, Location? Place) quests, float x, float y, float end)
    {
        if (string.IsNullOrEmpty(quests.Words))
            return y;
        var hovered = false;
        if (quests.Place != null)
        {
            (var clicked, hovered, _) = easel.Area($"quest {quests.Words}", x, y, end - x, easel.Wrap(quests.Words, Font.Text14, end - x).Count * 20);
            if (clicked)
                guidepost.ShowOnMap(quests.Place);
        }

        return easel.Paragraph(quests.Words, Font.Text14, hovered ? this.Ink.Accent : this.Ink.Text3, x, y, end);
    }

    // The same for somebody who did something else instead.
    private float DrawOthers(List<string> instead, float x, float y, float end)
    {
        if (instead.Count == 0)
            return y;
        var after = easel.Paragraph(instead.Count == 1 ? $"Or: {instead[0]}" : $"Or one of {instead.Count} other conditions", Font.Text14, this.Ink.Text3, x + 24, y, end);
        if (instead.Count > 1 && easel.Points(x, y, end - x, after - y))
            easel.Tooltip(string.Join("\n", instead));
        return after;
    }

    private float DrawAlike(float x, float y, float end)
    {
        const int Most = 20;
        const float Side = 44;
        y = this.Heading("Looks the same", x, y);
        foreach (var other in this.trail.Alike.Take(Most))
        {
            using var id = ImRaii.PushId((int)other);
            var (name, icon) = this.pieces.Shown(PieceKind.Gear, other);
            var owned = this.pieces.Find(PieceKind.Gear, other) is { Having: > Having.Missing };
            y = this.Card(x, y, end, Thing.Hanger, true, $"{other}", other, top =>
            {
                float words = x + AirX + Side + 12, right = end - AirX - easel.WidthOfButton(Use);
                if (easel.Button(Use, owned ? Role.Primary : Role.Normal, right, top, tooltip: AboutUse))
                    this.chosen = other;
                easel.Item(icon, x + AirX, top, Side);
                easel.Line(name, Font.Bold16, this.Ink.Text, words, top + 10, right - 12);
                var at = top + 24;
                if (this.pieces.Belongings != null)
                    at = easel.Said(this.pieces.StateOf(PieceKind.Gear, other, 0), words, at, right - 12, wraps: true) + 2;
                return easel.Paragraph(this.trail.LackOf(other), Font.Text14, this.Ink.Bad, words, at, end - AirX);
            });
        }

        return this.trail.Alike.Count > Most ? easel.Paragraph($"And {this.trail.Alike.Count - Most} more.", Font.Text14, this.Ink.Text3, x, y, end) + 10 : y;
    }
}
