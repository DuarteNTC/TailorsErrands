using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dalamud.Interface;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Plugin.Services;

namespace TailorsErrands.Windows;

/// <summary>The kinds of lettering in the book.</summary>
public enum Style
{
    Title,
    Count,
    Status,
    Field,
    Link,
    Author,
    Detail,
}

/// <summary>A file with letters, and their size in the pixels of a design.</summary>
public readonly record struct Face(string File, float Size);

public interface ILettering
{
    /// <summary>Asks for the letters in a size. They are made in the background, so call it in every frame.</summary>
    /// <returns>False while there are no letters yet, not even in another size.</returns>
    bool Want(float scale);

    /// <summary>Makes one of the faces the font of ImGui until the result is disposed. Null if it is not there yet.</summary>
    IDisposable? Push(int face);
}

/// <summary>Fira Sans Condensed, the free font closest to the lettering in the design of the book. Made again for each size of the window, so it stays sharp.</summary>
/// <param name="faces">All that a design needs.</param>
public sealed class Lettering(IUiBuilder uiBuilder, IPluginLog log, IReadOnlyList<Face> faces) : ILettering, IDisposable
{
    /// <summary>Height of a line for a letter size of 1, as ImGui measures it.</summary>
    public const float Line = 1.2f;

    // Latin letters, and the signs that go with them. Everything else is written in the font of Dalamud.
    internal static readonly ushort[] Ranges = [0x20, 0x17F, 0x2010, 0x2044, 0x20AC, 0x20AC, 0x2122, 0x2122, 0];

    /// <summary>Those of the book, by <see cref="Style"/>.</summary>
    public static readonly IReadOnlyList<Face> Book = [.. Enum.GetValues<Style>().Select(Of)];

    private Set? current;
    private Set? next;

    private sealed record Set(IFontAtlas Atlas, IFontHandle[] Fonts, Task Work, float Scale)
    {
        public void Dispose()
        {
            foreach (var font in this.Fonts)
                font.Dispose();
            this.Atlas.Dispose();
        }
    }

    /// <summary>File and letter size of a style, in the pixels of the design.</summary>
    public static Face Of(Style style) => style switch
    {
        Style.Title => new("FiraSansCondensed-SemiBold.ttf", 22),
        Style.Count => new("FiraSansCondensed-SemiBold.ttf", 24.5f),
        Style.Status => new("FiraSansCondensed-SemiBold.ttf", 21.2f),
        Style.Field => new("FiraSansCondensed-Medium.ttf", 21.2f),
        Style.Link => new("FiraSansCondensed-Medium.ttf", 23.1f),
        Style.Author => new("FiraSansCondensed-MediumItalic.ttf", 20.5f),
        _ => new("FiraSansCondensed-Medium.ttf", 18.5f),
    };

    /// <summary>How the letters of a face are made. The preview tool uses it too, so a text takes as much room there as in the game.</summary>
    /// <remarks>Without whole pixels for the width of each letter, which make small texts wider and their gaps uneven.</remarks>
    internal static SafeFontConfig Config(Face face, float scale) => new() { SizePx = face.Size * Line * scale, GlyphRanges = Ranges, PixelSnapH = false, OversampleH = 3 };

    public static bool Covers(string text) => text.All(letter => letter is < '\u0180' or (>= '\u2010' and <= '\u2044') or '€' or '™');

    public void Dispose()
    {
        this.current?.Dispose();
        this.next?.Dispose();
        this.current = this.next = null;
    }

    public bool Want(float scale)
    {
        if (this.next is { Work.IsCompleted: true } ready)
        {
            // Without them, the text is written in the font of Dalamud.
            if ((ready.Work.Exception ?? ready.Fonts.Select(font => font.LoadException).FirstOrDefault(problem => problem != null)) is { } problem)
                log.Error(problem, "Could not load the letters of the window");
            this.current?.Dispose();
            this.current = ready;
            this.next = null;
        }

        if (this.next == null && this.current?.Scale != scale)
            this.next = this.Make(scale);
        return this.current != null;
    }

    public IDisposable? Push(int face) => this.current?.Fonts[face].Push();

    private Set Make(float scale)
    {
        var atlas = uiBuilder.CreateFontAtlas(FontAtlasAutoRebuildMode.Disable, false, "Tailor's Errands");
        var fonts = faces.Select(face => atlas.NewDelegateFontHandle(build => build.OnPreBuild(kit =>
        {
            var font = kit.AddFontFromStream(typeof(Lettering).Assembly.GetManifestResourceStream(face.File)!, Config(face, scale), false, face.File);
            kit.SetFontScaleMode(font, FontScaleMode.SkipHandling); // or Dalamud rounds the size of the letters afterwards
        }))).ToArray();
        return new Set(atlas, fonts, atlas.BuildFontsAsync(), scale);
    }
}
