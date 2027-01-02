using System;
using System.Collections.Generic;
using System.Linq;

namespace TailorsErrands.Ways;

/// <summary>What can come of a way, best first.</summary>
public enum Prospect
{
    /// <summary>It leads there, however long that takes.</summary>
    Possible,

    /// <summary>Only for real money.</summary>
    Paid,

    /// <summary>It asks for something nobody knows how to get.</summary>
    Unclear,

    /// <summary>Not any more, or not at this time.</summary>
    Closed,
}

/// <param name="Others">Ways that are the same, but ask for something else to be done first. One of them is enough.</param>
/// <param name="Minutes">See <see cref="Judge"/>.</param>
public sealed record Option(Way Way, Reach Reach, IReadOnlyList<Way> Others, Prospect Prospect, float Minutes);

/// <summary>Something to get, and the way to do it.</summary>
public readonly record struct Deed(uint Item, uint Count, Way Way);

/// <summary>What really has to be done for some deeds.</summary>
/// <param name="Way">Null if the character has it already, and only has to open it.</param>
/// <param name="For">The places of those deeds in their list.</param>
public sealed record Act(uint Item, uint Count, Way? Way, IReadOnlyList<int> For);

/// <summary>The quests that still have to be done for something.</summary>
/// <param name="Left">How many there are, with the last one.</param>
/// <param name="Quest">The first of them. A row in the Quest sheet.</param>
/// <param name="Next">Its name.</param>
/// <param name="Place">Where that one starts. Null if it is not known.</param>
public sealed record QuestLine(int Left, uint Quest, string Next, Location? Place);

/// <summary>
/// Weighs the ways to get things for the character who is logged in: about how many minutes of play each one takes. That is rough, and only good for putting the
/// easiest one first, so nobody gets to see the numbers. Everything is remembered, but the character moves on, so make a new one every now and then.
/// </summary>
/// <param name="market">Knows the prices on the market board. Null if nobody does.</param>
public sealed class Judge(WayFinder finder, ICharacter character, IMarket? market = null)
{
    private const float Never = 6000, Trip = 2.5f, Talk = 0.5f, OneQuest = 12;
    private const uint Mgp = 29;
    private const int Deepest = 20; // how far it follows what is traded for something else

    private readonly Dictionary<uint, IReadOnlyList<Option>> known = [], inside = [];
    private readonly Dictionary<uint, QuestLine?> lines = [];
    private readonly Dictionary<uint, bool> visited = [];

    // What the character and the market were asked, and the answers.
    private readonly Dictionary<(NeedKind Kind, uint Id), bool?> needs = [];
    private readonly Dictionary<uint, uint> counts = [];
    private readonly Dictionary<uint, Quote?> quotes = [];

    // Two things can be traded for each other, so the search has to end somewhere: at what it is looking into already.
    private readonly HashSet<uint> sorting = [], earning = [];
    private readonly uint level = character.Level;
    private bool cut; // it did, so what was found on the way there is not worth remembering

    public WayFinder Finder => finder;

    /// <summary>Whether everything found out here still holds, because the character still gives the same answers and the market has the same prices.</summary>
    public bool IsCurrent() => this.level == character.Level && this.counts.All(count => character.CountOf(count.Key) == count.Value)
        && this.needs.All(need => character.Has(new Need(need.Key.Kind, need.Key.Id, string.Empty)) == need.Value)
        && this.quotes.All(quote => market?.Find(quote.Key) == quote.Value);

    public bool? Has(Need need)
        => need.Kind == NeedKind.Listing ? false : this.needs.TryGetValue((need.Kind, need.Id), out var known) ? known : this.needs[(need.Kind, need.Id)] = character.Has(need);

    public uint CountOf(uint item) => this.counts.TryGetValue(item, out var known) ? known : this.counts[item] = character.CountOf(item);

    /// <summary>The ways to get an item, the easiest one first.</summary>
    public IReadOnlyList<Option> Of(uint item) => this.known.TryGetValue(item, out var options) ? options : this.Remember(this.known, item, finder.Of(item));

    /// <summary>The ways to get what a piece comes in, the easiest one first.</summary>
    public IReadOnlyList<Option> Inside(Way way)
        => way.Container == 0 ? [] : this.inside.TryGetValue(way.Container, out var options) ? options : this.Remember(this.inside, way.Container, way.Inner);

    /// <summary>Whether a way is there for the character. How to get a coffer does not matter any more once they have it.</summary>
    public Reach ReachOf(Way way) => (way.Container != 0 && this.CountOf(way.Container) > 0 ? way with { Inner = [] } : way).ReachFor(this.Has);

    /// <summary>What closes a way, in words. Empty if nothing does.</summary>
    public string ClosedBy(Way way) => way.Needs.Concat(way.Inner.SelectMany(inner => inner.Needs)).FirstOrDefault(need => need.Final && this.Has(need) == false)?.Missing ?? string.Empty;

    /// <summary>What is left to do for a need. Null if that takes no quest, or if it is done.</summary>
    public QuestLine? QuestsFor(Need need) => this.QuestsTo(need.Quest);

    /// <inheritdoc cref="QuestsFor"/>
    public QuestLine? QuestsTo(uint quest)
    {
        if (quest == 0)
            return null;
        if (this.lines.TryGetValue(quest, out var line))
            return line;
        if (!IsDone(quest))
        {
            var (count, first) = finder.QuestsLeft(quest, IsDone);
            var (name, place) = finder.AboutQuest(first);
            line = new QuestLine(count, first, name, place);
        }

        return this.lines[quest] = line;

        bool IsDone(uint row) => this.Has(new Need(NeedKind.Quest, row, string.Empty)) == true;
    }

    /// <summary>Where to go for each of some ways, so that it takes few trips. Null for one without a place.</summary>
    public IReadOnlyList<Location?> PlacesFor(IReadOnlyList<Way> ways)
    {
        var places = ways.Select(way => this.Reachable(way.Places)).ToList();
        var votes = new Dictionary<string, int>();
        foreach (var zones in places.Select(some => some.Select(place => place.Zone).Distinct().ToList()))
        {
            foreach (var zone in zones)
                votes[zone] = votes.GetValueOrDefault(zone) + (zones.Count == 1 ? 100 : 1); // there is no way around that one
        }

        return [.. places.Select(some => some.MaxBy(place => votes[place.Zone]))]; // the first one, if several have the same number
    }

    /// <summary>Turns pieces that come in a coffer into the coffer, and counts what comes together once.</summary>
    public List<Act> ActsFor(IReadOnlyList<Deed> deeds)
    {
        var acts = new List<Act>();
        foreach (var (i, (item, count, way)) in deeds.Index())
        {
            var isInside = way.Container != 0;
            var (what, amount) = isInside ? (way.Container, (uint)MathF.Ceiling(count * 100 / way.Chance)) : (item, count);
            var at = acts.FindIndex(act => isInside ? act.Item == what : act.Item == what || (act.Way is { } other && other.With.Contains(what) && IsSameTrade(other, way)));
            if (at < 0)
            {
                acts.Add(new Act(what, amount, isInside ? this.Inside(way) is [var best, ..] ? best.Way : way : way, [i]));
                continue;
            }

            var together = acts[at].Item != what || acts[at].For.Any(deed => way.With.Contains(deeds[deed].Item));
            acts[at] = acts[at] with { Count = together ? Math.Max(acts[at].Count, amount) : acts[at].Count + amount, For = [.. acts[at].For, i] };
        }

        for (var i = 0; i < acts.Count; i++)
        {
            if (deeds[acts[i].For[0]].Way.Container == 0)
                continue;
            var have = this.CountOf(acts[i].Item);
            acts[i] = have >= acts[i].Count ? acts[i] with { Way = null } : acts[i] with { Count = acts[i].Count - have };
        }

        return acts;

        static bool IsSameTrade(Way one, Way other) => one.Title == other.Title && one.Prices.SequenceEqual(other.Prices) && one.Places.FirstOrDefault() == other.Places.FirstOrDefault();
    }

    /// <summary>How long it takes to do all of these. One trip is good for everything there, one quest for all it opens, and a duty can drop more than one piece.</summary>
    public float Weigh(IReadOnlyList<Deed> deeds)
    {
        var acts = this.ActsFor(deeds);
        var ways = acts.Where(act => act.Way != null).Select(act => act.Way!).ToList();
        var places = this.PlacesFor(ways).OfType<Location>().ToList();
        var minutes = 0.2f * (acts.Count - ways.Count);
        minutes += places.DistinctBy(place => place.Zone).Sum(place => Trip + (finder.Remoteness(place) / 2f) + (this.CanVisit(place) ? 0 : 120));
        minutes += places.DistinctBy(place => (place.Zone, place.Person)).Count() * Talk;
        minutes += ways.SelectMany(way => way.Needs).Distinct().Sum(this.Unlock);
        foreach (var runs in acts.Where(act => act.Way != null).GroupBy(act => (act.Way!.Kind, act.Way.Title, act.Way.World)))
        {
            var tries = runs.Select(act => act.Count * 100 / act.Way!.Chance).ToList();
            minutes += this.OneTry(runs.First().Way!) * (runs.Key.World != 0 ? 1 : runs.Key.Kind == WayKind.MarketBoard ? MathF.Sqrt(tries.Sum()) : (tries.Max() + tries.Sum()) / 2);
        }

        var prices = new Dictionary<uint, long>();
        foreach (var (price, times) in acts.Where(act => act.Way is { Materials: false, Kind: not WayKind.Event }).SelectMany(act => act.Way!.Prices.Select(price => (price, act.Count))))
            prices[price.Item] = prices.GetValueOrDefault(price.Item) + ((long)price.Count * times);
        return MathF.Min(Never, minutes + prices.Sum(price => this.Earn(price.Key, price.Value)));
    }

    /// <summary>Puts first what is easiest for the character, and last what does not lead anywhere.</summary>
    public IReadOnlyList<Option> Sort(uint item, IReadOnlyList<Way> ways)
    {
        ways = [.. ways.Select(way => way.IsMarket && this.QuoteFor(item) is { } quote ? finder.WithPrice(way, item, quote, this.CountOf(Price.Gil)) : way)];

        // Many events come back each year under a new number, and only the last time matters.
        var events = ways.Where(way => way.Kind == WayKind.Event).ToList();
        var last = events.FirstOrDefault(way => this.ReachOf(way) != Reach.Closed) ?? events.MaxBy(FestivalOf);
        return
        [
            .. ways.Where(way => way.Kind != WayKind.Event || way == last)
                .GroupBy(way => (way.Kind, way.Title, string.Join(',', way.Prices), way.Places.Count > 0 ? way.Places[0] : null))
                .Select(same => same.OrderBy(this.ReachOf).ToList())
                .Select(same => new Option(same[0], this.ReachOf(same[0]), same[1..], this.ProspectOf(same[0]), this.Weigh([new Deed(item, 1, same[0])])))
                .OrderBy(option => option.Prospect).ThenBy(option => option.Minutes).ThenBy(option => option.Way.Kind).ThenBy(option => option.Way.Trouble),
        ];
    }

    private IReadOnlyList<Option> Remember(Dictionary<uint, IReadOnlyList<Option>> where, uint item, IReadOnlyList<Way> ways)
    {
        if (this.sorting.Count == Deepest || !this.sorting.Add(item))
        {
            this.cut = true;
            return [];
        }

        var before = this.cut;
        this.cut = false;
        var options = this.Sort(item, ways);
        this.sorting.Remove(item);
        if (!this.cut || this.sorting.Count + this.earning.Count == 0)
            where[item] = options;
        this.cut |= before;
        return options;
    }

    private Quote? QuoteFor(uint item) => this.quotes.TryGetValue(item, out var known) ? known : this.quotes[item] = market?.Find(item);

    private static uint FestivalOf(Way way) => way.Needs.Where(need => need.Kind == NeedKind.Event).Select(need => need.Id).FirstOrDefault();

    // Places the character has been to, if there are any.
    private IReadOnlyList<Location> Reachable(IReadOnlyList<Location> places)
        => places.Count > 1 && places.Where(this.CanVisit).ToList() is { Count: > 0 } reachable ? reachable : places;

    private bool CanVisit(Location place)
        => this.visited.TryGetValue(place.Territory, out var can) ? can : this.visited[place.Territory] = this.Has(place.Visit) != false;

    private Prospect ProspectOf(Way way)
    {
        if (this.ReachOf(way) == Reach.Closed)
            return Prospect.Closed;
        if (way.IsPaid)
            return Prospect.Paid;
        if (way.Container != 0 && this.CountOf(way.Container) == 0)
            return this.Inside(way) is [var inner, ..] ? inner.Prospect : Prospect.Unclear;
        return way.Materials || way.Kind == WayKind.Event ? Prospect.Possible // what an event asks for is there while it is on
            : way.Prices.Where(price => !finder.IsCurrency(price.Item) && this.CountOf(price.Item) < price.Count).Select(price => this.Of(price.Item) is [var best, ..] ? best.Prospect : Prospect.Unclear).DefaultIfEmpty().Max();
    }

    // What has to be done before a way is open.
    private float Unlock(Need need) => this.Has(need) switch
    {
        true => 0,
        null => need.Kind == NeedKind.Achievement ? 120 : 30,
        _ => need.Final ? Never : this.QuestsFor(need) is { } quests ? MathF.Min(quests.Left * OneQuest, 1500) : need.Kind switch
        {
            NeedKind.Level or NeedKind.Achievement => 240,
            NeedKind.Book => 60,
            NeedKind.Listing => 600,
            _ => 120,
        },
    };

    // Doing it once, without the way there and the price.
    private float OneTry(Way way) => way.Kind switch
    {
        WayKind.Vendor or WayKind.GrandCompany or WayKind.Exchange or WayKind.Upgrade or WayKind.OnlineStore => 0,
        WayKind.MarketBoard => Trip + Talk + (way.World != 0 ? way.Trouble : this.CountOf(Price.Gil) switch { >= 1_000_000 => 4, >= 100_000 => 10, _ => 40 }), // without a price it can cost anything
        WayKind.Craft => 4 + (way.Trouble / 10) + (3 * way.Prices.Count(price => this.CountOf(price.Item) < price.Count)),
        WayKind.Quest => OneQuest * (this.QuestsTo(way.Quest)?.Left ?? 1),
        WayKind.Duty => this.OneRun(way),
        WayKind.Achievement => way.Achievement == 0 || this.Has(new Need(NeedKind.Achievement, way.Achievement, string.Empty)) == true ? 3 : 300,
        WayKind.Event => 20,
        WayKind.Levequest => 40,
        WayKind.Fate => 45,
        WayKind.Monster => 60,
        WayKind.Treasure => 15,
        WayKind.DeepDungeon => 45,
        WayKind.FieldOperation => 10,
        WayKind.Venture => 10, // an hour, but the retainer does it
        WayKind.Voyage => 240,
        WayKind.PvpSeries => 300,
        WayKind.Relic => 1200,
        _ => 600,
    };

    private float OneRun(Way way)
    {
        var minutes = way.Challenge switch { Challenge.Trial => 8, Challenge.Raid or Challenge.Extreme or Challenge.Savage => 12, Challenge.Alliance or Challenge.Variant => 25, Challenge.Chaotic => 60, Challenge.Ultimate => 600, _ => 15 };
        if (way.Unrestricted && this.level >= way.Level + 10)
            return MathF.Max(4, 0.4f * minutes);
        var party = way.Challenge switch { Challenge.Extreme => 5, Challenge.Savage => 8, _ => 1 }; // to find one, and to learn it
        return (minutes * party) + (this.level < way.Level ? 15 * (way.Level - this.level) : 0);
    }

    // To have enough of something. What is at hand costs little, but more the larger a part of it goes.
    private float Earn(uint item, long count)
    {
        var have = this.CountOf(item);
        if (item == Price.Gil) // four hours for a million. Somebody who has a lot makes it faster, but would not throw it away either.
            return (240 * (count / 1_000_000f) * Math.Clamp((float)count / Math.Max(have, 1), 0.1f, 1)) + (have >= count ? 0 : 30);
        if (finder.IsCurrency(item))
            return have >= count ? 5f * count / have : 30 + (240 * MathF.Min(1, (float)(count - have) / (item == Mgp ? 500_000 : finder.MostOf(item))));
        if (have >= count)
            return 0;
        if (this.earning.Count == Deepest || !this.earning.Add(item))
        {
            this.cut = true;
            return Never;
        }

        var minutes = this.Of(item) is [var best, ..] ? this.Weigh([new Deed(item, (uint)(count - have), best.Way)]) : Never;
        this.earning.Remove(item);
        return minutes;
    }
}
