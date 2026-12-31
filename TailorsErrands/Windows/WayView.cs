using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Utility;
using TailorsErrands.Looks;
using TailorsErrands.Owned;
using TailorsErrands.Ways;

namespace TailorsErrands.Windows;

/// <summary>Every way to get a piece of a look, and other pieces that look the same. Takes the place of the pieces next to the card.</summary>
public sealed class WayView(Stage stage, PieceList pieces, WayBook book, IGuide guide, EnglishNames names)
{
    private const float Left = 578, Right = 1040, Top = 384, Bottom = 910;
    private const float Side = 40, Indent = 56; // of an icon, and of the words next to it
    private const string Use = "Use it";

    private readonly List<uint> trail = []; // items the player went on to from the piece, such as the coffer it comes in
    private Look? open;
    private LookPiece? piece;

    // Pieces that look the same, those the player has first.
    private List<uint> alike = [];
    private (uint Item, int Dyes, Belongings? With, bool Ready) alikeFor;

    // What the player clicked in this frame, 0 for nothing.
    private uint next;
    private uint chosen;

    public bool IsOpen(Look look) => this.open == look && look.Kept().Contains(this.piece);

    public void Open(Look look, LookPiece piece)
    {
        (this.open, this.piece) = (look, piece);
        this.trail.Clear();
        var ways = book.Of(pieces.ItemOf(piece.Kind, piece.Id)).Select(option => $"{option.Way.Short} ({option.Reach})");
        Plugin.Log.Information("How to get {Piece}: {Ways}", piece.Name, string.Join("; ", ways));
    }

    /// <summary>The line above the page.</summary>
    public void DrawHeading(float x, float middle)
    {
        var first = this.trail.Count == 0;
        if (stage.Button(first ? "‹ Look" : "‹ Back", true, ref x, middle))
        {
            if (first)
                this.open = null;
            else
                this.trail.RemoveAt(this.trail.Count - 1);
        }

        stage.Write("How to get it", Style.Title, Ink.Dark, x + 10, middle + 7);
    }

    /// <returns>Whether the player put another piece into the look.</returns>
    public bool Draw()
    {
        var piece = this.piece!;
        var first = pieces.ItemOf(piece.Kind, piece.Id);
        var item = this.trail.Count > 0 ? this.trail[^1] : first;
        this.next = this.chosen = 0;
        this.FindAlike(piece);
        this.DrawSubject(piece, item);
        stage.List($"ways {item}", Left, Top, Right - Left, Bottom - Top, (x, y, end) => this.DrawWays(piece, item, x, y + 4, end));
        if (this.next != 0)
            this.trail.Add(this.next);
        if (this.chosen == 0)
            return false;
        (piece.Id, piece.Name) = (this.chosen, names.Of(PieceKind.Gear, this.chosen));
        this.open = null; // back to the look, where it is now
        return true;
    }

    // The piece, or what the player went on to.
    private void DrawSubject(LookPiece piece, uint item)
    {
        const float Icon = 48, Words = Left + Icon + 18;
        var isPiece = this.trail.Count == 0;
        var (name, icon) = isPiece ? pieces.Shown(piece) : pieces.Shown(PieceKind.Gear, item);
        var end = Right - 6;
        if (this.alike.Contains(item))
            end = this.DrawUse(item, true, end, 346) - 8;
        stage.Icon(icon, Left + 4, 322, Icon);
        stage.Write(stage.Fit(name, Style.Status, end - Words), Style.Status, Ink.Dark, Words, 341);
        if ((isPiece ? pieces.Find(piece) : pieces.Find(PieceKind.Gear, item)) is { } known)
        {
            var where = known.Having == Having.Missing ? "You do not have it" : known.Where;
            var words = stage.Fit(where, Style.Detail, end - Words - 30);
            stage.Signed(PieceList.MarkOf(known.Having), words, PieceList.ColourOf(known.Having), Words, 365, end);
            if (words != where && stage.Points(Words, 346, end - Words, 26))
                stage.Tooltip(where);
        }

        stage.Wide("line", Left + 2, 376, Right - Left - 8, 30);
    }

    private float DrawWays(LookPiece piece, uint item, float x, float y, float end)
    {
        if (book.Finder is not { } finder)
            return stage.Write(book.Failed ? "Could not read how to get things. The game may have been updated." : "Looking it up...", Style.Field, Ink.Soft, x + 4, y + 26, end);

        // A piece the player already has is easier than any way.
        var isPiece = this.trail.Count == 0;
        var ownsLike = isPiece && pieces.OwnedLike(piece) != 0 && pieces.Find(piece) is { Having: Having.Missing };
        if (ownsLike)
        {
            y = this.DrawAlike(piece, x, y, end) + 8;
            stage.Write("Or get this one", Style.Title, Ink.Dark, x + 4, y + 26);
            y += 36;
        }

        if (isPiece && piece.Kind != PieceKind.Gear && item != 0 && pieces.Shown(PieceKind.Gear, item).Name is var unlock && !unlock.Equals(pieces.Shown(piece).Name, StringComparison.OrdinalIgnoreCase))
            y = stage.Write($"You unlock it with the item \"{unlock}\".", Style.Detail, Ink.Soft, x + 4, y + 22, end) - 12;

        if (!isPiece && finder.About(item) is { Length: > 0 } about)
            y = stage.Write($"\"{about}\"", Style.Detail, Ink.Soft, x + 4, y + 22, end) - 12;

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

        return isPiece && !ownsLike && this.alike.Count > 0 ? this.DrawAlike(piece, x, y + 8, end) : y;
    }

    /// <returns>Where the next one starts.</returns>
    private float DrawOption(WayFinder finder, Option option, float x, float y, float end)
    {
        var (way, reach, others) = option;
        float left = x + Indent, right = end, middle = y + 22;
        if (this.ButtonFor(option) is ({ Length: > 0 } label, var press))
        {
            right = end - stage.WidthOfSmallButton(label);
            var at = right;
            if (stage.SmallButton(label, false, ref at, middle))
                press();
            right -= 8;
        }

        if (way.Container != 0)
            stage.Icon(way.Icon, x + 4, y + 4, Side);
        else
            stage.Symbol(way.Icon, x + 4, y + 4, Side);
        var baseline = stage.Write(way.Title, Style.Status, reach == Reach.Closed ? Ink.Soft : Ink.Dark, left, y + 22, right) - 3;
        foreach (var note in way.Notes)
            baseline = stage.Write(note, Style.Detail, Ink.Soft, left, baseline, EndAt(baseline));
        if (way.Materials)
            baseline = this.DrawMaterials(way.Prices, left, baseline + 2);
        else
            baseline = this.DrawPrices(finder, way.Prices, left, baseline, EndAt(baseline));
        baseline = this.DrawPlace(way.Places, left, baseline, EndAt(baseline));
        foreach (var need in way.Needs)
            baseline = this.DrawNeed(need, left, baseline, end);
        if (reach == Reach.Locked && others.Count > 0)
            baseline = this.DrawOthers(way, others, left, baseline, end);

        // How to get what it comes in. A click tells more about it.
        if (way.Container != 0)
        {
            if (pieces.Find(PieceKind.Gear, way.Container) is { Having: > Having.Missing } known)
                baseline = stage.Signed(PieceList.MarkOf(Having.WithYou), $"You have it: {char.ToLowerInvariant(known.Where[0])}{known.Where[1..]}", Ink.Dark, left, baseline, end);
            var inner = book.Inside(way);
            foreach (var one in inner.Take(inner.Count > 4 ? 3 : 4))
                baseline = stage.Signed(PieceList.SignOf(one.Way), one.Reach == Reach.Closed ? book.ClosedBy(one.Way) : book.InShort(one), one.Reach == Reach.Open ? Ink.Dark : Ink.Soft, left, baseline, end);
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

    // One for each way is enough: the window of the game that helps the most.
    private (string Label, Action Press) ButtonFor(Option option) => option.Way switch
    {
        { Recipe: not 0 and var recipe } => ("Recipe", () => guide.ShowRecipe(recipe)),
        { Duty: not 0 and var duty } when option.Reach == Reach.Open => ("Duty Finder", () => guide.ShowDuty(duty)),
        { Link: { Length: > 0 } link } => ("Store page", () => Util.OpenLink(link)),
        { Places: [var place, ..] } when option.Reach != Reach.Closed => ("Map", () => guide.ShowOnMap(place)),
        _ => (string.Empty, () => { }),
    };

    private float DrawPrices(WayFinder finder, IReadOnlyList<Price> prices, float left, float baseline, float end)
    {
        foreach (var price in prices)
        {
            // Some prices have to be earned first.
            var canGoOn = !finder.IsCurrency(price.Item);
            var words = finder.InWords(price) + (canGoOn ? " ›" : string.Empty);
            var after = stage.Signed(new Sign(string.Empty, pieces.Shown(PieceKind.Gear, price.Item).Icon, true), words, Ink.Dark, left, baseline + 2, end);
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

    private float DrawPlace(IReadOnlyList<Location> places, float left, float baseline, float end)
    {
        if (places.Count == 0)
            return baseline;
        const int Most = 12;
        var after = stage.Write($"{places[0]}{(places.Count > 1 ? $" and {places.Count - 1} more" : string.Empty)}", Style.Detail, Ink.Dark, left, baseline, end);
        if (places.Count > 1 && stage.Points(left, baseline - 18, end - left, after - baseline))
            stage.Tooltip(string.Join("\n", places.Take(Most)) + (places.Count > Most ? $"\nand {places.Count - Most} more" : string.Empty));
        return after;
    }

    private float DrawNeed(Need need, float left, float baseline, float end)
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
        return after;
    }

    // The same for somebody who did something else instead.
    private float DrawOthers(Way way, IReadOnlyList<Way> others, float left, float baseline, float end)
    {
        var instead = others.Select(other => string.Join(", ", other.Needs.Except(way.Needs).Select(need => need.Missing))).Where(words => words.Length > 0).Distinct().ToList();
        if (instead.Count == 0)
            return baseline;
        var after = stage.Write(instead.Count == 1 ? $"Or: {instead[0]}" : $"Or one of {instead.Count} other conditions", Style.Detail, Ink.Soft, left + 29, baseline, end);
        if (instead.Count > 1 && stage.Points(left, baseline - 19, end - left, after - baseline))
            stage.Tooltip(string.Join("\n", instead));
        return after;
    }

    private float DrawAlike(LookPiece piece, float x, float y, float end)
    {
        const int Most = 20;
        stage.Write("Looks the same", Style.Title, Ink.Dark, x + 4, y + 26);
        y += 36;
        var dyes = PieceList.DyesOf(piece);
        foreach (var (i, other) in this.alike.Take(Most).Index())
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
                baseline = pieces.DrawState(PieceKind.Gear, other, 0, left, baseline, right);
            var channels = PieceList.ChannelsOf(other);
            if (channels < dyes)
                baseline = stage.Write(channels == 0 ? "Can not be dyed" : "Takes only one dye", Style.Detail, Ink.Warning, left, baseline, end);
            var bottom = MathF.Max(baseline - 6, y + Side + 14);
            this.GoOn(other, x, y, end - x, bottom - y - 2);
            y = bottom;
        }

        return this.alike.Count > Most ? stage.Write($"And {this.alike.Count - Most} more.", Style.Detail, Ink.Soft, x + 4, y + 22, end) - 8 : y;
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

    // Sorting them takes the ways to all of them, so it is not done in every frame.
    private void FindAlike(LookPiece piece)
    {
        var dyes = PieceList.DyesOf(piece);
        var wanted = (piece.Kind == PieceKind.Gear ? piece.Id : 0, dyes, pieces.Belongings, book.Finder != null);
        if (this.alikeFor == wanted)
            return;
        this.alikeFor = wanted;
        this.alike = book.Finder == null || wanted.Item1 == 0 ? [] :
        [
            .. book.Finder.LikeIt(piece.Id).Where(pieces.Fits)
                .OrderByDescending(other => PieceList.ChannelsOf(other) >= dyes)
                .ThenByDescending(other => pieces.Find(PieceKind.Gear, other)?.Having ?? Having.Missing)
                .ThenBy(other => book.Of(other) is [var best, ..] ? ((int)best.Reach, (int)best.Way.Kind, best.Way.Trouble) : (int.MaxValue, 0, 0)),
        ];
    }
}
