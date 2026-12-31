using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace TailorsErrands.Ways;

/// <param name="Others">Ways that are the same, but ask for something else to be done first. One of them is enough.</param>
public sealed record Option(Way Way, Reach Reach, IReadOnlyList<Way> Others);

/// <summary>The ways to get things, sorted for the character who is logged in.</summary>
/// <param name="has">Whether the character meets a need. Null if the game does not tell.</param>
public sealed class WayBook(Func<WayFinder> createFinder, Func<Need, bool?> has)
{
    private const int Fresh = 2000; // milliseconds. A quest may be finished while the page about it is open.

    private readonly Dictionary<uint, (long Until, IReadOnlyList<Option> Options)> sorted = [];
    private Task<WayFinder>? finder;

    /// <summary>Null while it is still being read, and if that failed.</summary>
    public WayFinder? Finder => this.finder is { IsCompletedSuccessfully: true } ready ? ready.Result : null;

    public bool Failed => this.finder is { IsFaulted: true };

    /// <summary>Reads everything in the background, once.</summary>
    public void Load() => this.finder ??= Task.Run(createFinder);

    public bool? Has(Need need) => has(need);

    /// <summary>What closes a way, in words. Empty if nothing does.</summary>
    public string ClosedBy(Way way) => way.Needs.Concat(way.Inner.SelectMany(inner => inner.Needs)).FirstOrDefault(need => need.Final && has(need) == false)?.Missing ?? string.Empty;

    /// <summary>The ways to get an item, the best one first. Empty while <see cref="Finder"/> is null.</summary>
    public IReadOnlyList<Option> Of(uint item)
    {
        if (this.Finder is not { } finder)
            return [];
        var now = Environment.TickCount64;
        if (this.sorted.TryGetValue(item, out var known) && now < known.Until)
            return known.Options;
        var options = Sort(finder.Of(item), has, finder.IsClear);
        this.sorted[item] = (now + Fresh, options);
        return options;
    }

    /// <summary>The ways to get what a piece comes in, the best one first.</summary>
    public IReadOnlyList<Option> Inside(Way way) => Sort(way.Inner, has, way2 => this.Finder?.IsClear(way2) != false);

    /// <summary>A way in a few words. For something inside of something else, that is what to look for, and then the best way to that.</summary>
    public string InShort(Option option)
    {
        var (way, reach, _) = option;
        var inner = this.Inside(way);
        return way.Short + (inner.Count > 0 ? $": {inner[0].Way.Short}" : string.Empty) + (reach == Reach.Locked ? " (locked)" : string.Empty);
    }

    /// <summary>Puts first what the character can do right now, and last what asks for something nobody knows how to get.</summary>
    public static IReadOnlyList<Option> Sort(IReadOnlyList<Way> ways, Func<Need, bool?> has, Func<Way, bool> isClear)
    {
        // Many events come back each year under a new number, and only the last time matters.
        var events = ways.Where(way => way.Kind == WayKind.Event).ToList();
        var last = events.FirstOrDefault(way => way.ReachFor(has) != Reach.Closed) ?? events.MaxBy(FestivalOf);
        return
        [
            .. ways.Where(way => way.Kind != WayKind.Event || way == last)
                .GroupBy(way => (way.Kind, way.Title, string.Join(',', way.Prices), way.Places.Count > 0 ? way.Places[0] : null))
                .Select(same => same.OrderBy(way => way.ReachFor(has)).ToList())
                .Select(same => new Option(same[0], same[0].ReachFor(has), same[1..]))
                .OrderBy(option => option.Reach).ThenByDescending(option => isClear(option.Way)).ThenBy(option => option.Way.Kind).ThenBy(option => option.Way.Trouble),
        ];
    }

    private static uint FestivalOf(Way way) => way.Needs.Where(need => need.Kind == NeedKind.Event).Select(need => need.Id).FirstOrDefault();
}
