using System;
using System.IO;
using System.Threading.Tasks;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;
using TailorsErrands.Looks;

namespace TailorsErrands.Character;

/// <summary>The pictures on the cards of the catalog. They are taken from the character preview and kept next to the plugin's settings.</summary>
public sealed class LookPictures(string directory)
{
    /// <summary>Where the picture of a look is, or null if none was taken yet.</summary>
    public string? Find(Look look)
    {
        if (look.Picture.Length == 0)
            return null;
        var path = this.PathOf(look.Picture);
        return File.Exists(path) ? path : null;
    }

    /// <param name="texture">Is disposed afterwards.</param>
    /// <returns>The look and the name of its new picture. It is new every time, because Dalamud remembers what it loaded from a file.</returns>
    public async Task<(Look Look, string Name)> SaveAsync(Look look, IDalamudTextureWrap texture, Guid png, ITextureReadbackProvider readback)
    {
        Directory.CreateDirectory(directory);
        var name = $"{DateTime.UtcNow.Ticks}.png";
        await readback.SaveToFileAsync(texture, png, this.PathOf(name)).ConfigureAwait(false);
        return (look, name);
    }

    private string PathOf(string name) => Path.Combine(directory, Path.GetFileName(name));

    public void Delete(string name)
    {
        if (name.Length == 0)
            return;
        try
        {
            File.Delete(this.PathOf(name));
        }
        catch (IOException)
        {
            // Still being read. A small file stays behind.
        }
    }
}
