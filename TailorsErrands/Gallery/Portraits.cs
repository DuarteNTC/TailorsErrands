using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;
using TailorsErrands.Character;
using TailorsErrands.Looks;
using TailorsErrands.Windows;

namespace TailorsErrands.Gallery;

/// <summary>The saved pictures of the looks in the two sizes the gallery has: the whole character, and only the face.</summary>
internal sealed class Portraits(ITextureProvider textures, IDataManager data, LookPictures pictures, IPluginLog log) : IDisposable
{
    /// <summary>In pixels of the design.</summary>
    public static readonly Vector2 Tile = new(163, 250), Face = new(46, 46);

    private readonly Dictionary<Look, Portrait> portraits = [];
    private readonly Lazy<(byte[] Grey, int Width, int Height)?> background = new(() => CardPhotos.ReadBackground(data));

    private sealed class Portrait
    {
        public (IDalamudTextureWrap Tile, IDalamudTextureWrap Face)? Made;
        public Task<(IDalamudTextureWrap Tile, IDalamudTextureWrap Face)>? Work;
        public string Path = string.Empty;
        public float Scale;
    }

    /// <summary>Whether something is still being made.</summary>
    public bool Busy => this.portraits.Values.Any(portrait => portrait.Work != null);

    public void Dispose()
    {
        foreach (var portrait in this.portraits.Values)
        {
            Free(portrait.Made);
            portrait.Work?.ContinueWith(done => Free(done.Result), TaskContinuationOptions.OnlyOnRanToCompletion);
        }

        this.portraits.Clear();
    }

    /// <summary>Whether there is a picture of a look at all.</summary>
    public bool Has(Look look) => pictures.Find(look) != null;

    /// <returns>Null while it is not ready.</returns>
    public (ImTextureID Tile, ImTextureID Face)? Find(Look look, float scale)
    {
        if (pictures.Find(look) is not { } path)
            return null;
        if (!this.portraits.TryGetValue(look, out var portrait))
            this.portraits[look] = portrait = new Portrait();
        if (portrait.Work is { IsCompleted: true } done)
        {
            portrait.Work = null;
            if (done.IsCompletedSuccessfully)
            {
                Free(portrait.Made);
                portrait.Made = done.Result;
            }
            else
            {
                log.Warning(done.Exception, "Could not read the picture of a look");
            }
        }

        if (portrait.Work == null && (portrait.Path != path || portrait.Scale != scale))
        {
            (portrait.Path, portrait.Scale) = (path, scale);
            portrait.Work = Task.Run(() => this.MakeAsync(path, scale));
        }

        return portrait.Made is var (tile, face) ? (tile.Handle, face.Handle) : null;
    }

    private static void Free((IDalamudTextureWrap Tile, IDalamudTextureWrap Face)? made)
    {
        made?.Tile.Dispose();
        made?.Face.Dispose();
    }

    private async Task<(IDalamudTextureWrap Tile, IDalamudTextureWrap Face)> MakeAsync(string path, float scale)
    {
        Pixels picture;
        await using (var file = File.OpenRead(path))
            picture = Pixels.ReadPng(file);

        // As wide as the picture, and a little of its top and its bottom is left out.
        var height = Math.Min(picture.Height, (int)(picture.Width * Tile.Y / Tile.X));
        var tile = picture.Scale(MathF.Round(Tile.X * scale) / picture.Width, 0, (picture.Height - height) / 2, picture.Width, height, Vector2.Zero).Picture;

        // To find the head, the background has to go.
        var side = picture.Width * 31 / 100;
        var top = picture.Height * 8 / 100;
        if (this.background.Value is { } grey && picture.Width * grey.Height == picture.Height * grey.Width)
        {
            var alone = new Pixels([.. picture.Data], picture.Width, picture.Height);
            CardPhotos.TakeAway(alone, grey);
            top = CardPhotos.HeadOf(alone);
        }

        // The camera of the game has the character a little to the right of the middle.
        top = Math.Clamp(top - (side / 12), 0, picture.Height - side);
        var face = picture.Scale(MathF.Round(Face.X * scale) / side, Math.Clamp((int)(picture.Width * 0.528f) - (side / 2), 0, picture.Width - side), top, side, side, Vector2.Zero).Picture;
        return (await this.TextureOf(tile).ConfigureAwait(false), await this.TextureOf(face).ConfigureAwait(false));
    }

    private Task<IDalamudTextureWrap> TextureOf(Pixels pixels)
        => textures.CreateFromRawAsync(RawImageSpecification.Rgba32(pixels.Width, pixels.Height), pixels.Data, "Look");
}
