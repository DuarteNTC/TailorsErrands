using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using TailorsErrands.Pages;
using TailorsErrands.Windows;

namespace TailorsErrands.Gallery;

/// <summary>The letters of the gallery: how heavy they are, and their size in pixels of the design.</summary>
internal enum Font
{
    Text13,
    Text14,
    Text15,
    Text16,
    Bold13,
    Bold14,
    Bold15,
    Bold16,
    Bold18,
    Bold20,
    Bold22,
    Bold24,
    Italic14,
    Italic15,
}

internal enum Role
{
    Normal,
    Primary,
    Danger,
    Quiet,
}

/// <summary>Draws the gallery: words, buttons, lists and the things from the workshop. Every place and size is in pixels of the design, which is <see cref="Size"/> large.</summary>
internal sealed partial class Easel(Shelf shelf, ILettering lettering)
{
    public static readonly Vector2 Size = new(1240, 760);

    public static readonly IReadOnlyList<Face> Faces = [.. Enum.GetValues<Font>().Select(font => new Face(
        $"FiraSansCondensed-{(font < Font.Bold13 ? "Medium" : font < Font.Italic14 ? "SemiBold" : "MediumItalic")}.ttf", SizeOf(font)))];

    private const float Faint = 0.42f; // how much is left of what does not work

    private readonly Dictionary<string, float> heights = []; // of slips, from the frame before
    private Vector2 origin;
    private bool canWrite;

    /// <summary>Pixels on the screen for one pixel of the design.</summary>
    public float Scale { get; private set; } = 1;

    public Palette Ink { get; set; } = Palette.All[0].Palette;

    /// <summary>For the preview tool: every place that reacts to the mouse, on the screen.</summary>
    internal Action<string, Vector2, Vector2>? Seen { get; set; }

    /// <summary>For the preview tool: every line of words, on the screen.</summary>
    internal Action<string, Vector2, Vector2>? Wrote { get; set; }

    private static ImDrawListPtr Canvas => ImGui.GetWindowDrawList();

    public static float SizeOf(Font font) => int.Parse(font.ToString()[^2..], System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Has everything made that the window needs in a size. That happens in the background, so call it in every frame until it is done.</summary>
    /// <returns>Whether it is.</returns>
    public bool Prepare(float scale)
    {
        shelf.Want(scale);
        this.canWrite = lettering.Want(scale);
        return this.canWrite && shelf.Settled;
    }

    /// <summary>Call it inside of the window, before drawing.</summary>
    /// <param name="changing">While the size still changes, everything is drawn with what was made for the size before.</param>
    /// <returns>False while there is nothing to draw with yet.</returns>
    public bool Begin(float scale, bool changing)
    {
        if (!changing)
            this.Prepare(scale);
        this.origin = Round(ImGui.GetWindowPos());
        this.Scale = scale;
        return this.canWrite;
    }

    public Vector2 At(float x, float y) => this.origin + (new Vector2(x, y) * this.Scale);

    /// <summary>The place in the design for a place on the screen.</summary>
    public Vector2 From(Vector2 screen) => (screen - this.origin) / this.Scale;

    // ---- Shapes

    public void Box(float x, float y, float width, float height, float rounding, Vector4 colour, ImDrawFlags corners = ImDrawFlags.RoundCornersAll)
        => Canvas.AddRectFilled(Round(this.At(x, y)), Round(this.At(x + width, y + height)), Colour(colour), rounding * this.Scale, corners);

    /// <summary>Makes the corners of a picture round that was drawn without them.</summary>
    /// <param name="ground">What is behind the picture.</param>
    public void Trim(float x, float y, float width, float height, float rounding, Vector4 ground)
    {
        var thick = rounding * 0.6f * this.Scale;
        var outside = new Vector2(thick / 2);
        Canvas.AddRect(Round(this.At(x, y)) - outside, Round(this.At(x + width, y + height)) + outside, Colour(ground), (rounding * this.Scale) + outside.X, ImDrawFlags.RoundCornersAll, thick);
    }

    /// <summary>Gives everything that is drawn a colour that changes from place to place.</summary>
    /// <param name="colour">For a place in the design.</param>
    public unsafe void Shaded(Action draw, Func<Vector2, Vector4> colour)
    {
        var canvas = Canvas;
        var start = canvas.VtxBuffer.Size;
        draw();
        for (var i = start; i < canvas.VtxBuffer.Size; i++)
        {
            ref var corner = ref canvas.VtxBuffer.Data[i];
            corner.Col = (corner.Col & 0xFF000000) | (Colour(colour(this.From(corner.Pos)) with { W = 1 }) & 0x00FFFFFF);
        }
    }

    /// <summary>A curved line in one colour.</summary>
    /// <param name="aside">Is added to every place.</param>
    public void Thread(IEnumerable<Curve> curves, Vector2 aside, float thick, Vector4 colour)
    {
        var points = new List<Vector2>();
        foreach (var curve in curves)
        {
            if (points.Count == 0)
                points.Add(curve.A);
            PathReader.Bend(points, curve.A, curve.B, curve.C, curve.D, 20);
        }

        foreach (var point in points)
            Canvas.PathLineTo(this.At(aside.X + point.X, aside.Y + point.Y));
        Canvas.PathStroke(Colour(colour), ImDrawFlags.None, thick * this.Scale);
    }

    /// <summary>The outline of a box, inside of its edge.</summary>
    public void Frame(float x, float y, float width, float height, float rounding, Vector4 colour, float thickness = 1)
    {
        var thick = MathF.Max(1, MathF.Round(thickness * this.Scale));
        var inside = new Vector2(thick / 2);
        Canvas.AddRect(Round(this.At(x, y)) + inside, Round(this.At(x + width, y + height)) - inside, Colour(colour), MathF.Max(0, (rounding * this.Scale) - inside.X), ImDrawFlags.RoundCornersAll, thick);
    }

    /// <summary>The background of something that belongs together.</summary>
    /// <param name="edge">Null for the usual one.</param>
    public void Card(float x, float y, float width, float height, Vector4? edge = null, Vector4? fill = null, float rounding = 6)
    {
        this.Box(x, y, width, height, rounding, fill ?? this.Ink.Pane);
        this.Frame(x, y, width, height, rounding, edge ?? this.Ink.Line);
    }

    /// <summary>Around a place for something that is not there yet.</summary>
    public void Dashed(float x, float y, float width, float height, float rounding, Vector4 colour)
    {
        const float Thick = 1.5f, Stitch = 6, Gap = 4;
        Vector2 from = this.At(x, y) + new Vector2(Thick / 2 * this.Scale), to = this.At(x + width, y + height) - new Vector2(Thick / 2 * this.Scale);
        var round = rounding * this.Scale;
        var points = new List<Vector2>();
        foreach (var (corner, angle) in (ReadOnlySpan<(Vector2, float)>)[(from + new Vector2(round), MathF.PI), (new(to.X - round, from.Y + round), 1.5f * MathF.PI), (to - new Vector2(round), 0), (new(from.X + round, to.Y - round), 0.5f * MathF.PI)])
        {
            for (var i = 0; i <= 5; i++)
                points.Add(corner + (round * new Vector2(MathF.Cos(angle + (i * MathF.PI / 10)), MathF.Sin(angle + (i * MathF.PI / 10)))));
        }

        points.Add(points[0]);
        this.Stitches(points, Stitch * this.Scale, Gap * this.Scale, Thick * this.Scale, Colour(colour), false);
    }

    /// <summary>Draws along a line on the screen, a piece at a time.</summary>
    public void Stitches(IReadOnlyList<Vector2> points, float stitch, float gap, float thick, uint colour, bool roundEnds)
    {
        var all = 0f;
        for (var i = 1; i < points.Count; i++)
            all += Vector2.Distance(points[i - 1], points[i]);
        var step = all / MathF.Max(1, MathF.Round(all / (stitch + gap))); // so the last one is as long as the others
        var share = step * stitch / (stitch + gap);
        float done = 0, at = step - share; // where the next stitch begins
        var isOn = false;
        List<Vector2> piece = [], ends = []; // the round ends come last, because a circle would lose the line that is not finished yet
        for (var i = 1; i < points.Count; i++)
        {
            var (from, way) = (points[i - 1], points[i] - points[i - 1]);
            var length = way.Length();
            if (length == 0)
                continue;
            way /= length;
            if (isOn)
                Add(from);
            while (at <= done + length)
            {
                var place = from + (way * (at - done));
                Add(place);
                if (isOn)
                    Finish();
                at += isOn ? step - share : share;
                isOn = !isOn;
            }

            done += length;
        }

        if (isOn)
        {
            Add(points[^1]);
            Finish();
        }

        foreach (var end in ends)
            Canvas.AddCircleFilled(end, thick / 2, colour);

        // Two places that are almost the same have no direction between them, and that makes a spike.
        void Add(Vector2 place)
        {
            if (piece.Count == 0 || Vector2.DistanceSquared(piece[^1], place) > 0.25f)
                piece.Add(place);
        }

        void Finish()
        {
            foreach (var place in piece)
                Canvas.PathLineTo(place);
            Canvas.PathStroke(colour, ImDrawFlags.None, thick);
            if (roundEnds)
                ends.AddRange([piece[0], piece[^1]]);
            piece.Clear();
        }
    }

    public void Across(float x, float y, float width) => this.Strip(x, y, width, 1, this.Ink.Line);

    public void Down(float x, float y, float height, Vector4? colour = null)
    {
        var from = Round(this.At(x, y));
        Canvas.AddRectFilled(from, from + new Vector2(MathF.Max(1, MathF.Round(this.Scale)), MathF.Round(height * this.Scale)), Colour(colour ?? this.Ink.Line));
    }

    public void Circle(float x, float y, float radius, Vector4 colour) => Canvas.AddCircleFilled(this.At(x, y), radius * this.Scale, Colour(colour), 0);

    public void Ring(float x, float y, float radius, Vector4 colour, float thickness) => Canvas.AddCircle(this.At(x, y), (radius - (thickness / 2)) * this.Scale, Colour(colour), 0, thickness * this.Scale);

    /// <summary>How much of something is done.</summary>
    public void Progress(float x, float y, float width, float share, float height = 4)
    {
        this.Box(x, y, width, height, height / 2, this.Ink.Lit);
        if (share > 0)
            this.Box(x, y, MathF.Max(height, width * MathF.Min(1, share)), height, height / 2, this.Ink.Accent);
    }

    /// <summary>A coloured patch for a dye.</summary>
    /// <param name="colour">Null for none.</param>
    public void Patch(float x, float y, float side, float rounding, Vector4? colour)
    {
        if (colour is { } dye)
            this.Box(x, y, side, side, rounding, dye);
        this.Frame(x, y, side, side, rounding, colour == null ? this.Ink.Text4 : this.Ink.Edge);
    }

    /// <summary>Makes a coloured patch shine like metal.</summary>
    public unsafe void Gloss(float x, float y, float side)
    {
        const float Edge = 2;
        uint light = Colour(new Vector4(1, 1, 1, 0.5f)), none = Colour(new Vector4(1, 1, 1, 0));
        Vector2 from = Round(this.At(x + Edge, y + Edge)), to = Round(this.At(x + side - Edge, y + side - Edge));
        // Brightest from the lower left to the upper right, and nothing in the other two corners.
        var (canvas, white) = (Canvas, ImGui.GetFontTexUvWhitePixel());
        canvas.PrimReserve(6, 4);
        var first = (ushort)canvas.VtxCurrentIdx;
        foreach (var corner in (ReadOnlySpan<int>)[0, 1, 2, 1, 3, 2])
            canvas.PrimWriteIdx((ushort)(first + corner));
        canvas.PrimWriteVtx(from, white, none);
        canvas.PrimWriteVtx(new Vector2(to.X, from.Y), white, light);
        canvas.PrimWriteVtx(new Vector2(from.X, to.Y), white, light);
        canvas.PrimWriteVtx(to, white, none);
    }

    /// <summary>Goes around while something is on its way.</summary>
    public void Spinner(float x, float y, float size)
    {
        var (middle, radius, thick) = (this.At(x, y), 0.4f * size * this.Scale, size * 0.12f * this.Scale);
        Canvas.AddCircle(middle, radius, Colour(this.Ink.Text with { W = 0.16f }), 0, thick);
        var turn = (float)(ImGui.GetTime() * 4.5 % MathF.Tau);
        Canvas.PathArcTo(middle, radius, turn, turn + 1.35f, 16);
        Canvas.PathStroke(Colour(this.Ink.Accent), ImDrawFlags.None, thick);
    }

    // ---- Pictures

    public void Icon(Sketch sketch, float x, float y, float size, Vector4 colour, float width = 2)
    {
        if (shelf.Find(sketch, size, width) is not { } place)
            return;
        var from = Round(this.At(x - (size / 2), y - (size / 2)));
        Canvas.AddImage(shelf.Texture!.Handle, from, from + Round(new Vector2(size * this.Scale)), place.From, place.To, Colour(colour));
    }

    /// <summary>A thing from the workshop in the two colours of the thread.</summary>
    /// <param name="size">Pixels of the design for its room, which is a square.</param>
    /// <param name="ground">What is behind it.</param>
    public void Thing(Thing thing, float x, float y, float size, Vector4 ground)
        => this.Thing(thing, x, y + (size * -5 / 142), size / 142, this.Ink.Start, this.Ink.End, ground, 0);

    /// <param name="scale">Pixels of the design for one of the drawing, which is about 100 high.</param>
    /// <param name="turn">In degrees, clockwise.</param>
    public unsafe void Thing(Thing thing, float x, float y, float scale, Vector4 first, Vector4 second, Vector4 ground, float turn)
    {
        if (shelf.Find(thing, scale) is not { } place)
            return;
        var texture = shelf.Texture!.Handle;
        var canvas = Canvas;
        var unit = scale * this.Scale;
        var middle = this.At(x, y);
        var size = Round((Shelf.To - Shelf.From) * unit);
        var from = turn == 0 ? Round(middle + (Shelf.From * unit)) : middle + (Shelf.From * unit);
        Span<Vector2> corners = [from, from + new Vector2(size.X, 0), from + size, from + new Vector2(0, size.Y)];
        if (turn != 0)
        {
            var (sine, cosine) = MathF.SinCos(turn * MathF.PI / 180);
            foreach (ref var corner in corners)
            {
                var way = corner - middle;
                corner = middle + new Vector2((way.X * cosine) - (way.Y * sine), (way.X * sine) + (way.Y * cosine));
            }
        }

        Add(place.GroundFrom, place.GroundTo, corners, Colour(ground));
        var start = canvas.VtxBuffer.Size;
        Add(place.From, place.To, corners, Colour(first));
        if (first == second || canvas.VtxBuffer.Size != start + 4)
            return;
        var between = Colour(Vector4.Lerp(first, second, 0.5f));
        canvas.VtxBuffer.Data[start + 1].Col = canvas.VtxBuffer.Data[start + 3].Col = between;
        canvas.VtxBuffer.Data[start + 2].Col = Colour(second);

        void Add(Vector2 a, Vector2 b, Span<Vector2> at, uint colour) => canvas.AddImageQuad(texture, at[0], at[1], at[2], at[3], a, new Vector2(b.X, a.Y), b, new Vector2(a.X, b.Y), colour);
    }

    /// <summary>An icon of the game, or an empty place.</summary>
    /// <param name="ring">Null for the usual one.</param>
    public void Item(uint icon, float x, float y, float side, Vector4? ring = null, float thickness = 1)
    {
        Vector2 from = Round(this.At(x, y)), to = from + Round(new Vector2(side * this.Scale));
        var rounding = MathF.Max(3, side * 0.12f) * this.Scale;
        if (icon != 0 && Plugin.TextureProvider.GetFromGameIcon(icon).GetWrapOrEmpty() is { } texture)
            Canvas.AddImageRounded(texture.Handle, from, to, Vector2.Zero, Vector2.One, Colour(Vector4.One), rounding, ImDrawFlags.RoundCornersAll);
        else
            Canvas.AddRectFilled(from, to, Colour(this.Ink.Field), rounding);
        var thick = MathF.Max(1, MathF.Round(thickness * this.Scale));
        var outside = new Vector2(thickness > 1 ? thick / 2 : 0.5f);
        Canvas.AddRect(from - outside + new Vector2(0.5f), to + outside - new Vector2(0.5f), Colour(ring ?? this.Ink.Edge), rounding, ImDrawFlags.RoundCornersAll, thick);
    }

    /// <summary>A picture that was made for this size, with round corners.</summary>
    public void Picture(ImTextureID texture, float x, float y, float width, float height, float rounding, float strength = 1)
        => Canvas.AddImageRounded(texture, Round(this.At(x, y)), Round(this.At(x + width, y + height)), Vector2.Zero, Vector2.One, Colour(new Vector4(1, 1, 1, strength)), rounding * this.Scale, ImDrawFlags.RoundCornersAll);

    /// <summary>A small round sign for how something stands.</summary>
    /// <param name="x">Its middle.</param>
    public void Sign(Sign sign, float x, float y, float size)
    {
        if (sign is { Mark: Mark.None, IsItem: true })
        {
            this.Item(sign.Icon, x - (size / 2), y - (size / 2), size);
            return;
        }

        var (sketch, colour) = sign.Mark switch
        {
            Mark.Good => (Sketch.Check, this.Ink.Good),
            Mark.Elsewhere => (Sketch.Check, this.Ink.Warning),
            Mark.Old => (Sketch.Sync, this.Ink.Warning),
            Mark.Wait => (Sketch.Sync, this.Ink.Text4),
            _ => (Sketch.Cross, this.Ink.Text4),
        };
        this.Circle(x, y, size / 2, colour with { W = colour.W * 0.18f });
        this.Icon(sketch, x, y, MathF.Round(size * 0.62f), colour, 2.6f);
    }

    // ---- Words

    /// <param name="middle">Of the height of the line.</param>
    public void Write(string text, Font font, Vector4 colour, float x, float middle)
    {
        if (text.Length == 0)
            return;
        using var used = this.Use(font, text, out var size);
        var current = ImGui.GetFont();
        var place = Round(this.At(x, middle + (0.335f * SizeOf(font)))) - new Vector2(0, MathF.Round(current.Ascent * size / current.FontSize));
        Canvas.AddText(current, size, place, Colour(colour), text);
        if (this.Wrote is { } wrote)
            wrote(text, this.At(x, middle - (0.37f * SizeOf(font))), this.At(x, middle + (0.45f * SizeOf(font))) + new Vector2(ImGui.CalcTextSize(text).X * size / ImGui.GetFontSize(), 0));
    }

    public void Centred(string text, Font font, Vector4 colour, float x, float middle) => this.Write(text, font, colour, x - (this.WidthOf(text, font) / 2), middle);

    /// <returns>Where the words start.</returns>
    public float AtRight(string text, Font font, Vector4 colour, float end, float middle)
    {
        var start = end - this.WidthOf(text, font);
        this.Write(text, font, colour, start, middle);
        return start;
    }

    /// <summary>A single line. If it does not fit, the mouse shows the rest.</summary>
    /// <returns>Where the words end.</returns>
    public float Line(string text, Font font, Vector4 colour, float x, float middle, float end, bool centred = false)
    {
        var shown = this.Fit(text, font, end - x);
        var width = this.WidthOf(shown, font);
        var start = centred ? x + ((end - x - width) / 2) : x;
        this.Write(shown, font, colour, start, middle);
        if (shown != text && this.Points(x, middle - 9, end - x, 18))
            this.Tooltip(text);
        return start + width;
    }

    /// <summary>As many lines as it takes.</summary>
    /// <returns>The end of the last one.</returns>
    public float Paragraph(string text, Font font, Vector4 colour, float x, float top, float end, bool centred = false)
    {
        if (text.Length == 0)
            return top;
        var height = HeightOf(font);
        foreach (var line in this.Wrap(text, font, end - x))
        {
            if (centred)
                this.Centred(line, font, colour, (x + end) / 2, top + (height / 2));
            else
                this.Write(line, font, colour, x, top + (height / 2));
            top += height;
        }

        return top;
    }

    /// <summary>A sign and a few words next to it.</summary>
    /// <param name="wraps">They may take more than a line.</param>
    /// <returns>The end of the last line.</returns>
    public float Said(State state, float x, float top, float end, Font font = Font.Text14, bool wraps = false)
    {
        const float Side = 18, Gap = 6;
        this.Sign(state.Sign, x + (Side / 2), top + 10, Side);
        var colour = this.Ink.Of(state.Tone);
        if (wraps)
            return this.Paragraph(state.Words, font, colour, x + Side + Gap, top, end);
        this.Line(state.Words, font, colour, x + Side + Gap, top + 10, end);
        return top + 20;
    }

    /// <summary>Of a line in a <see cref="Paragraph"/>.</summary>
    public static float HeightOf(Font font) => MathF.Round(SizeOf(font) * 1.4f);

    public float WidthOf(string text, Font font)
    {
        if (text.Length == 0)
            return 0;
        using var used = this.Use(font, text, out var size);
        return ImGui.CalcTextSize(text).X * size / ImGui.GetFontSize() / this.Scale;
    }

    /// <summary>Shortens a text until it fits.</summary>
    public string Fit(string text, Font font, float width)
    {
        using var used = this.Use(font, text, out var size);
        var room = width * this.Scale * ImGui.GetFontSize() / size;
        if (ImGui.CalcTextSize(text).X <= room)
            return text;
        while (text.Length > 1 && ImGui.CalcTextSize(text + "...").X > room)
            text = text[..^1];
        return text.TrimEnd(' ', ',', '.') + "...";
    }

    /// <summary>Breaks a text into lines.</summary>
    public List<string> Wrap(string text, Font font, float width)
    {
        using var used = this.Use(font, text, out var size);
        var room = width * this.Scale * ImGui.GetFontSize() / size;
        var lines = new List<string>();
        foreach (var part in text.Split('\n'))
        {
            var line = string.Empty;
            foreach (var word in Gap().Split(part))
            {
                var longer = line.Length == 0 ? word : $"{line} {word}";
                if (line.Length > 0 && ImGui.CalcTextSize(longer).X > room)
                {
                    lines.Add(line);
                    longer = word;
                }

                line = longer;
            }

            lines.Add(line);
        }

        return lines;
    }

    // ---- What the player can use

    /// <summary>A place that reacts to the mouse.</summary>
    public (bool Clicked, bool Hovered, bool Held) Area(string id, float x, float y, float width, float height)
    {
        ImGui.SetCursorScreenPos(this.At(x, y));
        var clicked = ImGui.InvisibleButton(id, Vector2.Max(Vector2.One, new Vector2(width, height) * this.Scale));
        this.Seen?.Invoke(id, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        var hovered = ImGui.IsItemHovered();
        if (hovered)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        return (clicked, hovered, ImGui.IsItemActive());
    }

    /// <summary>A place for both buttons of the mouse. It stays the last item.</summary>
    public void Grip(string id, float x, float y, float width, float height)
    {
        ImGui.SetCursorScreenPos(this.At(x, y));
        ImGui.InvisibleButton(id, new Vector2(width, height) * this.Scale, ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight);
        this.Seen?.Invoke(id, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    }

    /// <summary>Whether the mouse is over something that explains itself but cannot be clicked.</summary>
    public bool Points(float x, float y, float width, float height)
        => ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(this.At(x, y), this.At(x + width, y + height));

    public float WidthOfButton(string label, Font font = Font.Bold14, bool hasIcon = false) => MathF.Ceiling(this.WidthOf(label, font) + 22 + (hasIcon ? 21 : 0));

    /// <param name="width">0 for as wide as its words need it.</param>
    /// <param name="id">For one whose label changes or is there twice.</param>
    /// <param name="works">A button that does not work is pale, but can still explain itself.</param>
    public bool Button(string label, Role role, float x, float y, float width = 0, float height = 28, Font font = Font.Bold14, Sketch? icon = null, bool works = true, string? id = null, string tooltip = "", Vector4? ink = null)
    {
        if (width == 0)
            width = this.WidthOfButton(label, font, icon != null);
        var (clicked, hovered, held) = this.Area(id ?? label, x, y, width, height);
        if (hovered && !works)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Arrow);
        var lit = hovered && works && !held;
        var (ground, words) = role switch
        {
            Role.Primary => (lit ? Vector4.Lerp(this.Ink.Accent, this.Ink.Text, 0.2f) : this.Ink.Accent, this.Ink.OnAccent),
            Role.Danger => (this.Ink.Bad with { W = lit ? 0.28f : 0.17f }, this.Ink.Bad),
            Role.Quiet => (lit ? this.Ink.Field : default, this.Ink.Text2),
            _ => (lit ? this.Ink.Lit : this.Ink.Field, this.Ink.Text),
        };
        words = ink ?? words;
        var share = works ? 1 : Faint;
        if (ground.W > 0)
            this.Box(x, y, width, height, 4, ground with { W = ground.W * share });
        var start = x + ((width - this.WidthOf(label, font) - (icon == null ? 0 : label.Length == 0 ? 15 : 21)) / 2);
        if (icon is { } sketch)
        {
            this.Icon(sketch, start + 7.5f, y + (height / 2), 15, words with { W = words.W * share });
            start += 21;
        }

        this.Write(label, font, words with { W = words.W * share }, start, y + (height / 2));
        if (hovered && tooltip.Length > 0)
            this.Tooltip(tooltip);
        return clicked && works;
    }

    /// <summary>A button that is only a sign.</summary>
    public bool IconButton(string id, Sketch icon, float x, float y, float side, string tooltip, bool isOn = false, float size = 17, bool works = true)
    {
        var (clicked, hovered, _) = this.Area(id, x, y, side, side);
        if (isOn || (hovered && works))
            this.Box(x, y, side, side, 4, this.Ink.Field);
        var colour = isOn ? this.Ink.Accent : hovered && works ? this.Ink.Text : this.Ink.Text2;
        this.Icon(icon, x + (side / 2), y + (side / 2), size, works ? colour : colour with { W = Faint });
        if (hovered && tooltip.Length > 0)
            this.Tooltip(tooltip);
        return clicked && works;
    }

    /// <summary>Choices next to each other, of which one is taken.</summary>
    /// <param name="width">0 for as wide as the words need it.</param>
    /// <param name="ground">What is behind it, which is darker.</param>
    /// <param name="ids">Names that stay the same while the words change.</param>
    /// <param name="dead">The first one that does not work, and all after it.</param>
    /// <returns>The one that was clicked or null, and where it ends.</returns>
    public (int? Clicked, float End) Segment(IReadOnlyList<string> names, int chosen, float x, float y, float height = 26, Font font = Font.Bold14, float width = 0, IReadOnlyList<string>? ids = null, Vector4? ground = null, int dead = int.MaxValue)
    {
        const float Air = 2, Gap = 1, Side = 10;
        var each = width == 0 ? [.. names.Select(name => this.WidthOf(name, font) + (2 * Side))] : names.Select(_ => (width - (2 * Air) - ((names.Count - 1) * Gap)) / names.Count).ToList();
        if (width != 0 && names.Select(name => this.WidthOf(name, font) + 8).ToList() is var needs && needs.Zip(each).Any(pair => pair.First > pair.Second))
        {
            // A long name takes the room from the short ones.
            var free = (each.Sum() - needs.Sum()) / names.Count;
            each = [.. needs.Select(need => need + free)];
        }

        var all = each.Sum() + ((names.Count - 1) * Gap) + (2 * Air);
        this.Box(x, y, all, height, 5, ground ?? this.Ink.Window);
        int? result = null;
        var at = x + Air;
        foreach (var (i, name) in names.Index())
        {
            var (clicked, hovered, _) = this.Area(ids?[i] ?? name, at, y, each[i], height);
            if (i == chosen)
                this.Box(at, y + Air, each[i], height - (2 * Air), 3, this.Ink.Field);
            this.Centred(name, font, i == chosen ? this.Ink.Text : i >= dead ? this.Ink.Text3 with { W = Faint } : hovered ? this.Ink.Text2 : this.Ink.Text3, at + (each[i] / 2), y + (height / 2));
            if (clicked && i < dead)
                result = i;
            at += each[i] + Gap;
        }

        return (result, x + all);
    }

    /// <summary>A line to type in.</summary>
    /// <param name="clears">It has a cross that empties it.</param>
    public bool Field(string id, Sketch icon, string hint, ref string text, int length, float x, float y, float width, float height, Font font = Font.Text14, ImGuiInputTextFlags flags = ImGuiInputTextFlags.None, bool clears = false)
    {
        this.Box(x, y, width, height, 4, this.Ink.Field);
        this.Icon(icon, x + 16, y + (height / 2), 14, this.Ink.Text4);
        var right = x + width - 9;
        if (clears && text.Length > 0)
        {
            right -= 22;
            if (this.IconButton($"{id} clear", Sketch.Cross, x + width - height + 2, y + 2, height - 4, "Clear the search", size: 14))
                text = string.Empty;
        }

        var left = x + 30;
        var air = MathF.Floor((height - SizeOf(font)) / 2 * this.Scale * 0.8f); // above and below the text, so there is more to click on
        using var used = this.Use(font, text.Length > 0 ? text : hint, out var size);
        var current = ImGui.GetFont();
        ImGui.SetWindowFontScale(size / ImGui.GetFontSize());
        var baseline = Round(this.At(left, y + (height / 2) + (0.335f * SizeOf(font))));
        ImGui.SetCursorScreenPos(baseline - new Vector2(0, MathF.Round(current.Ascent * size / current.FontSize) + air));
        ImGui.SetNextItemWidth((right - left) * this.Scale);
        bool result;
        using (ImRaii.PushColor(ImGuiCol.Text, this.Ink.Text).Push(ImGuiCol.TextDisabled, this.Ink.Text4).Push(ImGuiCol.FrameBg, 0u).Push(ImGuiCol.FrameBgHovered, 0u).Push(ImGuiCol.FrameBgActive, 0u))
        using (ImRaii.PushStyle(ImGuiStyleVar.FramePadding, new Vector2(0, air)).Push(ImGuiStyleVar.FrameBorderSize, 0))
            result = ImGui.InputTextWithHint(id, this.Shorten(hint, font, right - left), ref text, length, flags);
        this.Seen?.Invoke(id, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SetWindowFontScale(1);
        return result;
    }

    /// <summary>On or off.</summary>
    public void Switch(bool isOn, float x, float middle)
    {
        this.Box(x, middle - 9, 32, 18, 9, isOn ? this.Ink.Accent : this.Ink.Lit);
        this.Circle(isOn ? x + 23 : x + 9, middle, 7, isOn ? this.Ink.OnAccent : this.Ink.Text3);
    }

    /// <summary>A part of the page that scrolls when it needs more room than there is.</summary>
    /// <param name="draw">Gets the place to start and the right end, and returns where it stopped.</param>
    /// <param name="margin">Free room at the right, where the bar for scrolling goes.</param>
    public void List(string id, float left, float top, float width, float height, Func<float, float, float, float> draw, float margin = 14, bool fromTop = false)
    {
        ImGui.SetCursorScreenPos(this.At(left, top));
        using var bar = ImRaii.PushStyle(ImGuiStyleVar.ScrollbarSize, MathF.Max(5, MathF.Round(8 * this.Scale))).Push(ImGuiStyleVar.ScrollbarRounding, 4 * this.Scale);
        using var list = ImRaii.Child(id, new Vector2(width, height) * this.Scale);
        if (!list)
            return;
        if (fromTop)
            ImGui.SetScrollY(0);
        var start = this.From(ImGui.GetCursorScreenPos());
        var y = draw(start.X, start.Y, start.X + width - margin);
        ImGui.SetCursorScreenPos(this.At(start.X, start.Y));
        ImGui.Dummy(new Vector2(1, MathF.Floor((y - start.Y) * this.Scale)));
    }

    /// <summary>Draws what is in front first, and then what is behind it: that is how large a card is before its background is drawn.</summary>
    /// <param name="front">Returns what the background needs to know.</param>
    public void Behind<T>(Func<T> front, Action<T> behind)
    {
        var canvas = Canvas;
        canvas.ChannelsSplit(2);
        canvas.ChannelsSetCurrent(1);
        var result = front();
        canvas.ChannelsSetCurrent(0);
        behind(result);
        canvas.ChannelsMerge();
    }

    /// <summary>Something the player has to answer, in front of the page.</summary>
    /// <param name="draw">Gets the place to start and the right end, and returns where it stopped.</param>
    public void Slip(string id, float top, float width, Func<float, float, float, float> draw)
    {
        const float AirX = 22, AirY = 20;
        // The lists on the page are windows of their own, and those are in front of what is drawn on the page. So this is one too, and as the last one it is on top.
        ImGui.SetCursorScreenPos(this.At(0, top));
        using var slip = ImRaii.Child(id, this.At(Size.X, Size.Y) - this.At(0, top), false, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (!slip)
            return;
        this.Box(0, top, Size.X, Size.Y - top, 0, this.Ink.Page with { W = 0.74f });
        var isKnown = this.heights.TryGetValue(id, out var height);
        float x = (Size.X - width) / 2, y = isKnown ? top + ((Size.Y - top - height) / 2) : 2 * Size.Y; // out of sight until it is known how high it is
        this.Shade(x, y, width, height, 8);
        this.Card(x, y, width, height, this.Ink.Edge, rounding: 8);
        this.heights[id] = draw(x + AirX, y + AirY, x + width - AirX) + AirY - y;
    }

    /// <summary>A small window in front of the page. It opens with <see cref="ImGui.OpenPopup(ImU8String)"/>, and a click next to it closes it.</summary>
    /// <param name="height">Use 0 to have it as high as what is in it.</param>
    /// <param name="draw">Returns where it stopped.</param>
    /// <returns>Whether it is open.</returns>
    public bool Pop(string id, float x, float y, float width, float height, Vector4 fill, Func<float> draw)
    {
        const float Around = 30; // for the shadow
        if (height == 0)
            height = this.heights.GetValueOrDefault(id, 1);
        ImGui.SetNextWindowPos(Round(this.At(x - Around, y - Around)));
        ImGui.SetNextWindowSize(new Vector2(width + (2 * Around), height + (2 * Around)) * this.Scale);
        using var style = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Vector2.Zero).Push(ImGuiStyleVar.PopupBorderSize, 0);
        using var colour = ImRaii.PushColor(ImGuiCol.PopupBg, 0u);
        using var window = ImRaii.Popup(id, ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (!window)
            return false;
        this.Shade(x, y, width, height, 8);
        this.Card(x, y, width, height, this.Ink.Edge, fill, 8);
        this.heights[id] = draw() - y;
        return true;
    }

    /// <summary>The shadow of something that is in front of the page.</summary>
    public void Shade(float x, float y, float width, float height, float rounding)
    {
        const int Steps = 9;
        var dark = new Vector4(0, 0, 0, this.Ink.Window.X > 0.5f ? 0.018f : 0.055f); // on light colours it shows a lot more
        for (var i = Steps; i > 0; i--)
        {
            var out_ = i * 3;
            this.Box(x - out_, y - out_ + 8, width + (2 * out_), height + (2 * out_), rounding + out_, dark);
        }
    }

    /// <summary>The first line says what it is about.</summary>
    public void Tooltip(string text)
    {
        const float Most = 400;
        var parts = text.Split('\n');
        var lines = parts.SelectMany((part, i) => this.Wrap(part, FontAt(i), Most).Select(line => (Line: line, First: i == 0))).ToList();
        var width = lines.Max(line => this.WidthOf(line.Line, line.First ? FontAt(0) : Font.Text14));
        const float Row = 19;
        using var style = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(11, 8) * this.Scale).Push(ImGuiStyleVar.PopupRounding, 5 * this.Scale).Push(ImGuiStyleVar.PopupBorderSize, 1).Push(ImGuiStyleVar.WindowRounding, 5 * this.Scale).Push(ImGuiStyleVar.WindowBorderSize, 1);
        using var colours = ImRaii.PushColor(ImGuiCol.PopupBg, this.Ink.Bar).Push(ImGuiCol.Border, this.Ink.Edge);
        using var tooltip = ImRaii.Tooltip();
        var start = this.From(ImGui.GetCursorScreenPos());
        ImGui.Dummy(new Vector2(width, lines.Count * Row) * this.Scale);
        foreach (var (i, (line, first)) in lines.Index())
            this.Write(line, first ? FontAt(0) : Font.Text14, first ? this.Ink.Text : this.Ink.Text3, start.X, start.Y + (i * Row) + (Row / 2));

        Font FontAt(int line) => line == 0 && parts.Length > 1 ? Font.Bold14 : Font.Text14;
    }

    public static uint Colour(Vector4 colour) => ImGui.GetColorU32(colour);

    public static Vector2 Round(Vector2 place) => new(MathF.Round(place.X), MathF.Round(place.Y));

    private string Shorten(string hint, Font font, float width) => this.WidthOf(hint, font) <= width ? hint : this.Fit(hint, font, width);

    private void Strip(float x, float y, float width, float height, Vector4 colour)
    {
        var from = Round(this.At(x, y));
        Canvas.AddRectFilled(from, new Vector2(MathF.Round(this.At(x + width, 0).X), from.Y + MathF.Max(1, MathF.Round(height * this.Scale))), Colour(colour));
    }

    // Text in letters the font does not have stays in the font of Dalamud, which is smaller for the same height of a line.
    private IDisposable? Use(Font font, string text, out float size)
    {
        var covered = Lettering.Covers(text);
        size = SizeOf(font) * this.Scale * (covered ? Lettering.Line : 1.45f);
        return covered ? lettering.Push((int)font) : null;
    }

    // Where a line can end: not in the middle of "(11.6, 11.2)".
    [GeneratedRegex(@" (?![^()]{0,12}\))")]
    private static partial Regex Gap();
}
