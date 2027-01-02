using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace TailorsErrands.Ways;

/// <summary>The ways to get things, sorted for the character who is logged in.</summary>
public sealed class WayBook(Func<WayFinder> createFinder, ICharacter character, IMarket market)
{
    private const int Fresh = 2000; // milliseconds. A quest may be finished while the page about it is open.

    private Task<WayFinder>? finder;
    private Judge? judge;
    private long judgeUntil;
    private int judgedWith; // the version of the prices

    /// <summary>Null while it is still being read, and if that failed.</summary>
    public WayFinder? Finder => this.finder is { IsCompletedSuccessfully: true } ready ? ready.Result : null;

    public bool Failed => this.finder is { IsFaulted: true };

    /// <summary>Knows what is easy for the character at this moment. Null while <see cref="Finder"/> is.</summary>
    public Judge? Judge
    {
        get
        {
            if (this.Finder is not { } finder)
                return null;
            var now = Environment.TickCount64;
            if (this.judge?.Finder == finder && now < this.judgeUntil && this.judgedWith == market.Version)
                return this.judge;
            (this.judgeUntil, this.judgedWith) = (now + Fresh, market.Version);
            return this.judge = this.judge?.Finder == finder && this.judge.IsCurrent() ? this.judge : new Judge(finder, character, market);
        }
    }

    /// <summary>Reads everything in the background, once.</summary>
    /// <param name="practise">Happens there too, before anybody else gets the finder.</param>
    public void Load(Action<WayFinder>? practise = null) => this.finder ??= Task.Run(() =>
    {
        var made = createFinder();
        practise?.Invoke(made);
        return made;
    });

    /// <summary>Whether the prices on the market board are known.</summary>
    public MarketState Prices => market.State;

    public bool? Has(Need need) => need.Kind == NeedKind.Listing ? false : character.Has(need);

    /// <summary>The ways to get an item, the easiest one first. Empty while <see cref="Finder"/> is null.</summary>
    public IReadOnlyList<Option> Of(uint item) => this.Judge?.Of(item) ?? [];

    /// <summary>The ways to get what a piece comes in, the easiest one first.</summary>
    public IReadOnlyList<Option> Inside(Way way) => this.Judge?.Inside(way) ?? [];

    /// <summary>A way in a few words. For something inside of something else, that is what to look for, and then the best way to that.</summary>
    public string InShort(Option option)
    {
        var inner = this.Inside(option.Way);
        var isLocked = option.Reach == Reach.Locked && !option.Way.IsMarket; // it says so itself
        return option.Way.Short + (inner.Count > 0 ? $": {inner[0].Way.Short}" : string.Empty) + (isLocked ? " (locked)" : string.Empty);
    }
}
