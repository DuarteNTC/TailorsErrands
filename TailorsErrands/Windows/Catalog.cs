using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using TailorsErrands.Character;
using TailorsErrands.Looks;

namespace TailorsErrands.Windows;

/// <summary>All saved looks as cards, six on each page.</summary>
public sealed class Catalog(Stage stage, PieceList pieces, LookPictures pictures, CardPhotos photos)
{
    // The cards are drawn by hand in the design, so each has places of its own. Left and right are for the texts, heights are lines the letters stand on.
    private static readonly Card[] Cards =
    [
        new(new(240, 319), new(491, 592), new(255, 333), 258, 475.5f, 535, 562, 565, new(257, 572), 219),
        new(new(510, 321), new(761, 592), new(524, 335), 530, 742.5f, 536, 563, 566, new(529, 573), 215),
        new(new(780, 321), new(1031, 592), new(795, 335), 800, 1013.5f, 537, 564, 566, new(799, 572), 217),
        new(new(240, 603), new(492, 910), new(255, 617), 259, 475.5f, 844, 873, 876, new(259, 884), 218),
        new(new(513, 604), new(761, 910), new(528, 618), 530.5f, 744.5f, 844, 873, 876, new(531, 885), 215),
        new(new(781, 604), new(1032, 910), new(796, 617), 801, 1015, 844, 874, 877, new(800, 885), 217),
    ];

    private string search = string.Empty;
    private int page;
    private int pages = 1;

    private readonly record struct Card(
        Vector2 From, Vector2 To, Vector2 Photo, float Left, float Right, float Title, float Author, float Count, Vector2 Bar, float BarWidth);

    /// <summary>Has the photos of the first page made, which happens in the background.</summary>
    public void Prepare(List<Look> looks)
    {
        foreach (var look in looks.Take(Cards.Length))
        {
            if (pictures.Find(look) is { } path)
                photos.Find(look, path, stage.PartScale);
        }
    }

    /// <returns>Whether the player typed something.</returns>
    public bool DrawSearch(List<Look> looks)
    {
        stage.Part("search");
        var hint = looks.Count < 2 ? "Search by name, author or piece" : $"Search your {looks.Count} looks by name, author or piece";
        return stage.Field("##search", Style.Field, hint, Ink.Search, ref this.search, 100, 292.5f, 291.5f, 1010);
    }

    /// <summary>Arrows to the other pages, at the end of the line with the state of the sync. Only if there are any.</summary>
    /// <returns>Where the arrows start.</returns>
    public float DrawPages()
    {
        const float End = 1021;
        if (this.pages < 2)
            return End;
        var words = $"{this.page + 1} / {this.pages}";
        var width = stage.WidthOf(words, Style.Status);
        Arrow("›", End - 26, 1);
        stage.Write(words, Style.Status, Ink.Dark, End - 30 - width, 242);
        Arrow("‹", End - 60 - width, -1);
        return End - 64 - width;

        void Arrow(string arrow, float x, int step)
        {
            if (this.page + step < 0 || this.page + step >= this.pages)
            {
                stage.Write(arrow, Style.Count, Ink.Soft with { W = 0.4f }, x + 9, 241.5f);
                return;
            }

            var (clicked, hovered, _) = stage.Area(arrow, x, 216, 26, 36);
            stage.Write(arrow, Style.Count, hovered ? Ink.Good : Ink.Dark, x + 9, 241.5f);
            if (clicked)
                this.page += step;
        }
    }

    /// <returns>The look the player clicked, or null.</returns>
    public Look? Draw(List<Look> looks)
    {
        var found = looks.Where(this.Matches).ToList();
        this.pages = Math.Max(1, (found.Count + Cards.Length - 1) / Cards.Length);
        this.page = Math.Clamp(this.page - this.Wheel(), 0, this.pages - 1);
        if (found.Count == 0 && looks.Count > 0)
            stage.Write("No look matches.", Style.Field, Ink.Soft, 259, 350);

        Look? clicked = null;
        foreach (var (look, i) in found.Skip(this.page * Cards.Length).Take(Cards.Length).Select((look, i) => (look, i)))
        {
            if (this.DrawCard(look, i))
                clicked = look;
        }

        return clicked;
    }

    private int Wheel()
    {
        var mouse = stage.From(ImGui.GetMousePos());
        var here = ImGui.IsWindowHovered() && mouse is { X: > 235 and < 1040, Y: > 315 and < 915 };
        return here ? Math.Sign(ImGui.GetIO().MouseWheel) : 0;
    }

    private bool Matches(Look look)
    {
        var text = this.search.Trim();
        return text.Length == 0 || Has(look.Title) || Has(look.Author) || look.Kept().Any(piece => Has(piece.Name) || Has(pieces.Shown(piece).Name));

        bool Has(string where) => where.Contains(text, StringComparison.OrdinalIgnoreCase);
    }

    private bool DrawCard(Look look, int place)
    {
        var card = Cards[place];
        var (clicked, hovered, _) = stage.Area($"card{place}", card.From.X, card.From.Y, card.To.X - card.From.X, card.To.Y - card.From.Y);
        var title = LookView.TitleOf(look);
        var (all, have, _) = pieces.Count(look);

        // The frame lies on top of the photo and has a hole for it.
        stage.Part("photo", card.Photo.X - 6, card.Photo.Y - 5);
        if (pictures.Find(look) is not { } path)
            this.DrawIcons(look, card.Photo);
        else if (photos.Find(look, path, stage.PartScale) is { } photo)
            stage.Picture(photo.Texture, photo.Size, card.Photo.X + 111 - (photo.Size.X / stage.PartScale / 2), card.Photo.Y - 2);
        stage.Part($"card{place + 1}");
        if (hovered)
            stage.Glow(card.From, card.To, 17);

        var room = card.Right - card.Left;
        stage.Write(stage.Fit(title, Style.Title, room), Style.Title, Ink.Dark, card.Left, card.Title);
        if (pieces.Belongings != null && all > 0)
        {
            var count = $"{have}/{all}";
            var width = stage.WidthOf(count, Style.Count);
            stage.Write(count, Style.Count, Ink.Dark, card.Right - width, card.Count);
            stage.Progress(card.Bar, card.BarWidth, have, all);
            room -= width + 12;
        }

        var author = LookView.AuthorOf(look);
        stage.Write(stage.Fit(author, Style.Author, room), Style.Author, Ink.Soft, card.Left + 1, card.Author);
        if (hovered)
            stage.Tooltip($"{title}{(look.Own ? $"\n{author}" : look.Author.Length > 0 ? $"\nby {author}" : "")}{(pieces.Belongings != null ? $"\nYou have {have} of {all} pieces." : "")}");
        return clicked;
    }

    // Until the look was opened once there is no photo, so the card shows what the look is made of.
    private void DrawIcons(Look look, Vector2 photo)
    {
        const int Columns = 4;
        const float Side = 44, Gap = 8;
        var icons = look.Kept().Select(piece => pieces.Shown(piece).Icon).Where(icon => icon != 0).Take(2 * Columns).ToList();
        var rows = (icons.Count + Columns - 1) / Columns;
        for (var i = 0; i < icons.Count; i++)
        {
            var inRow = Math.Min(Columns, icons.Count - (i / Columns * Columns));
            var x = photo.X + 111 - (((inRow * (Side + Gap)) - Gap) / 2) + (i % Columns * (Side + Gap));
            var y = photo.Y + 90 - (((rows * (Side + Gap)) - Gap) / 2) + (i / Columns * (Side + Gap));
            stage.Icon(icons[i], x, y, Side);
        }
    }
}
