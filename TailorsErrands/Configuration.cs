using System;
using System.Collections.Generic;
using Dalamud.Configuration;
using TailorsErrands.Looks;

namespace TailorsErrands;

// The namespace and class name are written into the saved file, so renaming either one loses users' settings.
[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    /// <summary>Newest first.</summary>
    public List<Look> Looks { get; set; } = [];

    /// <summary>By retainer. The game only knows the names after a summoning bell was used.</summary>
    public Dictionary<ulong, string> RetainerNames { get; set; } = [];

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
