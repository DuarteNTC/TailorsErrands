using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text.RegularExpressions;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using TailorsErrands.Looks;
using TailorsErrands.Pages;

namespace TailorsErrands.Windows;

/// <summary>Draws the window. Every place and size is given in pixels of the picture of the design, see <see cref="Art"/>.</summary>
public sealed partial class Stage(Art art, ILettering lettering)
{
    private Vector2 origin;
    private bool canWrite;
    private bool atelier; // which page was drawn last

    /// <summary>Pixels on the screen for one pixel of the design.</summary>
    public float Scale { get; private set; } = 1;

    // The picture with the parts of the game's window for the character. It has the signs for empty places, each 32 wide and high.
    private const string Signs = "ui/uld/Character_hr1.tex";
    private static readonly Vector2 SignsSize = new(256, 220);

    private static ImDrawListPtr Canvas => ImGui.GetWindowDrawList();

    /// <summary>Has everything made that the window needs in a size. That happens in the background, so call it in every frame until it is done.</summary>
    /// <returns>Whether it is.</returns>
    public bool Prepare(float scale)
    {
        art.Want(scale);
        this.canWrite = lettering.Want(scale);
        return this.canWrite && art.Settled;
    }

    /// <summary>Call it inside of the window, before drawing.</summary>
    /// <param name="changing">While the size still changes, everything is drawn with what was made for the size before.</param>
    /// <returns>False while there is nothing to draw with yet.</returns>
    public bool Begin(float scale, bool changing)
    {
        if (!changing)
            this.Prepare(scale);
        var corner = ImGui.GetWindowPos();
        this.origin = new Vector2(MathF.Floor(corner.X), MathF.Floor(corner.Y));
        this.Scale = scale;
        return this.canWrite && art.Texture != null;
    }

    /// <summary>The size to make pictures for, so they fit the parts.</summary>
    public float PartScale => art.Scale;

    public Vector2 At(float x, float y) => this.origin + ((new Vector2(x, y) - Art.Corner) * this.Scale);

    /// <summary>The place in the design for a place on the screen.</summary>
    public Vector2 From(Vector2 screen) => ((screen - this.origin) / this.Scale) + Art.Corner;

    /// <summary>Whether the window has something under the mouse. Its outline is not a rectangle.</summary>
    public bool Covers(Vector2 screen) => art.Covers(this.From(screen), this.atelier);

    /// <summary>Draws the empty page with everything around it.</summary>
    /// <param name="atelier">That page has another right side, with more room.</param>
    public void Page(bool atelier)
    {
        this.atelier = atelier;
        if (!atelier)
        {
            this.Part("page");
            return;
        }

        const float Below = 3; // pixels. The first ones of the side are not quite solid, and there both pictures are the same.
        var (page, side) = (art.Find("page"), art.Find("page-atelier"));
        var share = (side.Place.X + Below) / page.Size.X;
        this.Put(page with { To = page.To with { X = page.From.X + (share * (page.To.X - page.From.X)) } }, this.origin, page.Size * new Vector2(share, 1) * this.Fitting, uint.MaxValue);
        this.Part("page-atelier");
    }

    /// <summary>Draws a part where it is in the design.</summary>
    public void Part(string name, uint tint = uint.MaxValue)
    {
        var part = art.Find(name);
        this.Put(part, this.origin + (part.Place * this.Fitting), part.Size * this.Fitting, tint);
    }

    /// <summary>Draws a part somewhere else.</summary>
    public void Part(string name, float x, float y, uint tint = uint.MaxValue)
    {
        var part = art.Find(name);
        this.Put(part, Round(this.At(x, y)), part.Size * this.Fitting, tint);
    }

    /// <summary>Draws a part in another width. Its ends keep their shape.</summary>
    public void Wide(string name, float x, float y, float width, float end, uint tint = uint.MaxValue)
    {
        var part = art.Find(name);
        var from = Round(this.At(x, y));
        var size = new Vector2(MathF.Round(width * this.Scale), part.Size.Y * this.Fitting);
        var ends = MathF.Round(MathF.Min(end * this.Scale, size.X / 2));
        var share = ends / (part.Size.X * this.Fitting) * (part.To.X - part.From.X);
        Slice(0, ends, part.From.X, part.From.X + share);
        Slice(ends, size.X - ends, part.From.X + share, part.To.X - share);
        Slice(size.X - ends, size.X, part.To.X - share, part.To.X);

        void Slice(float left, float right, float leftInPart, float rightInPart)
        {
            if (right > left)
                Canvas.AddImage(art.Texture!.Handle, from + new Vector2(left, 0), from + new Vector2(right, size.Y), new Vector2(leftInPart, part.From.Y), new Vector2(rightInPart, part.To.Y), tint);
        }
    }

    /// <summary>Draws a part in another height. Its top and its bottom keep their shape.</summary>
    public void Tall(string name, float x, float y, float height, float end)
    {
        var part = art.Find(name);
        var from = Round(this.At(x, y));
        var size = new Vector2(part.Size.X * this.Fitting, MathF.Round(height * this.Scale));
        var ends = MathF.Round(MathF.Min(end * this.Scale, size.Y / 2));
        var share = ends / (part.Size.Y * this.Fitting) * (part.To.Y - part.From.Y);
        Slice(0, ends, part.From.Y, part.From.Y + share);
        Slice(ends, size.Y - ends, part.From.Y + share, part.To.Y - share);
        Slice(size.Y - ends, size.Y, part.To.Y - share, part.To.Y);

        void Slice(float top, float bottom, float topInPart, float bottomInPart)
            => Canvas.AddImage(art.Texture!.Handle, from + new Vector2(0, top), from + new Vector2(size.X, bottom), new Vector2(part.From.X, topInPart), new Vector2(part.To.X, bottomInPart));
    }

    /// <summary>Draws a part in any size.</summary>
    public void Stretched(string name, float x, float y, float width, float height)
        => this.Put(art.Find(name), Round(this.At(x, y)), new Vector2(width, height) * this.Scale, uint.MaxValue);

    /// <summary>Draws a picture that already has the right number of pixels.</summary>
    public void Picture(ImTextureID texture, Vector2 pixels, float x, float y)
    {
        var from = Round(this.At(x, y));
        Canvas.AddImage(texture, from, from + (pixels * this.Fitting));
    }

    /// <summary>The bar of a card. It is empty in the design, this fills it.</summary>
    public void Progress(Vector2 bar, float width, int have, int all)
    {
        if (have >= all)
            this.Wide("full", bar.X - 2, bar.Y - 2, width + 4, 14);
        else if (have > 0)
            this.Wide("fill", bar.X - 2, bar.Y - 2, (width * have / all) + 4, 12);
    }

    /// <summary>An icon of the game, or an empty place.</summary>
    public void Icon(uint icon, float x, float y, float side)
    {
        Vector2 from = Round(this.At(x, y)), to = Round(this.At(x + side, y + side));
        var rounding = 5 * this.Scale;
        if (icon != 0 && Plugin.TextureProvider.GetFromGameIcon(icon).GetWrapOrEmpty() is { } texture)
            Canvas.AddImageRounded(texture.Handle, from, to, Vector2.Zero, Vector2.One, uint.MaxValue, rounding, ImDrawFlags.RoundCornersAll);
        else
            Canvas.AddRectFilled(from, to, ImGui.GetColorU32(Ink.Soft with { W = 0.25f }), rounding);
        Canvas.AddRect(from, to, ImGui.GetColorU32(Ink.Dark), rounding, ImDrawFlags.RoundCornersAll, 1.8f * this.Scale);
    }

    /// <summary>A place on the character with nothing in it, with the sign the game's own windows have there.</summary>
    public void Empty(Spot spot, float x, float y, float side)
    {
        const float Edge = 0.09f; // of the side, around the sign
        this.Box(x, y, side, side, 5, new Vector4(0.9f, 0.74f, 0.6f, 0.62f));
        Vector2 from = this.At(x + (side * Edge), y + (side * Edge)), to = this.At(x + (side * (1 - Edge)), y + (side * (1 - Edge)));
        if (SignOf(spot) is not { } sign)
            Parasol(from, to.X - from.X, ImGui.GetColorU32(new Vector4(0.4f, 0.32f, 0.27f, 1)));
        else if (Plugin.TextureProvider.GetFromGame(Signs).GetWrapOrEmpty() is { } texture)
            Canvas.AddImage(texture.Handle, from, to, sign / SignsSize, (sign + new Vector2(32)) / SignsSize);
    }

    /// <summary>An icon of the game without anything around it.</summary>
    public void Bare(uint icon, float x, float y, float side)
    {
        if (Plugin.TextureProvider.GetFromGameIcon(icon).GetWrapOrEmpty() is { } texture)
            Canvas.AddImage(texture.Handle, Round(this.At(x, y)), Round(this.At(x + side, y + side)));
    }

    /// <summary>An icon that stands for something, such as a vendor or a dungeon.</summary>
    public void Symbol(uint icon, float x, float y, float side)
    {
        var air = icon is < 1000 or (>= 61000 and < 63000) ? 0 : 0.2f * side; // the others have no frame, and much air around them
        this.Bare(icon, x - air, y - air, side + (2 * air));
    }

    /// <summary>Words with a small sign in front of them.</summary>
    /// <returns>The next line.</returns>
    public float Signed(Sign sign, string words, Vector4 colour, float x, float baseline, float end)
    {
        const float Side = 24;
        var top = baseline - 19;
        if (sign.Mark != Mark.None)
            this.Part($"{NameOf(sign.Mark)}-small", x - 1, top);
        else if (sign.IsItem)
            this.Icon(sign.Icon, x, top + 1, Side - 2);
        else
            this.Symbol(sign.Icon, x - 1, top, Side);
        return this.Write(words, Style.Detail, colour, x + 29, baseline, end);
    }

    /// <param name="cut">There is only room for one line.</param>
    /// <returns>The next line.</returns>
    public float State(State state, float x, float baseline, float end, bool cut = false)
        => this.Signed(state.Sign, cut ? this.Fit(state.Words, Style.Detail, end - x - 30) : state.Words, Ink.Of(state.Tone), x, baseline, end);

    /// <summary>The part that shows a mark.</summary>
    public static string NameOf(Mark mark) => mark switch
    {
        Mark.Good => "mark-good",
        Mark.Missing => "mark-none",
        Mark.Old => "mark-old",
        Mark.Elsewhere => "mark-elsewhere",
        _ => "mark-wait",
    };

    /// <summary>Where the words of a <see cref="Row"/> start.</summary>
    public const float RowIndent = 50;

    /// <summary>A large mark with a title next to it, and perhaps more words below.</summary>
    /// <returns>Where the next one starts.</returns>
    public float Row(Mark mark, string title, string detail, float x, float y, float end)
    {
        this.Part(NameOf(mark), x + 2, y + 6);
        var next = this.Write(title, Style.Title, Ink.Dark, x + RowIndent, y + (detail.Length > 0 ? 22 : 31), end);
        if (detail.Length > 0)
            next = this.Write(detail, Style.Detail, Ink.Soft, x + RowIndent, next - 2, end);
        return MathF.Max(next - 6, y + 52);
    }

    /// <summary>Around what is chosen.</summary>
    public void Frame(float x, float y, float width, float height, float rounding)
    {
        const float Out = 1.5f;
        Vector2 from = Round(this.At(x, y)) - new Vector2(Out * this.Scale), to = Round(this.At(x + width, y + height)) + new Vector2(Out * this.Scale);
        Canvas.AddRect(from, to, ImGui.GetColorU32(Ink.Thread), (rounding + Out) * this.Scale, ImDrawFlags.RoundCornersAll, 6 * this.Scale);
        Canvas.AddRect(from, to, ImGui.GetColorU32(Ink.Chosen), (rounding + Out) * this.Scale, ImDrawFlags.RoundCornersAll, 3.4f * this.Scale);
    }

    /// <param name="colour">Null for one that is empty.</param>
    public void Dot(float x, float y, float radius, Vector4? colour)
    {
        var middle = this.At(x, y);
        Canvas.AddCircleFilled(middle, radius * this.Scale, ImGui.GetColorU32(colour ?? new Vector4(0.16f, 0.1f, 0.12f, 0.45f)), 20);
        Canvas.AddCircle(middle, radius * this.Scale, ImGui.GetColorU32(colour == null ? Ink.Thread with { W = 0.75f } : Ink.Dark), 20, 1.6f * this.Scale);
    }

    /// <summary>Makes a coloured patch shine like metal.</summary>
    public void Gloss(float x, float y, float width, float height)
    {
        const float Edge = 2;
        uint light = ImGui.GetColorU32(new Vector4(1, 1, 1, 0.6f)), none = ImGui.GetColorU32(new Vector4(1, 1, 1, 0));
        Vector2 from = Round(this.At(x + Edge, y + Edge)), to = Round(this.At(x + width - Edge, y + height - Edge)), middle = (from + to) / 2;
        Canvas.AddRectFilledMultiColor(from, middle, none, none, light, none);
        Canvas.AddRectFilledMultiColor(middle, to, light, none, none, none);
        Canvas.AddRectFilledMultiColor(new Vector2(middle.X, from.Y), new Vector2(to.X, middle.Y), none, none, none, light);
        Canvas.AddRectFilledMultiColor(new Vector2(from.X, middle.Y), new Vector2(middle.X, to.Y), none, light, none, none);
    }

    /// <summary>A small coloured patch with the ink of the design around it.</summary>
    public void Box(float x, float y, float width, float height, float rounding, Vector4 colour)
    {
        Vector2 from = Round(this.At(x, y)), to = Round(this.At(x + width, y + height));
        Canvas.AddRectFilled(from, to, ImGui.GetColorU32(colour), rounding * this.Scale);
        Canvas.AddRect(from, to, ImGui.GetColorU32(Ink.Dark), rounding * this.Scale, ImDrawFlags.RoundCornersAll, 1.8f * this.Scale);
    }

    /// <summary>Lights up a card under the mouse.</summary>
    public void Glow(Vector2 from, Vector2 to, float rounding)
    {
        Vector2 a = this.At(from.X, from.Y), b = this.At(to.X, to.Y);
        Canvas.AddRectFilled(a, b, ImGui.GetColorU32(new Vector4(1, 0.95f, 0.8f, 0.14f)), rounding * this.Scale);
        Canvas.AddRect(a, b, ImGui.GetColorU32(new Vector4(1, 0.88f, 0.55f, 0.85f)), rounding * this.Scale, ImDrawFlags.RoundCornersAll, 3 * this.Scale);
    }

    public void Write(string text, Style style, Vector4 colour, float x, float baseline)
    {
        if (text.Length == 0)
            return;
        using var font = this.Use(style, text, out var size);
        var current = ImGui.GetFont();
        var place = Round(this.At(x, baseline)) - new Vector2(0, MathF.Round(current.Ascent * size / current.FontSize));
        Canvas.AddText(current, size, place, ImGui.GetColorU32(colour), text);
    }

    /// <summary>Writes as many lines as it takes.</summary>
    /// <returns>The next line.</returns>
    public float Write(string text, Style style, Vector4 colour, float x, float baseline, float end)
    {
        if (text.Length == 0)
            return baseline;
        foreach (var line in this.Wrap(text, style, end - x))
        {
            this.Write(line, style, colour, x, baseline);
            baseline += style == Style.Detail ? 24 : 27;
        }

        return baseline;
    }

    public float WidthOf(string text, Style style)
    {
        using var font = this.Use(style, text, out var size);
        return ImGui.CalcTextSize(text).X * size / ImGui.GetFontSize() / this.Scale;
    }

    /// <summary>Shortens a text until it fits.</summary>
    public string Fit(string text, Style style, float width)
    {
        using var font = this.Use(style, text, out var size);
        var room = width * this.Scale * ImGui.GetFontSize() / size;
        if (ImGui.CalcTextSize(text).X <= room)
            return text;
        while (text.Length > 1 && ImGui.CalcTextSize(text + "...").X > room)
            text = text[..^1];
        return text.TrimEnd() + "...";
    }

    /// <summary>Breaks a text into lines. The last sentence stays in one line if that takes no more of them.</summary>
    public List<string> Wrap(string text, Style style, float width)
    {
        using var font = this.Use(style, text, out var size);
        var room = width * this.Scale * ImGui.GetFontSize() / size;
        var lines = new List<string>();
        var line = string.Empty;
        foreach (var word in Gap().Split(text))
        {
            var longer = line.Length == 0 ? word : $"{line} {word}";
            if (line.Length > 0 && ImGui.CalcTextSize(longer).X > room)
            {
                lines.Add(line);
                longer = word;
            }

            line = longer;
        }

        const int Number = 3; // "12. " in front of a title is not a sentence
        if (lines.Count > 0 && lines[^1].LastIndexOf(". ", StringComparison.Ordinal) is > Number and var stop && $"{lines[^1][(stop + 2)..]} {line}" is var last && ImGui.CalcTextSize(last).X <= room)
            (lines[^1], line) = (lines[^1][..(stop + 1)], last);
        lines.Add(line);
        return lines;
    }

    /// <summary>A part of the page that scrolls when it needs more room than there is.</summary>
    /// <param name="draw">Gets the place to start and the right end, and returns where it stopped.</param>
    public void List(string id, float left, float top, float width, float height, Func<float, float, float, float> draw)
    {
        ImGui.SetCursorScreenPos(this.At(left, top));
        using var list = ImRaii.Child(id, new Vector2(width, height) * this.Scale);
        if (!list)
            return;
        var start = this.From(ImGui.GetCursorScreenPos());
        var y = draw(start.X, start.Y, start.X + width - (ImGui.GetScrollMaxY() > 0 ? 18 : 6));
        ImGui.SetCursorScreenPos(this.At(start.X, start.Y));
        ImGui.Dummy(new Vector2(1, (y - start.Y) * this.Scale));
    }

    /// <summary>For the preview tool: gets every place that reacts to the mouse, on the screen.</summary>
    internal Action<string, Vector2, Vector2>? Seen { get; set; }

    /// <summary>A place that reacts to the mouse.</summary>
    public (bool Clicked, bool Hovered, bool Held) Area(string id, float x, float y, float width, float height)
    {
        ImGui.SetCursorScreenPos(this.At(x, y));
        var clicked = ImGui.InvisibleButton(id, new Vector2(width, height) * this.Scale);
        this.Seen?.Invoke(id, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        var hovered = ImGui.IsItemHovered();
        if (hovered)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        return (clicked, hovered, ImGui.IsItemActive());
    }

    /// <summary>Whether the mouse is over something that explains itself but cannot be clicked.</summary>
    public bool Points(float x, float y, float width, float height)
        => ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(this.At(x, y), this.At(x + width, y + height));

    /// <summary>A button that is part of the page. It lights up under the mouse.</summary>
    /// <param name="shade">Lies in the shade until then, for the way to a part of the book that is not open.</param>
    public bool PageButton(string name, float x, float y, float width, float height, string tooltip, bool shade = false)
    {
        var (clicked, hovered, held) = this.Area(name, x, y, width, height);
        if (hovered || held)
            this.Part($"{name}-lit", held ? 0xFFC4C4C4 : uint.MaxValue);
        else if (shade)
            this.Part($"{name}-shade");
        if (hovered && tooltip.Length > 0)
            this.Tooltip(tooltip);
        return clicked;
    }

    /// <summary>A button made of the ones on the page, with other words on it.</summary>
    /// <param name="x">Moves on to the place for the next button.</param>
    /// <param name="works">A button that does not work is pale, but can still explain itself.</param>
    public bool Button(string label, bool important, ref float x, float middle, bool works = true)
    {
        const float Height = 50;
        var words = this.WidthOf(label, Style.Status);
        var width = this.WidthOfButton(label);
        var (clicked, hovered, held) = this.Area(label, x, middle - (Height / 2), width, Height);
        if (hovered && !works)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Arrow);
        this.Wide((important && works ? "purple" : "cream") + (hovered && !held && works ? "-lit" : string.Empty), x, middle - (Height / 2) - 0.5f, width, 26, works ? uint.MaxValue : 0x90FFFFFF);
        this.Write(label, Style.Status, !works ? Ink.Soft with { W = 0.75f } : important ? Ink.Thread : Ink.Dark, x + ((width - words) / 2), middle + 6.5f);
        x += width + 6;
        return clicked && works;
    }

    public float WidthOfButton(string label) => MathF.Round(this.WidthOf(label, Style.Status) + 46);

    /// <summary>A small one, for tabs and for what belongs to a single piece.</summary>
    /// <param name="id">For one whose label changes or is there twice.</param>
    /// <param name="colour">A patch of colour in front of the words. Empty if it has no opacity.</param>
    /// <param name="works">A button that does not work is pale, but can still explain itself.</param>
    public bool SmallButton(string label, bool important, ref float x, float middle, string? id = null, Vector4? colour = null, bool works = true)
    {
        const float Height = 36, Patch = 16;
        var words = this.WidthOf(label, Style.Detail) + (colour == null ? 0 : Patch + 7);
        var width = MathF.Round(words + 32);
        var (clicked, hovered, held) = this.Area(id ?? label, x, middle - (Height / 2), width, Height);
        if (hovered && !works)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Arrow);
        this.Wide($"{(important && works ? "purple" : "cream")}{(hovered && !held && works ? "-lit" : string.Empty)}-small", x, middle - 19, width, 19, works ? uint.MaxValue : 0x90FFFFFF);
        var at = x + ((width - words) / 2);
        if (colour is { } patch)
        {
            this.Box(at, middle - (Patch / 2), Patch, Patch, 4, patch.W == 0 ? new Vector4(1, 1, 1, 0.35f) : patch);
            at += Patch + 7;
        }

        this.Write(label, Style.Detail, !works ? Ink.Soft with { W = 0.75f } : important ? Ink.Thread : Ink.Dark, at, middle + 6);
        x += width + 5;
        return clicked && works;
    }

    public float WidthOfSmallButton(string label) => MathF.Round(this.WidthOf(label, Style.Detail) + 32);

    /// <summary>A text field without a frame, because the page has one.</summary>
    /// <param name="right">Where the field ends.</param>
    public bool Field(string id, Style style, string hint, Vector4 colour, ref string text, int length, float x, float baseline, float right, ImGuiInputTextFlags flags = ImGuiInputTextFlags.None)
    {
        const float Air = 7; // above and below the text, so there is more to click on
        using var font = this.Use(style, text.Length > 0 ? text : hint, out var size);
        var current = ImGui.GetFont();
        ImGui.SetWindowFontScale(size / ImGui.GetFontSize());
        ImGui.SetCursorScreenPos(Round(this.At(x, baseline)) - new Vector2(0, MathF.Round(current.Ascent * size / current.FontSize) + MathF.Round(Air * this.Scale)));
        ImGui.SetNextItemWidth((right - x) * this.Scale);
        bool result;
        using (ImRaii.PushColor(ImGuiCol.TextDisabled, colour).Push(ImGuiCol.FrameBg, 0u).Push(ImGuiCol.FrameBgHovered, 0u).Push(ImGuiCol.FrameBgActive, 0u))
        using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, new Vector2(0, MathF.Round(Air * this.Scale))).Push(ImGuiStyleVar.FrameBorderSize, 0))
            result = ImGui.InputTextWithHint(id, hint, ref text, length, flags);
        ImGui.SetWindowFontScale(1);
        return result;
    }

    public void Tooltip(string text)
    {
        using var padding = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(12, 9) * this.Scale);
        using var tooltip = ImRaii.Tooltip();
        using var font = this.Use(Style.Detail, text, out var size);
        ImGui.SetWindowFontScale(size / ImGui.GetFontSize());
        ImGui.TextUnformatted(text);
        ImGui.SetWindowFontScale(1);
    }

    // Where a line can end: not in the middle of "(11.6, 11.2)".
    [GeneratedRegex(@" (?![^()]{0,12}\))")]
    private static partial Regex Gap();

    // While the player pulls at the corner, the parts are still those for the size before.
    private float Fitting => this.Scale / art.Scale;

    private static Vector2 Round(Vector2 place) => new(MathF.Round(place.X), MathF.Round(place.Y));

    private void Put(Art.Part part, Vector2 from, Vector2 size, uint tint) => Canvas.AddImage(art.Texture!.Handle, from, from + size, part.From, part.To, tint);

    private static Vector2? SignOf(Spot spot) => spot switch
    {
        Spot.MainHand => new(0, 72),
        Spot.OffHand => new(32, 72),
        Spot.Head => new(64, 72),
        Spot.Body => new(96, 72),
        Spot.Hands => new(128, 72),
        Spot.Legs => new(192, 72),
        Spot.Feet => new(0, 104),
        Spot.Ears => new(32, 104),
        Spot.Neck => new(64, 104),
        Spot.Wrists => new(96, 104),
        Spot.RightRing or Spot.LeftRing => new(128, 104),
        Spot.Facewear => new(0, 188),
        _ => null, // the game has none for fashion accessories
    };

    // For fashion accessories, because most of them are parasols.
    private static void Parasol(Vector2 corner, float side, uint colour)
    {
        const float Rim = 0.24f, Below = Rim + 0.12f; // the tips begin inside of the top, so there is no gap
        var middle = corner + (new Vector2(0.5f) * side);
        var reach = 0.43f * side;
        Canvas.PathArcTo(middle, reach, MathF.PI + MathF.Asin(Rim), (2 * MathF.PI) - MathF.Asin(Rim), 20);
        Canvas.PathFillConvex(colour);
        foreach (var (left, right, tip) in (ReadOnlySpan<(float, float, float)>)[(-0.92f, -0.62f, -1), (-0.68f, 0.02f, -0.33f), (-0.02f, 0.68f, 0.33f), (0.62f, 0.92f, 1)])
            Canvas.AddTriangleFilled(On(left, -Below), On(right, -Below), On(tip, 0), colour);
        var thick = 0.055f * side;
        Canvas.AddLine(On(0, -1.12f), On(0, 0.82f), colour, thick);
        Canvas.PathArcTo(On(0.17f, 0.82f), 0.17f * reach, MathF.PI, 0.1f, 10);
        Canvas.PathStroke(colour, ImDrawFlags.None, thick);

        Vector2 On(float x, float y) => middle + (new Vector2(x, y) * reach);
    }

    // Text in letters the font does not have stays in the font of Dalamud, which is smaller for the same height of a line.
    private IDisposable? Use(Style style, string text, out float size)
    {
        var covered = Lettering.Covers(text);
        size = Lettering.Of(style).Size * this.Scale * (covered ? Lettering.Line : 1.45f);
        return covered ? lettering.Push((int)style) : null;
    }
}
