using System.Collections.Generic;
using Dalamud.Plugin;

namespace TailorsErrands.Automation;

/// <summary>Keeps plugins that click through the game's questions away from the ones a job has to read first. They all look at a list of who wants that.</summary>
public sealed class Hush(IDalamudPluginInterface plugins)
{
    private static readonly string[] Lists = ["YesAlready.StopRequests", "TextAdvance.StopRequests"];

    public void Set(bool quiet)
    {
        foreach (var name in Lists)
        {
            if (!plugins.TryGetData<HashSet<string>>(name, out var requests))
                continue; // that plugin is not there
            if (quiet)
                requests.Add(plugins.InternalName);
            else
                requests.Remove(plugins.InternalName);
            plugins.RelinquishData(name);
        }
    }
}
