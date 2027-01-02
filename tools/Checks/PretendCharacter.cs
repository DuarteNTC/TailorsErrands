using System;
using System.Collections.Generic;
using TailorsErrands.Ways;

/// <summary>Somebody to find ways and errands for. At first they did everything outside of events, and have nothing.</summary>
internal sealed class PretendCharacter : ICharacter
{
    public Func<Need, bool?> Did { get; set; } = need => need.Kind is not (NeedKind.Event or NeedKind.Series or NeedKind.QuestOpen);

    public Dictionary<uint, uint> Bags { get; } = [];

    /// <summary>How many there are of everything else.</summary>
    public Func<uint, uint> Others { get; set; } = _ => 0;

    public uint Level { get; set; } = 100;

    public bool? Has(Need need) => this.Did(need);

    public uint CountOf(uint item) => this.Bags.TryGetValue(item, out var count) ? count : this.Others(item);
}
