using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Threading.Tasks;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;

namespace TailorsErrands.Windows;

/// <summary>
/// The design of the window, cut into parts by tools/make_art.py: the page with everything around it, and what comes and goes on the page.
/// All places in this folder are places in the picture of the design, design/window.png.
/// </summary>
/// <remarks>Textures get rough when they are drawn much smaller than they are, so the parts are scaled in here, once for each size of the window.</remarks>
public sealed class Art(ITextureProvider textures, IPluginLog log) : IDisposable
{
    /// <summary>The upper left corner of the window in the picture.</summary>
    public static readonly Vector2 Corner = new(24, 5);

    /// <summary>The size of the window in the picture.</summary>
    public static readonly Vector2 Size = new(1468, 1009);

    private const string Page = "page", Side = "page-atelier"; // the atelier has another right side, with more room
    private const int Coarse = 4; // pixels of the picture for each side of a field in the outline
    private static readonly string[] AlsoSmall = ["mark-", "cream", "purple", "close-"]; // how the names of parts start that are there in a smaller size too

    private Sheet? sheet;
    private Task<Sheet>? work;
    private float wanted;
    private long nextTry;

    /// <param name="From">In the texture, from 0 to 1.</param>
    /// <param name="To">In the texture, from 0 to 1.</param>
    /// <param name="Place">In pixels, from the corner of the window.</param>
    /// <param name="Size">In pixels.</param>
    public readonly record struct Part(Vector2 From, Vector2 To, Vector2 Place, Vector2 Size);

    private sealed record Sheet(IDalamudTextureWrap Texture, Dictionary<string, Part> Parts, float Scale, bool[] Outline, bool[] AtelierOutline);

    /// <summary>False until everything is there in the size that was asked for.</summary>
    public bool Settled => this.sheet?.Scale == this.wanted;

    /// <summary>The size the parts were made for. While the player pulls at the corner, it is not the size of the window.</summary>
    public float Scale => this.sheet?.Scale ?? 0;

    public IDalamudTextureWrap? Texture => this.sheet?.Texture;

    public void Dispose()
    {
        this.sheet?.Texture.Dispose();
        this.work?.ContinueWith(done => done.Result.Texture.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion);
        this.sheet = null;
        this.work = null;
    }

    public Part Find(string name) => this.sheet!.Parts[name];

    /// <summary>Asks for the parts in a size. They are made in the background, so call it in every frame.</summary>
    public void Want(float scale)
    {
        this.wanted = scale;
        if (this.work is { IsCompleted: true } done)
        {
            this.work = null;
            if (done.IsCompletedSuccessfully)
            {
                this.sheet?.Texture.Dispose();
                this.sheet = done.Result;
            }
            else
            {
                log.Error(done.Exception!, "Could not load the pictures of the window");
                this.nextTry = Environment.TickCount64 + 10_000;
            }
        }

        if (this.work == null && !this.Settled && Environment.TickCount64 >= this.nextTry)
            this.work = Task.Run(() => this.MakeAsync(scale));
    }

    /// <summary>Whether there is something of the window in this place, or only the game behind it.</summary>
    public bool Covers(Vector2 place, bool atelier)
    {
        if (this.sheet is not { } known)
            return true;
        var outline = atelier ? known.AtelierOutline : known.Outline;
        var field = (place - Corner) / Coarse;
        int x = (int)MathF.Floor(field.X), y = (int)MathF.Floor(field.Y), columns = (int)Size.X / Coarse;
        return x >= 0 && x < columns && y >= 0 && y < outline.Length / columns && outline[(y * columns) + x];
    }

    private async Task<Sheet> MakeAsync(float scale)
    {
        var page = Read("page.png");
        var parts = Read("parts.png");
        using var stream = typeof(Art).Assembly.GetManifestResourceStream("parts.json")!;
        var list = (await JsonSerializer.DeserializeAsync<Dictionary<string, int[]>>(stream).ConfigureAwait(false))!;

        var scaled = new List<(string Name, Pixels Picture, int X, int Y)>();
        Add(Page, page, scale, 0, 0, page.Width, page.Height, Vector2.Zero);
        foreach (var (name, at) in list)
        {
            var place = at[4] == 0 ? Vector2.Zero : new Vector2(at[4], at[5]) - Corner;
            Add(name, parts, scale, at[0], at[1], at[2], at[3], place);
            if (AlsoSmall.Any(start => name.StartsWith(start, StringComparison.Ordinal)))
                Add($"{name}-small", parts, scale * 0.72f, at[0], at[1], at[2], at[3], Vector2.Zero);
        }

        // One texture for everything: rows from tall to low, with some air between the parts.
        scaled.Sort((a, b) => b.Picture.Height.CompareTo(a.Picture.Height));
        var width = scaled.Max(part => part.Picture.Width);
        var spots = new List<(int X, int Y)>();
        int column = 0, row = 0, tall = 0;
        foreach (var (_, picture, _, _) in scaled)
        {
            if (column + picture.Width > width)
                (column, row, tall) = (0, row + tall + 2, 0);
            spots.Add((column, row));
            column += picture.Width + 2;
            tall = Math.Max(tall, picture.Height);
        }

        var all = new Pixels(width, row + tall);
        var found = new Dictionary<string, Part>();
        var size = new Vector2(all.Width, all.Height);
        foreach (var ((name, picture, x, y), spot) in scaled.Zip(spots))
        {
            all.Paste(picture, spot.X, spot.Y);
            var (from, room) = (new Vector2(spot.X, spot.Y), new Vector2(picture.Width, picture.Height));
            found[name] = new Part(from / size, (from + room) / size, new Vector2(x, y), room);
        }

        var texture = await textures.CreateFromRawAsync(RawImageSpecification.Rgba32(all.Width, all.Height), all.Data, "Tailor's Errands").ConfigureAwait(false);
        var side = list[Side];
        return new Sheet(texture, found, scale, OutlineOf(page), OutlineOf(page, side[4] - (int)Corner.X, parts, side[0], side[1]));

        void Add(string name, Pixels from, float times, int x, int y, int w, int h, Vector2 place)
        {
            var (picture, left, top) = from.Scale(times, x, y, w, h, place);
            scaled.Add((name, picture, left, top));
        }

        static Pixels Read(string name)
        {
            using var stream = typeof(Art).Assembly.GetManifestResourceStream(name)!;
            return Pixels.ReadPng(stream);
        }
    }

    // From the column in "from" on, another picture takes the place of the page.
    private static bool[] OutlineOf(Pixels page, int from = int.MaxValue, Pixels? other = null, int otherX = 0, int otherY = 0)
    {
        int columns = page.Width / Coarse, rows = page.Height / Coarse;
        var solid = new bool[columns * rows];
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                int x = (column * Coarse) + 2, y = (row * Coarse) + 2;
                solid[(row * columns) + column] = (x < from ? AlphaOf(page, x, y) : AlphaOf(other!, otherX + x - from, otherY + y)) > 100;
            }
        }

        return solid;

        static byte AlphaOf(Pixels picture, int x, int y) => picture.Data[(((y * picture.Width) + x) * 4) + 3];
    }
}
