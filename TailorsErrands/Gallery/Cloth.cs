using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace TailorsErrands.Gallery;

/// <summary>What a piece of cloth or a knot on the map stands for.</summary>
internal enum Progress
{
    On,

    /// <summary>It is its turn.</summary>
    Now,

    /// <summary>Not yet.</summary>
    Off,
    Done,
    Bad,

    /// <summary>Not at all. Only its outline is there.</summary>
    Never,
}

/// <summary>A piece of cloth, and where on a map it lies.</summary>
internal readonly record struct Isle(float X, float Y, float Across, float Down)
{
    public Vector2 Middle => new(this.X, this.Y);

    /// <summary>A place near its edge.</summary>
    /// <param name="angle">0 is at the right, and it goes around clockwise.</param>
    public Vector2 Edge(float angle, float share = 0.9f) => this.Middle + (share * new Vector2(this.Across * MathF.Cos(angle), this.Down * MathF.Sin(angle)));
}

/// <summary>Draws maps: pieces of cloth on a dark ground, and the thread that goes from one to the next. Draw the cloth first, then the thread, and the knots last.</summary>
/// <param name="x">Where the map is in the design. Every other place is measured from there.</param>
internal readonly struct Cloth(Easel easel, float x, float y, float width, float height)
{
    private const int Sides = 96;

    private static readonly Dictionary<(float, float, int), (Vector2[] Points, Vector2 Hub, Vector2[] Corners)> Cut = [];

    private Palette Ink => easel.Ink;

    /// <summary>The colour of the thread at a place.</summary>
    public Vector4 ColourAt(float across) => this.Ink.Thread((across - 20) / (width - 40));

    /// <summary>The thing that shows what a piece of cloth stands for.</summary>
    public void Put(Thing thing, Isle isle, Progress state, float size = 0.85f, Vector2 aside = default)
    {
        var colour = state switch { Progress.Never => this.Ink.Page, Progress.Off => this.Ink.Field, _ => this.ColourAt(isle.X + aside.X) };
        var ground = state switch { Progress.Never => this.Ink.Edge, Progress.Off => this.Ink.Text3, _ => this.Ink.Page };
        this.Put(thing, isle.X + aside.X, isle.Y + aside.Y, size, colour, ground);
    }

    /// <param name="seed">Every piece of cloth has its own shape.</param>
    /// <param name="lit">The mouse is over it.</param>
    /// <param name="shade">Another colour for each place on the map.</param>
    public unsafe void Isle(Isle isle, int seed, Progress state, bool lit = false, Func<Vector2, Vector4>? shade = null)
    {
        var (points, hub, corners) = Shape(isle.Across, isle.Down, seed);
        var (origin, scale) = (easel.At(x + isle.X, y + isle.Y), easel.Scale);
        if (state == Progress.Never)
        {
            var outline = points.Append(points[0]).Select(point => origin + (point * scale * 0.96f)).ToList();
            easel.Stitches(outline, 11 * scale, 9 * scale, 3.5f * scale, Easel.Colour(this.Ink.Edge), true);
            return;
        }

        // The colours run across the whole map, so each corner has its own. That takes drawing the triangles by hand.
        var canvas = ImGui.GetWindowDrawList();
        var white = ImGui.GetFontTexUvWhitePixel();
        canvas.PrimReserve(Sides * 9, (2 * Sides) + 1);
        var first = (ushort)canvas.VtxCurrentIdx;
        for (var i = 0; i < Sides; i++)
        {
            var (here, next) = ((ushort)(first + 1 + (2 * i)), (ushort)(first + 1 + (2 * ((i + 1) % Sides))));
            foreach (var corner in (ReadOnlySpan<ushort>)[first, here, next, here, (ushort)(here + 1), (ushort)(next + 1), here, (ushort)(next + 1), next])
                canvas.PrimWriteIdx(corner);
        }

        var me = this;
        canvas.PrimWriteVtx(origin + (hub * scale), white, Easel.Colour(Shade(hub)));
        for (var i = 0; i < Sides; i++)
        {
            var along = points[(i + 1) % Sides] - points[(i + Sides - 1) % Sides];
            var outside = Vector2.Normalize(new Vector2(along.Y, -along.X)) / 2;
            var (place, colour) = (origin + (points[i] * scale), Shade(points[i]));
            canvas.PrimWriteVtx(place - outside, white, Easel.Colour(colour));
            canvas.PrimWriteVtx(place + outside, white, Easel.Colour(colour with { W = 0 }));
        }

        foreach (var at in (ReadOnlySpan<int>)[0, 4, 7])
            canvas.AddLine(origin + (hub * scale), origin + ((hub + ((corners[at] - hub) * 1.14f)) * scale), Easel.Colour(this.Ink.Page), 4.5f * scale);

        Vector4 Shade(Vector2 at)
        {
            if (state == Progress.Off)
                return me.Ink.Field;
            var colour = shade != null ? shade(isle.Middle + at) : me.ColourAt(isle.X + at.X + (0.25f * (at.Y + isle.Y) * me.Slope));
            return lit ? Vector4.Lerp(colour, me.Ink.Text, 0.18f) : colour;
        }
    }

    // The colours run a little downwards, too.
    private float Slope => height / width;

    /// <summary>A thing on the map.</summary>
    public void Put(Thing thing, float across, float down, float size, Vector4? colour = null, Vector4? ground = null, float turn = 0)
    {
        var cloth = colour ?? this.ColourAt(across);
        easel.Thing(thing, x + across, y + down, size, cloth, cloth, ground ?? this.Ink.Page, turn);
    }

    /// <summary>The line from one place to another, a little curved.</summary>
    /// <param name="bow">How far it swings to its right, in shares of its length.</param>
    public static Curve From(Vector2 from, Vector2 to, float bow)
    {
        var way = to - from;
        var aside = bow * 4 / 3 * new Vector2(-way.Y, way.X);
        return new Curve(from, from + (way * 0.28f) + aside, from + (way * 0.72f) + aside, to);
    }

    /// <summary>The room that the name of a place takes, as left, top, right and bottom.</summary>
    public Vector4 RoomFor(float across, float top, string title, string about, float room = 170)
    {
        var half = MathF.Min(room, MathF.Max(easel.WidthOf(title, Font.Bold15), easel.WidthOf(about, Font.Text13))) / 2;
        return new Vector4(across - half, top, across + half, top + (about.Length > 0 ? 36 : 18));
    }

    /// <summary>The line from one place to another that stays clear of the words and on the map, as well as that is possible.</summary>
    /// <param name="bow">How far it swings to its right when nothing is in the way.</param>
    public Curve Around(Vector2 from, Vector2 to, float bow, IReadOnlyList<Vector4> words)
    {
        const int Parts = 24;
        const float Air = 13, Rim = 12;
        var (best, least) = (From(from, to, bow), int.MaxValue);
        foreach (var share in (ReadOnlySpan<float>)[1, 1.7f, -1, 2.5f, -1.7f, 3.3f, -2.5f, 4.2f, -3.3f, -4.2f])
        {
            var curve = From(from, to, bow * share);
            var hits = 0;
            for (var i = 1; i < Parts; i++)
            {
                var at = curve.On((float)i / Parts);
                if (at.X < Rim || at.X > width - Rim || at.Y < 0 || at.Y > height)
                    hits++;
                foreach (var room in words)
                    hits += Touches(room, at, Air) ? 1 : 0;
            }

            if (hits < least)
                (best, least) = (curve, hits);
            if (hits == 0)
                break;
        }

        return best;
    }

    /// <summary>A place on a line where something fits without covering words. Null for none.</summary>
    /// <param name="size">How far it reaches to each side.</param>
    public static float? FreeOn(Curve curve, float size, IReadOnlyList<Vector4> words)
    {
        foreach (var share in (ReadOnlySpan<float>)[0.5f, 0.42f, 0.58f, 0.34f, 0.66f])
        {
            var at = curve.On(share);
            if (!words.Any(room => Touches(room, at, size)))
                return share;
        }

        return null;
    }

    private static bool Touches(Vector4 room, Vector2 at, float air) => at.X > room.X - air && at.X < room.Z + air && at.Y > room.Y - air && at.Y < room.W + air;

    /// <summary>A thread, or only stitches where it is not sewn yet.</summary>
    public void Thread(Curve curve, bool isSewn, Vector4? colour = null)
    {
        var middle = curve.On(0.5f);
        var points = new List<Vector2> { curve.A };
        PathReader.Bend(points, curve.A, curve.B, curve.C, curve.D, 28);
        for (var i = 0; i < points.Count; i++)
            points[i] = easel.At(x + points[i].X, y + points[i].Y);
        this.Pen(points, isSewn ? 23 : 20, this.Ink.Page);
        if (isSewn)
            this.Pen(points, 11, colour ?? this.ColourAt(middle.X));
        else
            easel.Stitches(points, 10 * easel.Scale, 10 * easel.Scale, 4 * easel.Scale, Easel.Colour(this.Ink.Text3), true);
    }

    /// <summary>A round place on the thread with a number, or with a sign for what became of it.</summary>
    public void Knot(Vector2 at, string words, Progress state, float radius = 17, bool lit = false)
    {
        var (across, down) = (x + at.X, y + at.Y);
        var colour = state switch { Progress.Now => this.Ink.Text, Progress.Off => this.Ink.Field, Progress.Done => this.Ink.Good, Progress.Bad => this.Ink.Bad, _ => this.ColourAt(at.X) };
        easel.Circle(across, down, radius + 6, this.Ink.Page);
        easel.Circle(across, down, lit ? radius + 2.5f : radius, colour);
        if (state == Progress.Done)
            easel.Icon(Sketch.Check, across, down, 22, this.Ink.Page, 4);
        else if (state == Progress.Bad)
            easel.Icon(Sketch.Cross, across, down, 22, this.Ink.Page, 4);
        else
            easel.Centred(words, Font.Bold18, state == Progress.Off ? this.Ink.Text3 : this.Ink.Page, across, down);
    }

    /// <summary>A single stitch with round ends.</summary>
    public void Stitch(List<Vector2> points, float thick, Vector4 colour)
    {
        for (var i = 0; i < points.Count; i++)
            points[i] = easel.At(x + points[i].X, y + points[i].Y);
        this.Pen(points, thick, colour);
        foreach (var end in (ReadOnlySpan<Vector2>)[points[0], points[^1]])
            ImGui.GetWindowDrawList().AddCircleFilled(end, thick / 2 * easel.Scale, Easel.Colour(colour));
    }

    /// <summary>The name of a place, below it.</summary>
    /// <param name="top">Where the words start.</param>
    public void Label(float across, float top, string title, string about, float room = 170)
    {
        easel.Line(title, Font.Bold15, this.Ink.Text, x + across - (room / 2), y + top + 9, x + across + (room / 2), true);
        easel.Line(about, Font.Text13, this.Ink.Text3, x + across - (room / 2), y + top + 27, x + across + (room / 2), true);
    }

    private void Pen(List<Vector2> points, float thick, Vector4 colour)
    {
        var canvas = ImGui.GetWindowDrawList();
        foreach (var point in points)
            canvas.PathLineTo(point);
        canvas.PathStroke(Easel.Colour(colour), ImDrawFlags.None, thick * easel.Scale);
    }

    // Eleven corners around the middle, each a little off, and round like thick cloth.
    private static (Vector2[] Points, Vector2 Hub, Vector2[] Corners) Shape(float across, float down, int seed)
    {
        const int Corners = 11;
        const float Hem = 8;
        if (Cut.TryGetValue((across, down, seed), out var known))
            return known;
        var dice = new Random(seed);
        var corners = new Vector2[Corners];
        for (var i = 0; i < Corners; i++)
        {
            var (sine, cosine) = MathF.SinCos(MathF.Tau * (i + Between(-0.28f, 0.28f)) / Corners);
            corners[i] = Between(0.86f, 1.06f) * new Vector2(across * cosine, down * sine);
        }

        var turn = dice.Next(Corners);
        var hub = new Vector2(across * Between(-0.14f, 0.14f), down * Between(-0.14f, 0.14f));
        var points = new Vector2[Sides];
        for (var i = 0; i < Sides; i++)
        {
            var (sine, cosine) = MathF.SinCos(MathF.Tau * i / Sides);
            var way = new Vector2(cosine, sine);
            float near = 0, far = (1.1f * MathF.Max(across, down)) + (2 * Hem);
            for (var step = 0; step < 18; step++)
            {
                var half = (near + far) / 2;
                (near, far) = IsOn(way * half) ? (half, far) : (near, half);
            }

            points[i] = way * near;
        }

        return Cut[(across, down, seed)] = (points, hub, [.. corners[turn..], .. corners[..turn]]);

        float Between(float low, float high) => low + ((high - low) * dice.NextSingle());

        bool IsOn(Vector2 at)
        {
            var inside = false;
            for (var i = 0; i < Corners; i++)
            {
                var (a, b) = (corners[i], corners[(i + 1) % Corners]);
                var way = b - a;
                if (Vector2.Distance(at, a + (way * Math.Clamp(Vector2.Dot(at - a, way) / way.LengthSquared(), 0, 1))) < Hem)
                    return true;
                if (a.Y > at.Y != b.Y > at.Y && at.X < a.X + (way.X * (at.Y - a.Y) / way.Y))
                    inside = !inside;
            }

            return inside;
        }
    }
}

/// <summary>A curved line by its four points.</summary>
internal readonly record struct Curve(Vector2 A, Vector2 B, Vector2 C, Vector2 D)
{
    public float Length => Vector2.Distance(this.A, this.D);

    /// <param name="share">From 0 to 1.</param>
    public Vector2 On(float share) => PathReader.On(this.A, this.B, this.C, this.D, share);

    /// <summary>Which way it goes at a place, in degrees.</summary>
    public float TurnAt(float share)
    {
        var way = this.On(share + 0.02f) - this.On(share - 0.02f);
        return MathF.Atan2(way.Y, way.X) * 180 / MathF.PI;
    }
}
