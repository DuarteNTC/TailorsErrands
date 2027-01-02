using System;
using System.Collections.Generic;
using Dalamud.Configuration;
using TailorsErrands.Automation;
using TailorsErrands.Looks;
using TailorsErrands.Windows;

namespace TailorsErrands;

// The namespace and class name are written into the saved file, so renaming either one loses users' settings.
[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    /// <summary>Newest first.</summary>
    public List<Look> Looks { get; set; } = [];

    /// <summary>The window can not be moved or resized.</summary>
    public bool Locked { get; set; }

    public Layout Layout { get; set; }

    /// <summary>Size of the book, 1 is as large as the picture of the design. 0 until the player changes it.</summary>
    public float WindowScale { get; set; }

    /// <summary>The same for the gallery.</summary>
    public float GalleryScale { get; set; }

    /// <summary>Which of the colours the gallery has.</summary>
    public int GalleryColours { get; set; }

    /// <summary>Whether to look up prices on Universalis.</summary>
    public bool MarketPrices { get; set; } = true;

    /// <summary>Who came along to the last duty that the plugin ran.</summary>
    public Company Company { get; set; }

    /// <summary>How much more than the known price the plugin may pay on the market board, in percent.</summary>
    public int ExtraCost { get; set; } = 10;

    /// <summary>By retainer. The game only knows the names after a summoning bell was used.</summary>
    public Dictionary<ulong, string> RetainerNames { get; set; } = [];

    /// <summary>Items in the armoire by character, as they were when it was last open. The game's own record of it is often out of date.</summary>
    public Dictionary<ulong, List<uint>> Armoires { get; set; } = [];

    /// <summary>When each storage was last read (UTC), by character.</summary>
    public Dictionary<ulong, Dictionary<string, DateTime>> LastRead { get; set; } = [];

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
