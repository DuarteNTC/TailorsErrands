using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;
using Lumina.Data.Files;
using TailorsErrands.Looks;

namespace TailorsErrands.Windows;

/// <summary>
/// The characters on the cards. The saved pictures have the grey background of the game's own windows. It is always the same, so it can be taken away
/// exactly, and the character stands in front of the card instead.
/// </summary>
public sealed class CardPhotos(ITextureProvider textures, IDataManager data, IPluginLog log) : IDisposable
{
    /// <summary>The room for a character, in pixels of the design. The frame of the card hides what is too much.</summary>
    public static readonly Vector2 Room = new(228, 200);

    private const float Zoom = 0.345f; // pixels of the design for one pixel of a saved picture
    private const string GameBackground = "ui/common/characterbg_hr1.tex";

    private readonly Dictionary<Look, Photo> photos = [];
    private readonly Lazy<(byte[] Grey, int Width, int Height)?> background = new(() => ReadBackground(data));

    private sealed class Photo
    {
        public IDalamudTextureWrap? Texture;
        public Task<IDalamudTextureWrap>? Work;
        public string Path = string.Empty;
        public float Scale;
    }

    /// <summary>Whether something is still being made.</summary>
    public bool Busy => this.photos.Values.Any(photo => photo.Work != null);

    public void Dispose()
    {
        foreach (var photo in this.photos.Values)
        {
            photo.Texture?.Dispose();
            photo.Work?.ContinueWith(done => done.Result.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion);
        }

        this.photos.Clear();
    }

    /// <summary>The character of a saved picture, standing in the middle, or null if it is not ready.</summary>
    /// <param name="path">Where the picture is. It is another one after a new picture was taken.</param>
    public (ImTextureID Texture, Vector2 Size)? Find(Look look, string path, float scale)
    {
        if (!this.photos.TryGetValue(look, out var photo))
            this.photos[look] = photo = new Photo();
        if (photo.Work is { IsCompleted: true } done)
        {
            photo.Work = null;
            if (done.IsCompletedSuccessfully)
            {
                photo.Texture?.Dispose();
                photo.Texture = done.Result;
            }
            else
            {
                log.Warning(done.Exception, "Could not read the picture of a look");
            }
        }

        if (photo.Work == null && (photo.Path != path || photo.Scale != scale))
        {
            photo.Path = path;
            photo.Scale = scale;
            photo.Work = Task.Run(() => this.MakeAsync(path, scale));
        }

        return photo.Texture is { } texture ? (texture.Handle, new Vector2(texture.Width, texture.Height)) : null;
    }

    private async Task<IDalamudTextureWrap> MakeAsync(string path, float scale)
    {
        Pixels picture;
        await using (var file = File.OpenRead(path))
            picture = Pixels.ReadPng(file);
        if (this.background.Value is { } grey && picture.Width * grey.Height == picture.Height * grey.Width)
            TakeAway(picture, grey);

        // The camera of the game has the character a little to the right of the middle. The top of the head goes a little below the edge of the card.
        var middle = (int)(picture.Width * 0.528f);
        int half = Math.Min(picture.Width - middle, (int)(Room.X / Zoom / 2)), height = Math.Min(picture.Height, (int)(Room.Y / Zoom));
        var top = Math.Clamp(HeadOf(picture) - (int)(14 / Zoom), 0, picture.Height - height);
        var (shown, _, _) = picture.Scale(Zoom * scale, middle - half, top, 2 * half, height, Vector2.Zero);
        Brighten(shown);
        return await textures.CreateFromRawAsync(RawImageSpecification.Rgba32(shown.Width, shown.Height), shown.Data, "Look").ConfigureAwait(false);
    }

    // The light in the game's window is dim. In the design the characters are as bright as the card they are on.
    private static void Brighten(Pixels picture)
    {
        const float Light = 1.3f, Colour = 1.12f;
        var pixels = picture.Data;
        for (var at = 0; at < pixels.Length; at += 4)
        {
            if (pixels[at + 3] == 0)
                continue;
            var grey = (0.3f * pixels[at]) + (0.59f * pixels[at + 1]) + (0.11f * pixels[at + 2]);
            for (var i = at; i < at + 3; i++)
            {
                var value = Math.Clamp((grey + ((pixels[i] - grey) * Colour)) / 255, 0, 1);
                pixels[i] = (byte)((255 * (1 - MathF.Pow(1 - value, Light))) + 0.5f);
            }
        }
    }

    // The first line with something in the middle. If that is a weapon on the back which goes over the top, the head is where it usually is.
    internal static int HeadOf(Pixels picture)
    {
        for (var y = 0; y < picture.Height; y++)
        {
            var solid = 0;
            for (var x = picture.Width * 49 / 100; x < picture.Width * 57 / 100; x++)
                solid += picture.Data[(((y * picture.Width) + x) * 4) + 3] > 128 ? 1 : 0;
            if (solid > 8)
                return y > picture.Height / 50 ? y : picture.Height * 95 / 1000;
        }

        return 0;
    }

    internal static (byte[] Grey, int Width, int Height)? ReadBackground(IDataManager data)
    {
        if (data.GetFile<TexFile>(GameBackground) is not { } file)
            return null;
        var grey = new byte[file.Header.Width * file.Header.Height];
        for (var i = 0; i < grey.Length; i++)
            grey[i] = file.ImageData[i * 4];
        return (grey, file.Header.Width, file.Header.Height);
    }

    /// <summary>Makes the background transparent. What glows in front of it becomes a haze.</summary>
    public static void TakeAway(Pixels picture, (byte[] Grey, int Width, int Height) background)
    {
        const int Haze = 90, Step = 2;
        int width = picture.Width, height = picture.Height, count = width * height;
        var pixels = picture.Data;

        // All of them are large, and there is a picture for each card.
        var grey = ArrayPool<float>.Shared.Rent(count);
        var gone = ArrayPool<bool>.Shared.Rent(count);
        var seen = ArrayPool<bool>.Shared.Rent(count);
        var queue = ArrayPool<int>.Shared.Rent(count); // a pixel gets in only once
        Enlarge(background, grey, width, height);
        gone.AsSpan(0, count).Clear();
        seen.AsSpan(0, count).Clear();
        int first = 0, last = 0;

        // Groups of pixels that are the same as the background. A few alone are a coincidence.
        for (var start = 0; start < count; start++)
        {
            if (seen[start] || !Same(start))
                continue;
            var atEdge = false;
            seen[start] = true;
            (first, last) = (0, 0);
            queue[last++] = start;
            while (first < last)
            {
                var at = queue[first++];
                int x = at % width, y = at / width;
                atEdge |= x == 0 || y == 0 || x == width - 1 || y == height - 1;
                Look(x > 0, at - 1);
                Look(x < width - 1, at + 1);
                Look(y > 0, at - width);
                Look(y < height - 1, at + width);
            }

            if (!atEdge && last < 60)
                continue;
            foreach (var at in queue.AsSpan(0, last))
                gone[at] = true;
        }

        // From there on, everything that only slowly gets brighter than the background is light and not a thing.
        (first, last) = (0, 0);
        for (var at = 0; at < count; at++)
        {
            if (gone[at])
                queue[last++] = at;
        }

        while (first < last)
        {
            var at = queue[first++];
            int x = at % width, y = at / width;
            Spread(x > 0, at, at - 1);
            Spread(x < width - 1, at, at + 1);
            Spread(y > 0, at, at - width);
            Spread(y < height - 1, at, at + width);
        }

        for (var at = 0; at < count; at++)
        {
            if (!gone[at])
                continue;
            var light = Math.Max(0, Math.Max(Over(at, 0), Math.Max(Over(at, 1), Over(at, 2))));
            for (var i = 0; i < 3; i++)
                pixels[(at * 4) + i] = light < 2 ? (byte)0 : (byte)Math.Clamp(Over(at, i) * 255 / light, 0, 255);
            pixels[(at * 4) + 3] = light < 2 ? (byte)0 : (byte)light;
        }

        ArrayPool<float>.Shared.Return(grey);
        ArrayPool<bool>.Shared.Return(gone);
        ArrayPool<bool>.Shared.Return(seen);
        ArrayPool<int>.Shared.Return(queue);

        int Over(int at, int colour) => pixels[(at * 4) + colour] - (int)MathF.Round(grey[at]);

        bool Same(int at) => MathF.Abs(pixels[at * 4] - grey[at]) <= 1 && MathF.Abs(pixels[(at * 4) + 1] - grey[at]) <= 1 && MathF.Abs(pixels[(at * 4) + 2] - grey[at]) <= 1;

        void Look(bool inside, int at)
        {
            if (!inside || seen[at] || !Same(at))
                return;
            seen[at] = true;
            queue[last++] = at;
        }

        void Spread(bool inside, int from, int at)
        {
            if (!inside || gone[at])
                return;
            for (var i = 0; i < 3; i++)
            {
                if (Over(at, i) is < -1 or > Haze || Math.Abs(Over(at, i) - Over(from, i)) > Step)
                    return;
            }

            gone[at] = true;
            queue[last++] = at;
        }
    }

    // The same way the graphics card does it.
    private static void Enlarge((byte[] Grey, int Width, int Height) small, float[] large, int width, int height)
    {
        for (var y = 0; y < height; y++)
        {
            var v = Math.Clamp(((y + 0.5f) * small.Height / height) - 0.5f, 0, small.Height - 1);
            int top = (int)v, bottom = Math.Min(top + 1, small.Height - 1);
            for (var x = 0; x < width; x++)
            {
                var u = Math.Clamp(((x + 0.5f) * small.Width / width) - 0.5f, 0, small.Width - 1);
                int left = (int)u, right = Math.Min(left + 1, small.Width - 1);
                var above = float.Lerp(small.Grey[(top * small.Width) + left], small.Grey[(top * small.Width) + right], u - left);
                var below = float.Lerp(small.Grey[(bottom * small.Width) + left], small.Grey[(bottom * small.Width) + right], u - left);
                large[(y * width) + x] = float.Lerp(above, below, v - top);
            }
        }
    }
}
