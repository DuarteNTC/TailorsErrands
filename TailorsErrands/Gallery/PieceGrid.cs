using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using TailorsErrands.Errands;
using TailorsErrands.Looks;
using TailorsErrands.Pages;

namespace TailorsErrands.Gallery;

/// <summary>The pieces of a look as cards, with the number of the errand that gets each of them.</summary>
internal sealed class PieceGrid(Easel easel, Session session)
{
    private const float Left = 250, Top = 90, Height = Strip.Top - Top, Air = 14, Gap = 10, Wide = (990 - (2 * Air) - Gap) / 2;
    private const float Least = 112, Icon = 58, Words = 13 + Icon + 12; // of a card, and where its words start
    private const string Ask = "How to get it", PutBack = "Put back";

    private readonly PieceFacts facts = session.Pieces;

    private Palette Ink => easel.Ink;

    /// <summary>The mouse would remove a piece now.</summary>
    public bool Removes { get; private set; }

    /// <param name="removed">Shows the pieces the player removed from the look, instead of those it is made of.</param>
    public void Draw(Look look, bool removed)
        => easel.List($"{(removed ? "removed" : "pieces")} {look.Added.Ticks}", Left, Top, 990, Height, (x, y, _) => this.DrawCards(look, removed, x + Air, y + Air), 0);

    private float DrawCards(Look look, bool removed, float left, float y)
    {
        var io = ImGui.GetIO();
        this.Removes = !removed && io.KeyCtrl && ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem); // the piece under a click is active
        if (this.Removes && io.MouseWheel != 0)
            ImGui.SetScrollY(ImGui.GetScrollY() - (io.MouseWheel * 5 * ImGui.GetTextLineHeight())); // ImGui does not do it while Ctrl is held

        var places = Spots.Of(look.Pieces).ToList();
        var numbers = this.NumbersOf(look);
        LookPiece? asked = null, clicked = null;
        var shown = places.Where(place => place.Piece.Removed == removed).ToList();
        for (var i = 0; i < shown.Count; i += 2)
        {
            var row = shown.Skip(i).Take(2).Select(place => (place.Piece, Lines: this.LinesOf(place.Piece, place.Spot, numbers))).ToList();
            var height = MathF.Max(Least, row.Max(card => card.Lines.Sum(line => line.Height)) + 24);
            foreach (var (column, (piece, lines)) in row.Index())
            {
                using var id = ImRaii.PushId(i + column);
                var (asks, changes) = this.DrawCard(piece, lines, left + (column * (Wide + Gap)), y, height, removed);
                asked = asks ? piece : asked;
                clicked = changes ? piece : clicked;
            }

            if (shown.Count % 2 == 1 && i == shown.Count - 1)
                this.DrawNote(left + Wide + Gap, y, height, removed, numbers.Count > 0);
            y += height + Gap;
        }

        if (shown.Count % 2 == 0 && (removed || shown.Count == 0 || numbers.Count > 0))
        {
            this.DrawNote(left, y, Least, removed, numbers.Count > 0);
            y += Least + Gap;
        }

        if (asked != null)
            session.Trail.Open(look, asked);
        if (clicked != null)
        {
            clicked.Removed = !clicked.Removed;
            session.Configuration.Save();
        }

        return y - Gap + Air;
    }

    // The last cell explains the page.
    private void DrawNote(float x, float y, float height, bool removed, bool hasNumbers)
    {
        easel.Dashed(x, y, Wide, height, 6, this.Ink.Line);
        easel.Thing(removed ? Thing.Scissors : Thing.Hanger, x + 48, y + (height / 2), 64, this.Ink.Window);
        var words = removed ? "Pieces you remove from this look wait here, in case you want them back."
            : $"{(hasNumbers ? "The number is the errand that gets the piece. " : string.Empty)}Change pieces or dyes with Edit.";
        var lines = easel.Wrap(words, Font.Text14, Wide - 112).Count;
        easel.Paragraph(words, Font.Text14, this.Ink.Text3, x + 94, y + ((height - (lines * 20)) / 2), x + Wide - 18);
    }

    private Dictionary<LookPiece, (int Number, int All, bool Later)> NumbersOf(Look look)
    {
        session.Plan.Plan(look);
        var numbers = new Dictionary<LookPiece, (int, int, bool)>();
        var errands = session.Plan.Errands.Where(errand => errand.Turn <= Turn.Later).ToList();
        foreach (var errand in errands)
        {
            foreach (var piece in errand.Gains.SelectMany(gain => gain.For))
                numbers.TryAdd(piece, (session.Plan.NumberOf(errand), errands.Count, errand.Turn == Turn.Later));
        }

        return numbers;
    }

    private (bool Asks, bool Changes) DrawCard(LookPiece piece, List<(float Height, Action<float, float, float> Draw)> lines, float x, float y, float height, bool removed)
    {
        var (end, middle, known) = (x + Wide, y + (height / 2), piece.Kind != PieceKind.Unknown);
        var (clicked, hovered) = (false, false);
        if (!removed && (known || this.Removes))
            (clicked, hovered, _) = easel.Area("piece", x, y, Wide, height);
        easel.Card(x, y, Wide, height, hovered ? this.Removes ? this.Ink.Bad : this.Ink.Accent : null, hovered ? this.Ink.Field : null);
        easel.Item(this.facts.Shown(piece).Icon, x + 13, middle - (Icon / 2), Icon);

        var right = end - 36;
        var changes = false;
        if (removed)
        {
            right = end - 13 - easel.WidthOfButton(PutBack);
            changes = easel.Button(PutBack, Role.Normal, right, middle - 14);
            right -= 10;
        }
        else if (this.Removes)
        {
            easel.Box(end - 41, middle - 14, 28, 28, 4, this.Ink.Bad with { W = hovered ? 0.28f : 0.17f });
            easel.Icon(Sketch.Cross, end - 27, middle, 15, this.Ink.Bad);
            right = end - 50;
        }
        else if (known)
        {
            easel.Icon(Sketch.Right, end - 21, middle, 16, hovered ? this.Ink.Accent : this.Ink.Text4);
            if (hovered && WidestOf(piece) + easel.WidthOf(Ask, Font.Bold14) + 12 < right - x - Words)
                easel.AtRight(Ask, Font.Bold14, this.Ink.Accent, end - 33, middle);
        }

        var top = middle - (lines.Sum(line => line.Height) / 2);
        foreach (var (high, draw) in lines)
        {
            draw(x + Words, top, right);
            top += high;
        }

        return (clicked && !this.Removes, changes || (clicked && this.Removes));
    }

    // Of the two lines that are next to the words at the right.
    private float WidestOf(LookPiece piece) => MathF.Max(easel.WidthOf(this.facts.Shown(piece).Name, Font.Bold16),
        this.facts.Belongings == null ? 0 : 24 + easel.WidthOf(this.facts.StateOf(piece.Kind, piece.Id, this.facts.OwnedLike(piece)).Words, Font.Text14));

    /// <summary>Everything there is to say about a piece, from top to bottom. Each gets where it starts, its top and its end.</summary>
    private List<(float Height, Action<float, float, float> Draw)> LinesOf(LookPiece piece, Spot? spot, Dictionary<LookPiece, (int Number, int All, bool Later)> numbers)
    {
        const float Room = Wide - Words - 36;
        var lines = new List<(float, Action<float, float, float>)>();
        var number = numbers.GetValueOrDefault(piece);
        if (spot is { } place)
            lines.Add((21, (x, y, _) => Heading(Spots.NameOf(place), x, y)));
        lines.Add((21, (x, y, end) => easel.Line(this.facts.Shown(piece).Name, Font.Bold16, this.Ink.Text, x, y + 10, end)));
        if (piece.Kind == PieceKind.Unknown)
            lines.Add((20, (x, y, end) => easel.Line("Not found in the game", Font.Text14, this.Ink.Bad, x, y + 10, end)));
        else if (this.facts.Belongings != null)
            lines.Add((21, (x, y, end) => easel.Said(this.facts.StateOf(piece.Kind, piece.Id, this.facts.OwnedLike(piece)), x, y, end)));
        if (!this.facts.Fits(piece))
            lines.Add((20, (x, y, end) => easel.Line(PieceFacts.ForOthers, Font.Text14, this.Ink.Bad, x, y + 10, end)));

        // Tags and dyes stand next to each other while there is room.
        var chips = this.ChipsOf(piece);
        while (chips.Count > 0)
        {
            var (many, width) = (1, chips[0].Width);
            while (many < chips.Count && width + 10 + chips[many].Width <= Room)
                width += 10 + chips[many++].Width;
            var some = chips.Take(many).ToList();
            chips.RemoveRange(0, many);
            lines.Add((21, (x, y, _) =>
            {
                foreach (var chip in some)
                {
                    chip.Draw(x, y + 11);
                    x += chip.Width + 10;
                }
            }));
        }

        if (piece.UnknownDyes.Count > 0)
            lines.Add((20, (x, y, end) => easel.Line($"Unknown dye: {string.Join(", ", piece.UnknownDyes)}", Font.Text14, this.Ink.Bad, x, y + 10, end)));
        return lines;

        void Heading(string name, float x, float y)
        {
            easel.Write(name, Font.Text13, this.Ink.Text4, x, y + 9);
            if (number.Number == 0)
                return;
            var at = x + easel.WidthOf(name, Font.Text13) + 16.5f;
            easel.Circle(at, y + 9, 9.5f, number.Later ? this.Ink.Field : this.Ink.Thread((number.Number - 1f) / Math.Max(1, number.All - 1)));
            easel.Centred($"{number.Number}", Font.Bold13, number.Later ? this.Ink.Bad : this.Ink.Page, at, y + 9);
        }
    }

    private List<(float Width, Action<float, float> Draw)> ChipsOf(LookPiece piece)
    {
        var chips = new List<(float, Action<float, float>)>();
        var (onlineStore, name, seasonal) = this.facts.TagsOf(piece.Kind, piece.Id);
        if (onlineStore)
            Tag("Online Store", this.Ink.Warning, "Sold on the FINAL FANTASY XIV Online Store for real money.");
        if (name != null)
            Tag(seasonal ? "Seasonal event" : "Special event", this.Ink.Gold, name.Length > 0 ? $"From an event: {name}." : "From an event.");
        foreach (var dye in piece.Dyes.Where(dye => dye != 0))
        {
            var words = session.Atelier.Dyes.NameOf(dye);
            chips.Add((easel.WidthOf(words, Font.Text13) + 16, (x, middle) =>
            {
                easel.Patch(x, middle - 5.5f, 11, 2, session.Atelier.Dyes.ColourOf(dye));
                easel.Write(words, Font.Text13, this.Ink.Text3, x + 16, middle);
            }));
        }

        return chips;

        void Tag(string words, Vector4 colour, string about)
        {
            var width = easel.WidthOf(words, Font.Bold13) + 14;
            chips.Add((width, (x, middle) =>
            {
                easel.Box(x, middle - 9, width, 18, 4, colour with { W = 0.16f });
                easel.Write(words, Font.Bold13, colour, x + 7, middle);
                if (easel.Points(x, middle - 9, width, 18))
                    easel.Tooltip(about);
            }));
        }
    }
}
