using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;
using TailorsErrands.Windows;

namespace TailorsErrands.Gallery;

/// <summary>
/// The drawings in exactly the sizes the window needs, all in one texture. A new one is made in the background when it is asked for the first time. Each is there twice,
/// white: what is painted in its own colour, and what is painted in the colour of the ground. The colours come when it is drawn.
/// </summary>
internal sealed class Shelf(ITextureProvider textures, IPluginLog log) : IDisposable
{
    /// <summary>The room for a <see cref="Thing"/>, around the place where it is drawn.</summary>
    public static readonly Vector2 From = new(-72, -72), To = new(72, 80);

    private readonly HashSet<Key> wanted = [];
    private Sheet? sheet;
    private Task<Sheet>? work;
    private float scale;
    private long nextTry;

    /// <param name="Size">Pixels of the design for one of the drawing.</param>
    /// <param name="Width">Of the pen, in the pixels of the drawing. 0 for a <see cref="Thing"/>, which has its own.</param>
    private readonly record struct Key(Enum Name, float Size, float Width);

    /// <summary>Where a drawing is in the texture, from 0 to 1.</summary>
    public readonly record struct Place(Vector2 From, Vector2 To, Vector2 GroundFrom, Vector2 GroundTo);

    private sealed record Mask(byte[] Cloth, byte[]? Ground, int Width, int Height);

    private sealed record Sheet(IDalamudTextureWrap Texture, Dictionary<Key, Place> Places, Dictionary<Key, Mask> Masks, float Scale);

    public IDalamudTextureWrap? Texture => this.sheet?.Texture;

    /// <summary>Everything that was asked for is there, in the right size.</summary>
    public bool Settled => this.sheet is { } known && known.Scale == this.scale && this.wanted.IsSubsetOf(known.Places.Keys);

    public void Dispose()
    {
        this.sheet?.Texture.Dispose();
        this.work?.ContinueWith(done => done.Result.Texture.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion);
        this.sheet = null;
        this.work = null;
    }

    /// <summary>Call it in every frame.</summary>
    /// <param name="scale">Of the window.</param>
    public void Want(float scale)
    {
        this.scale = scale;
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
                log.Error(done.Exception!, "Could not make the drawings of the window");
                this.nextTry = Environment.TickCount64 + 10_000;
            }
        }

        if (this.work != null || this.Settled || this.wanted.Count == 0 || Environment.TickCount64 < this.nextTry)
            return;
        var (keys, before) = (this.wanted.ToList(), this.sheet?.Scale == scale ? this.sheet.Masks : []);
        this.work = Task.Run(() => this.MakeAsync(keys, before, scale));
    }

    /// <returns>Null while it is not there yet, not even in another size.</returns>
    public Place? Find(Thing thing, float size) => this.Find(new Key(thing, MathF.Round(size, 2), 0));

    public Place? Find(Sketch sketch, float size, float width) => this.Find(new Key(sketch, MathF.Round(size / 24, 3), width));

    private Place? Find(Key key)
    {
        this.wanted.Add(key);
        if (this.sheet is not { } known)
            return null;
        if (known.Places.TryGetValue(key, out var place))
            return place;
        return known.Places.Where(other => other.Key.Name.Equals(key.Name)).Select(other => (Place?)other.Value).FirstOrDefault();
    }

    private async Task<Sheet> MakeAsync(List<Key> keys, Dictionary<Key, Mask> before, float scale)
    {
        var made = new Mask[keys.Count];
        Parallel.For(0, keys.Count, new ParallelOptions { MaxDegreeOfParallelism = 3 }, i => made[i] = before.TryGetValue(keys[i], out var known) ? known : Make(keys[i], scale)); // the game needs the rest of the processor
        var masks = keys.Zip(made).ToDictionary(pair => pair.First, pair => pair.Second);

        // Rows from tall to low, with some air between the drawings.
        const int Width = 1024, Air = 2;
        var spots = new Dictionary<Key, (int X, int Y)>();
        int column = Air, row = Air, tall = 0;
        foreach (var (key, mask) in masks.OrderByDescending(pair => pair.Value.Height))
        {
            var room = mask.Ground == null ? mask.Width : (2 * mask.Width) + Air;
            if (column + room + Air > Width)
                (column, row, tall) = (Air, row + tall + Air, 0);
            spots[key] = (column, row);
            column += room + Air;
            tall = Math.Max(tall, mask.Height);
        }

        var all = new Pixels(Width, row + tall + Air);
        for (var i = 0; i < all.Data.Length; i++)
            all.Data[i] = (i & 3) == 3 ? (byte)0 : byte.MaxValue;
        var size = new Vector2(all.Width, all.Height);
        var places = new Dictionary<Key, Place>();
        foreach (var (key, mask) in masks)
        {
            var (x, y) = spots[key];
            Put(mask.Cloth, mask, x, y);
            var (from, room) = (new Vector2(x, y), new Vector2(mask.Width, mask.Height));
            var ground = from;
            if (mask.Ground != null)
                Put(mask.Ground, mask, (int)(ground.X += mask.Width + Air), y);
            places[key] = new Place(from / size, (from + room) / size, ground / size, (ground + room) / size);
        }

        var texture = await textures.CreateFromRawAsync(RawImageSpecification.Rgba32(all.Width, all.Height), all.Data, "Tailor's Errands").ConfigureAwait(false);
        return new Sheet(texture, places, masks, scale);

        void Put(byte[] shares, Mask mask, int x, int y)
        {
            for (var i = 0; i < shares.Length; i++)
                all.Data[((((y + (i / mask.Width)) * all.Width) + x + (i % mask.Width)) * 4) + 3] = shares[i];
        }
    }

    private static Mask Make(Key key, float scale)
    {
        var (from, to) = key.Name is Thing ? (From, To) : (Vector2.Zero, new Vector2(24));
        IReadOnlyList<Layer> layers = key.Name is Thing thing ? Shapes.Of(thing) : [new Layer(Shapes.Of((Sketch)key.Name), Paint.None, Paint.Cloth, key.Width)];
        var size = Vector2.Max(Vector2.One, new Vector2(MathF.Round((to.X - from.X) * key.Size * scale), MathF.Round((to.Y - from.Y) * key.Size * scale)));
        var step = size / (to - from);
        int width = (int)size.X, height = (int)size.Y;
        var cloth = new float[width * height];
        var ground = new float[width * height];
        foreach (var layer in layers)
            Draw(layer);
        var hasGround = key.Name is Thing;
        if (hasGround)
        {
            // The ground is drawn first and the cloth on top of it, so it must not be fainter where the cloth covers a part of it.
            for (var i = 0; i < ground.Length; i++)
                ground[i] = cloth[i] < 0.999f ? MathF.Min(1, ground[i] / (1 - cloth[i])) : 0;
        }

        return new Mask(Bytes(cloth), hasGround ? Bytes(ground) : null, width, height);

        void Draw(Layer layer)
        {
            var traces = PathReader.Read(layer.Path);
            var edges = new List<(Vector2 From, Vector2 Way, float Length, bool IsDrawn)>();
            foreach (var (points, isClosed) in traces)
            {
                for (var i = 0; i < points.Length; i++)
                {
                    var (a, b) = ((points[i] - from) * step, (points[(i + 1) % points.Length] - from) * step);
                    if (a != b)
                        edges.Add((a, b - a, (b - a).LengthSquared(), isClosed || i < points.Length - 1));
                }
            }

            var half = layer.Line == Paint.None ? 0 : layer.Width * step.X / 2;
            var reach = new Vector2(half + 1);
            var (low, high) = (edges.Aggregate(size, (low, edge) => Vector2.Min(low, Vector2.Min(edge.From, edge.From + edge.Way))) - reach, edges.Aggregate(Vector2.Zero, (high, edge) => Vector2.Max(high, Vector2.Max(edge.From, edge.From + edge.Way))) + reach);
            for (var y = Math.Max(0, (int)low.Y); y < Math.Min(height, (int)MathF.Ceiling(high.Y)); y++)
            {
                for (var x = Math.Max(0, (int)low.X); x < Math.Min(width, (int)MathF.Ceiling(high.X)); x++)
                {
                    var at = new Vector2(x + 0.5f, y + 0.5f);
                    float toLine = float.MaxValue, toEdge = float.MaxValue;
                    var winding = 0;
                    foreach (var (start, way, length, isDrawn) in edges)
                    {
                        var here = at - start;
                        var distance = (here - (way * Math.Clamp(Vector2.Dot(here, way) / length, 0, 1))).LengthSquared();
                        toEdge = MathF.Min(toEdge, distance);
                        if (isDrawn)
                            toLine = MathF.Min(toLine, distance);
                        var isBelow = start.Y <= at.Y;
                        if (isBelow != start.Y + way.Y <= at.Y && (way.X * here.Y) - (way.Y * here.X) is var side && side != 0 && side > 0 != (way.Y > 0))
                            winding += way.Y > 0 ? 1 : -1;
                    }

                    var pixel = (y * width) + x;
                    if (layer.Fill != Paint.None)
                        Cover(pixel, layer.Fill, 0.5f + (winding != 0 ? MathF.Sqrt(toEdge) : -MathF.Sqrt(toEdge)));
                    if (layer.Line != Paint.None)
                        Cover(pixel, layer.Line, 0.5f + half - MathF.Sqrt(toLine));
                }
            }
        }

        void Cover(int pixel, Paint paint, float share)
        {
            share = Math.Clamp(share, 0, 1);
            cloth[pixel] = (cloth[pixel] * (1 - share)) + (paint == Paint.Cloth ? share : 0);
            ground[pixel] = (ground[pixel] * (1 - share)) + (paint == Paint.Ground ? share : 0);
        }

        static byte[] Bytes(float[] shares) => Array.ConvertAll(shares, share => (byte)((share * 255) + 0.5f));
    }
}
