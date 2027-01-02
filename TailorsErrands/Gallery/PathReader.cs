using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace TailorsErrands.Gallery;

/// <summary>A line that is drawn without lifting the pen.</summary>
internal readonly record struct Trace(Vector2[] Points, bool IsClosed);

/// <summary>Reads the paths of SVG pictures, as far as the art in here needs it: lines, curves and arcs.</summary>
internal static partial class PathReader
{
    private const int Steps = 14; // for each curve

    public static List<Trace> Read(string path)
    {
        var traces = new List<Trace>();
        var points = new List<Vector2>();
        var tokens = Token().Matches(path);
        int next = 0;
        var command = 'M';
        Vector2 at = default, start = default, control = default;
        while (next < tokens.Count)
        {
            var isNew = char.IsLetter(tokens[next].ValueSpan[0]);
            if (isNew)
                command = tokens[next++].ValueSpan[0];
            var from = char.IsLower(command) ? at : default;
            var before = control;
            control = default;
            switch (char.ToUpperInvariant(command))
            {
                case 'M':
                    End(false);
                    points.Add(at = start = from + Pair());
                    command = char.IsLower(command) ? 'l' : 'L'; // what follows without a letter are lines
                    break;
                case 'L':
                    points.Add(at = from + Pair());
                    break;
                case 'H':
                    points.Add(at = at with { X = from.X + Number() });
                    break;
                case 'V':
                    points.Add(at = at with { Y = from.Y + Number() });
                    break;
                case 'C':
                    Curve(from + Pair(), from + Pair(), from + Pair());
                    break;
                case 'S':
                    Curve(before == default ? at : (2 * at) - before, from + Pair(), from + Pair());
                    break;
                case 'A':
                    var radius = Number();
                    (_, _) = (Number(), Number()); // the other radius, which is the same, and the turn
                    Arc(radius, Number() > 0, Number() > 0, from + Pair());
                    break;
                case 'Z':
                    at = start;
                    End(true);
                    points.Add(at);
                    break;
                default:
                    throw new FormatException($"{command} in {path}");
            }
        }

        End(false);
        return traces;

        float Number() => float.Parse(tokens[next++].ValueSpan, CultureInfo.InvariantCulture);

        Vector2 Pair() => new(Number(), Number());

        void End(bool closed)
        {
            if (points.Count > 1)
                traces.Add(new Trace([.. points], closed));
            points.Clear();
        }

        void Curve(Vector2 a, Vector2 b, Vector2 to)
        {
            Bend(points, at, a, b, to, Steps);
            (at, control) = (to, b);
        }

        void Arc(float radius, bool isLong, bool clockwise, Vector2 to)
        {
            var half = (to - at) / 2;
            var length = half.Length();
            if (length < 1e-4f)
                return;
            radius = MathF.Max(radius, length);
            var aside = MathF.Sqrt((radius * radius) - (length * length)) / length * new Vector2(-half.Y, half.X);
            var middle = at + half + (isLong == clockwise ? -aside : aside);
            float first = MathF.Atan2(at.Y - middle.Y, at.X - middle.X), sweep = MathF.Atan2(to.Y - middle.Y, to.X - middle.X) - first;
            if (clockwise && sweep < 0)
                sweep += MathF.Tau;
            else if (!clockwise && sweep > 0)
                sweep -= MathF.Tau;
            var steps = Math.Max(3, (int)(MathF.Abs(sweep) * 6));
            for (var i = 1; i < steps; i++)
                points.Add(middle + (radius * new Vector2(MathF.Cos(first + (sweep * i / steps)), MathF.Sin(first + (sweep * i / steps)))));
            points.Add(at = to);
        }
    }

    /// <summary>Adds the points of a curve, without the one it starts at.</summary>
    public static void Bend(List<Vector2> points, Vector2 from, Vector2 a, Vector2 b, Vector2 to, int steps)
    {
        for (var i = 1; i <= steps; i++)
            points.Add(On(from, a, b, to, (float)i / steps));
    }

    /// <param name="t">From 0 to 1.</param>
    public static Vector2 On(Vector2 from, Vector2 a, Vector2 b, Vector2 to, float t)
    {
        var rest = 1 - t;
        return (rest * rest * rest * from) + (3 * rest * rest * t * a) + (3 * rest * t * t * b) + (t * t * t * to);
    }

    [GeneratedRegex(@"[A-Za-z]|-?(\d+\.\d+|\.\d+|\d+)")]
    private static partial Regex Token();
}
