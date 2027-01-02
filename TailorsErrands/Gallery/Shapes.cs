using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace TailorsErrands.Gallery;

/// <summary>What a part of a picture is painted with. The real colours come later, when it is drawn.</summary>
internal enum Paint
{
    None,

    /// <summary>The colour of the thing.</summary>
    Cloth,

    /// <summary>The colour of what is behind it, for seams and outlines.</summary>
    Ground,
}

/// <summary>A path that is filled, and then drawn along with a pen.</summary>
internal readonly record struct Layer(string Path, Paint Fill, Paint Line = Paint.None, float Width = 0);

/// <summary>Things from a tailor's workshop. They are about 100 high, around the place where they are drawn.</summary>
internal enum Thing
{
    Raccoon,
    Form,
    Spool,
    Hanger,
    Scissors,
    Needle,
    Bag,
    Board,
    Gate,
    Scroll,
    Wardrobe,
    Chest,
    Satchel,
    Bell,
    Plate,
    House,
}

/// <summary>Small signs of a single line.</summary>
internal enum Sketch
{
    Hanger,
    Scissors,
    Coin,
    Sync,
    Shirt,
    Search,
    Link,
    Check,
    Cross,
    Right,
    Left,
    Gear,
    Out,
    Edit,
    Size,
    PlaceMainHand,
    PlaceOffHand,
    PlaceHead,
    PlaceHands,
    PlaceLegs,
    PlaceFeet,
    PlaceEars,
    PlaceNeck,
    PlaceWrists,
    PlaceRing,
    PlaceFace,
    PlaceParasol,
}

/// <summary>The drawings of the gallery, as paths.</summary>
internal static class Shapes
{
    public static IReadOnlyList<Layer> Of(Thing thing) => thing switch
    {
        Thing.Raccoon =>
        [
            new("M-44 -50 L-16 -36 C-6 -39 6 -39 16 -36 L44 -50 C49 -34 48 -22 45 -10 C52 2 54 10 58 20 C44 22 36 38 0 46 C-36 38 -44 22 -58 20 C-54 10 -52 2 -45 -10 C-48 -22 -49 -34 -44 -50 z", Paint.Cloth, Paint.Cloth, 5),
            new("M-37 -37 L-25 -30 C-31 -26 -34 -21 -36 -15 C-38 -23 -39 -30 -37 -37 z M37 -37 L25 -30 C31 -26 34 -21 36 -15 C38 -23 39 -30 37 -37 z", Paint.Ground),
            new("M-6 -9 C-18 -20 -38 -10 -48 13 C-32 22 -15 17 -7 4 z M6 -9 C18 -20 38 -10 48 13 C32 22 15 17 7 4 z", Paint.Ground),
            new("M-31 2 C-27 8 -20 8 -16 2 M31 2 C27 8 20 8 16 2", Paint.None, Paint.Cloth, 4.5f),
            new("M-9 19 C-5 15 5 15 9 19 C8 27 3 29 0 31 C-3 29 -8 27 -9 19 z", Paint.Ground),
        ],
        Thing.Form =>
        [
            new("M-7 -50 h14 v9 c0 6 26 7 29 17 c3 12 -13 24 -13 36 c0 12 14 20 15 38 h-76 c1 -18 15 -26 15 -38 c0 -12 -16 -24 -13 -36 c3 -10 29 -11 29 -17 z", Paint.Cloth, Paint.Ground, 5),
            new("M0 -38 V49 M-22 11 C-8 17 8 17 22 11", Paint.None, Paint.Ground, 3.5f),
            new("M0 50 v16 M-18 68 h36", Paint.None, Paint.Ground, 14), new("M0 52 v14 M-18 68 h36", Paint.None, Paint.Cloth, 6),
            new(Circle(0, -56, 6.5f), Paint.Cloth, Paint.Ground, 4),
        ],
        Thing.Spool =>
        [
            new(Box(-34, -46, 68, 17, 6), Paint.Cloth, Paint.Ground, 5), new(Box(-25, -27, 50, 54, 0), Paint.Cloth, Paint.Ground, 5),
            new("M-25 -12 L25 -19 M-25 1 L25 -6 M-25 14 L25 7 M-22 26 L25 20", Paint.None, Paint.Ground, 4), new(Box(-34, 29, 68, 17, 6), Paint.Cloth, Paint.Ground, 5),
        ],
        Thing.Hanger => Twice("M-11 -30 a11 11 0 1 1 15 10 c-4 2 -4 5 -4 10 L46 22 c6 5 3 12 -5 12 H-41 c-8 0 -11 -7 -5 -12 L0 -10", 18, 9),
        Thing.Scissors =>
        [
            new("M-3 6 L17 -50 C24 -40 16 -12 7 8 L-10 22 z", Paint.Cloth, Paint.Ground, 4.5f), .. Twice(Circle(-19, 34, 13), 17, 8),
            new("M3 6 L-17 -50 C-24 -40 -16 -12 -7 8 L10 22 z", Paint.Cloth, Paint.Ground, 4.5f), .. Twice(Circle(19, 34, 13), 17, 8),
            new(Circle(0, 6, 4), Paint.Ground),
        ],
        Thing.Needle =>
        [
            new("M-62 0 L34 -6.5 C52 -8 60 -5 60 0 C60 5 52 8 34 6.5 z", Paint.Cloth, Paint.Ground, 5), new("M38 0 H50", Paint.None, Paint.Ground, 5),
        ],
        Thing.Bag =>
        [
            new("M-13 -28 C-44 -8 -46 44 -28 46 H28 C46 44 44 -8 13 -28 z", Paint.Cloth, Paint.Ground, 5),
            new("M-20 -48 L-10 -28 H10 L20 -48 L7 -42 L0 -50 L-7 -42 z", Paint.Cloth, Paint.Ground, 5),
            new("M-15 -27 H15", Paint.None, Paint.Ground, 6), new(Circle(0, 13, 13), Paint.None, Paint.Ground, 4.5f),
        ],
        Thing.Board =>
        [
            new("M-30 -22 V50 M30 -22 V50", Paint.None, Paint.Ground, 18), new("M-30 -22 V48 M30 -22 V48", Paint.None, Paint.Cloth, 9),
            new("M-50 -24 L0 -50 L50 -24 z", Paint.Cloth, Paint.Ground, 5), new(Box(-44, -19, 88, 46, 4), Paint.Cloth, Paint.Ground, 5),
            new("M-31 -7 h22 v18 h-22 z M2 -6 h29 M2 4 h29 M2 14 h18", Paint.None, Paint.Ground, 4.5f),
        ],
        Thing.Gate =>
        [
            new("M-42 48 V-4 C-42 -34 -22 -50 0 -50 C22 -50 42 -34 42 -4 V48 z", Paint.Cloth, Paint.Ground, 5), new("M-22 48 V2 C-22 -16 -12 -26 0 -26 C12 -26 22 -16 22 2 V48 z", Paint.Ground),
            new("M-42 14 h18 M24 14 h18 M-37 -20 l17 10 M37 -20 l-17 10 M0 -50 v22", Paint.None, Paint.Ground, 4), new("M-7 48 C-16 22 10 20 0 -8 C18 8 8 24 14 48 z", Paint.Cloth),
        ],
        Thing.Scroll =>
        [
            new("M-32 -44 H26 C38 -44 40 -24 26 -24 V34 C26 44 18 48 10 48 H-38 C-24 46 -24 38 -24 30 V-32 C-24 -38 -26 -44 -32 -44 z", Paint.Cloth, Paint.Ground, 5),
            new("M-32 -44 C-46 -44 -46 -24 -32 -24 H-24", Paint.Cloth, Paint.Ground, 5), new("M1 -14 V12", Paint.None, Paint.Ground, 8), new(Circle(1, 27, 5), Paint.Ground),
        ],
        Thing.Wardrobe =>
        [
            new("M-26 46 v6 M26 46 v6", Paint.None, Paint.Ground, 15), new(Box(-38, -50, 76, 96, 7), Paint.Cloth, Paint.Ground, 5),
            new("M0 -48 V44 M-36 24 H36 M-38 -34 H38", Paint.None, Paint.Ground, 4.3f), new("M-9 -8 v8 M9 -8 v8", Paint.None, Paint.Ground, 5),
        ],
        Thing.Chest =>
        [
            new("M-46 -6 C-46 -40 -30 -44 0 -44 C30 -44 46 -40 46 -6 z", Paint.Cloth, Paint.Ground, 5), new(Box(-46, -8, 92, 52, 4), Paint.Cloth, Paint.Ground, 5),
            new("M-26 -40 V42 M26 -40 V42", Paint.None, Paint.Ground, 4), new(Box(-10, -16, 20, 22, 4), Paint.Cloth, Paint.Ground, 4.5f),
        ],
        Thing.Satchel =>
        [
            .. Twice("M-30 -14 C-34 -62 34 -62 30 -14", 16, 7), new(Box(-46, -20, 92, 66, 10), Paint.Cloth, Paint.Ground, 5),
            new("M-46 -14 H46 C46 16 22 20 0 20 C-22 20 -46 16 -46 -14 z", Paint.Cloth, Paint.Ground, 5), new(Box(-8, 10, 16, 18, 4), Paint.Cloth, Paint.Ground, 4.5f),
        ],
        Thing.Bell =>
        [
            new(Circle(0, 40, 9), Paint.Cloth, Paint.Ground, 4.5f), new("M-42 32 C-28 18 -32 -36 0 -40 C32 -36 28 18 42 32 z", Paint.Cloth, Paint.Ground, 5),
            new(Circle(0, -47, 7), Paint.Cloth, Paint.Ground, 4.5f), new("M-30 16 H30", Paint.None, Paint.Ground, 4),
        ],
        Thing.Plate =>
        [
            new(Box(-40, -50, 80, 100, 9), Paint.Cloth, Paint.Ground, 5), new(Stitches(-30, -40, 60, 80, 7, 6), Paint.None, Paint.Ground, 3),
            new("M-5 -14 a6 6 0 1 1 8 6 c-3 1 -3 3 -3 6 L24 14 H-24 L0 -2", Paint.None, Paint.Ground, 5),
        ],
        _ =>
        [
            new("M-36 0 V46 H36 V0", Paint.Cloth, Paint.Ground, 5), new("M-50 2 L0 -46 L50 2 z", Paint.Cloth, Paint.Ground, 5), new("M-10 46 V20 H10 V46 z", Paint.Ground, Paint.Ground, 2),
        ],
    };

    /// <summary>In a square of 24.</summary>
    public static string Of(Sketch sketch) => sketch switch
    {
        Sketch.Hanger => "M9 7a3 3 0 1 1 4 2.8c-.8 .3-1 .8-1 1.7l8.5 5.3c.9 .6 .5 2.2-.7 2.2H4.2c-1.2 0-1.6-1.6-.7-2.2L12 11.5",
        Sketch.Scissors => "M8.5 8.5 20 18M8.5 15.5 20 6M6 9.5a3 3 0 1 0 0-6 3 3 0 0 0 0 6zM6 20.5a3 3 0 1 0 0-6 3 3 0 0 0 0 6z",
        Sketch.Coin => "M12 20.5a8.5 8.5 0 1 0 0-17 8.5 8.5 0 0 0 0 17zM12 16a4 4 0 1 0 0-8 4 4 0 0 0 0 8z",
        Sketch.Sync => "M20 7v4.5h-4.5M4 17v-4.5h4.5M5.5 9.5A7 7 0 0 1 18.5 8l1.5 3.5M18.5 14.5A7 7 0 0 1 5.5 16L4 12.5",
        Sketch.Shirt => "M8 4 3.5 7l2 4L8 10v10h8V10l2.5 1 2-4L16 4c-1 2-2.5 2.8-4 2.8S9 6 8 4z",
        Sketch.Search => "M10.5 17a6.5 6.5 0 1 0 0-13 6.5 6.5 0 0 0 0 13zM15.5 15.5 20.5 20.5",
        Sketch.Link => "M10 14a4 4 0 0 0 6 .4l3-3a4 4 0 0 0-5.7-5.7l-1.3 1.3M14 10a4 4 0 0 0-6-.4l-3 3a4 4 0 0 0 5.7 5.7l1.3-1.3",
        Sketch.Check => "M5 12.5 10 17.5 19.5 7",
        Sketch.Cross => "M6 6l12 12M18 6 6 18",
        Sketch.Right => "M9.5 5.5 16 12l-6.5 6.5",
        Sketch.Left => "M14.5 5.5 8 12l6.5 6.5",
        Sketch.Gear => "M12 15.2a3.2 3.2 0 1 0 0-6.4 3.2 3.2 0 0 0 0 6.4zM12 3v3M12 18v3M3 12h3M18 12h3M5.6 5.6l2.2 2.2M16.2 16.2l2.2 2.2M18.4 5.6l-2.2 2.2M7.8 16.2l-2.2 2.2",
        Sketch.Out => "M13 5h6v6M19 5l-9 9M17 14v5H5V7h5",
        Sketch.Edit => "M5 19l1-4L16 5l3 3L9 18z",
        Sketch.Size => "M19 10v9h-9",
        Sketch.PlaceMainHand => "M5 19 19 5M14 4.5 19.5 4.5 19.5 10M5 14l5 5",
        Sketch.PlaceOffHand => "M12 3.5 19 6v6c0 5-4 7.5-7 8.5-3-1-7-3.5-7-8.5V6z",
        Sketch.PlaceHead => "M4 16c0-7 3-10 8-10s8 3 8 10zM2.5 19h19",
        Sketch.PlaceHands => "M8 20v-5L5 11V6M8 11V4M11.5 11V3.5M15 11V4.5M18 13V7M8 20h7l3-7",
        Sketch.PlaceLegs => "M7 4h10l1 16h-4l-2-10-2 10H6z",
        Sketch.PlaceFeet => "M8 4h5v9l6 3v4H8z",
        Sketch.PlaceEars => "M12 4v5M12 20a5.5 5.5 0 1 0 0-11 5.5 5.5 0 0 0 0 11z",
        Sketch.PlaceNeck => "M4 5c1 8 4 11 8 11s7-3 8-11M12 16v4",
        Sketch.PlaceWrists => "M5 9c3-2 11-2 14 0v6c-3 2-11 2-14 0zM5 9c3 2 11 2 14 0",
        Sketch.PlaceRing => "M12 20a6 6 0 1 0 0-12 6 6 0 0 0 0 12zM9 4h6l-3 4z",
        Sketch.PlaceFace => "M3 11h4M17 11h4M7 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6zM17 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6zM10 11h4",
        _ => "M12 4v14a2 2 0 0 0 4 0M3.5 13C4 7 8 4 12 4s8 3 8.5 9z",
    };

    // Along the same path with a wide pen for the outline, and with a narrow one for the thing itself.
    private static Layer[] Twice(string path, float outline, float width) => [new(path, Paint.None, Paint.Ground, outline), new(path, Paint.None, Paint.Cloth, width)];

    private static string Circle(float x, float y, float radius) => Text($"M{x - radius} {y} a{radius} {radius} 0 1 0 {2 * radius} 0 a{radius} {radius} 0 1 0 {-2 * radius} 0 z");

    private static string Box(float x, float y, float width, float height, float corner) => corner == 0
        ? Text($"M{x} {y} h{width} v{height} h{-width} z")
        : Text($"M{x + corner} {y} H{x + width - corner} a{corner} {corner} 0 0 1 {corner} {corner} V{y + height - corner} a{corner} {corner} 0 0 1 {-corner} {corner} H{x + corner} a{corner} {corner} 0 0 1 {-corner} {-corner} V{y + corner} a{corner} {corner} 0 0 1 {corner} {-corner} z");

    // Around a box, without its corners.
    private static string Stitches(float x, float y, float width, float height, float stitch, float gap)
    {
        var step = stitch + gap;
        var across = Enumerable.Range(0, (int)(width / step)).Select(i => x + (gap / 2) + (i * step)).SelectMany(at => new[] { Text($"M{at} {y} h{stitch}"), Text($"M{at} {y + height} h{stitch}") });
        var down = Enumerable.Range(0, (int)(height / step)).Select(i => y + (gap / 2) + (i * step)).SelectMany(at => new[] { Text($"M{x} {at} v{stitch}"), Text($"M{x + width} {at} v{stitch}") });
        return string.Join(' ', across.Concat(down));
    }

    private static string Text(FormattableString path) => path.ToString(CultureInfo.InvariantCulture);
}
