using System;
using System.Collections.Generic;
using System.Numerics;
using TailorsErrands.Pages;

namespace TailorsErrands.Gallery;

/// <summary>The colours of the gallery. The player chooses one of these sets.</summary>
internal sealed record Palette
{
    // From the darkest to the lightest: behind the maps, the lines at the top and the bottom, the window, cards, and what reacts to the mouse.
    public required Vector4 Page { get; init; }

    public required Vector4 Bar { get; init; }

    public required Vector4 Window { get; init; }

    public required Vector4 Pane { get; init; }

    public required Vector4 Field { get; init; }

    public required Vector4 Lit { get; init; }

    public required Vector4 Line { get; init; }

    public required Vector4 Edge { get; init; }

    // From the strongest to the faintest.
    public required Vector4 Text { get; init; }

    public required Vector4 Text2 { get; init; }

    public required Vector4 Text3 { get; init; }

    public required Vector4 Text4 { get; init; }

    /// <summary>What is chosen, and the buttons that matter.</summary>
    public required Vector4 Accent { get; init; }

    /// <summary>For words on the accent.</summary>
    public required Vector4 OnAccent { get; init; }

    public required Vector4 Gold { get; init; }

    public required Vector4 Good { get; init; }

    public required Vector4 Warning { get; init; }

    public required Vector4 Bad { get; init; }

    /// <summary>The two ends of the thread and the cloth.</summary>
    public required Vector4 Start { get; init; }

    public required Vector4 End { get; init; }

    private static readonly Palette Violet = new()
    {
        Page = Rgb(0x0E0C10), Bar = Rgb(0x141217), Window = Rgb(0x1A181D), Pane = Rgb(0x222027), Field = Rgb(0x2C2932), Lit = Rgb(0x37333F), Line = Rgb(0x2F2B35), Edge = Rgb(0x433E4C),
        Text = Rgb(0xF2EEF5), Text2 = Rgb(0xD0C9D6), Text3 = Rgb(0xB3ABBA), Text4 = Rgb(0x9A92A3), Accent = Rgb(0xB995FF), OnAccent = Rgb(0x170F26), Gold = Rgb(0xF0B35E),
        Good = Rgb(0x8AC997), Warning = Rgb(0xE9B949), Bad = Rgb(0xF58674), Start = Rgb(0x8F6CF6), End = Rgb(0xF277B4),
    };

    private static readonly Palette Orange = Violet with
    {
        Page = Rgb(0x0D0C0C), Bar = Rgb(0x141211), Window = Rgb(0x1A1817), Pane = Rgb(0x221F1E), Field = Rgb(0x2A2625), Lit = Rgb(0x322D2B), Line = Rgb(0x2C2725), Edge = Rgb(0x3A312E),
        Text = Rgb(0xF2EDE8), Text2 = Rgb(0xCFC5BE), Text3 = Rgb(0xB0A49C), Text4 = Rgb(0x9A8E87), Accent = Rgb(0xFD9642), OnAccent = Rgb(0x1E1208), Gold = Rgb(0xB9A2F0),
        Warning = Rgb(0xE6B326), Bad = Rgb(0xF2705F), Start = Rgb(0xFF9A3C), End = Rgb(0xFF4D73),
    };

    private static readonly Palette Pink = Violet with
    {
        Page = Rgb(0x0F0B0D), Bar = Rgb(0x151114), Window = Rgb(0x1C171A), Pane = Rgb(0x241E21), Field = Rgb(0x2E262A), Lit = Rgb(0x3A3035), Line = Rgb(0x31282D), Edge = Rgb(0x493B42),
        Text = Rgb(0xF6EEF1), Text2 = Rgb(0xD8C9CF), Text3 = Rgb(0xBCABB2), Text4 = Rgb(0xA2919A), Accent = Rgb(0xFF6B9E), OnAccent = Rgb(0x2A0715), Start = Rgb(0xFF5C93), End = Rgb(0xFFB068),
    };

    private static readonly Palette Paper = new()
    {
        Page = Rgb(0xD9BFA3), Bar = Rgb(0xEFD3B5), Window = Rgb(0xF8E0C6), Pane = Rgb(0xFDEBD6), Field = Rgb(0xEFCFAF), Lit = Rgb(0xE5BF9B), Line = Rgb(0xE9C9A9), Edge = Rgb(0xCFA582),
        Text = Rgb(0x351A14), Text2 = Rgb(0x522B21), Text3 = Rgb(0x66402F), Text4 = Rgb(0x734D3F), Accent = Rgb(0x6B3AAB), OnAccent = Rgb(0xFDECD6), Gold = Rgb(0x8A4A12),
        Good = Rgb(0x42621F), Warning = Rgb(0x8A4310), Bad = Rgb(0x9A2E1E), Start = Rgb(0x6B3AAB), End = Rgb(0xC2558F),
    };

    private static readonly Palette Teal = Violet with
    {
        Page = Rgb(0x0A0E0E), Bar = Rgb(0x101516), Window = Rgb(0x151B1C), Pane = Rgb(0x1C2425), Field = Rgb(0x252F30), Lit = Rgb(0x2F3C3D), Line = Rgb(0x283233), Edge = Rgb(0x3A494A),
        Text = Rgb(0xEAF4F3), Text2 = Rgb(0xC6D4D3), Text3 = Rgb(0xA6B7B6), Text4 = Rgb(0x8C9E9D), Accent = Rgb(0x6FD1C0), OnAccent = Rgb(0x06201B), Start = Rgb(0x45C2AC), End = Rgb(0x8EB4F5),
    };

    /// <summary>All of them, with the colour that stands for each in the settings.</summary>
    public static readonly IReadOnlyList<(string Name, Vector4 Sample, Palette Palette)> All =
    [
        ("Violet", Violet.Accent, Violet), ("Orange", Orange.Accent, Orange), ("Pink", Pink.Accent, Pink), ("Paper", Paper.Window, Paper), ("Teal", Teal.Accent, Teal),
    ];

    public Vector4 Of(Tone tone) => tone switch
    {
        Tone.Good => this.Good,
        Tone.Warning => this.Bad,
        Tone.Soft => this.Text3,
        _ => this.Text2,
    };

    /// <summary>The colour of the thread between its two ends.</summary>
    /// <param name="at">From 0 to 1.</param>
    public Vector4 Thread(float at) => Vector4.Lerp(this.Start, this.End, Math.Clamp(at, 0, 1));

    private static Vector4 Rgb(uint rgb) => DyeBox.Rgb(rgb);
}
