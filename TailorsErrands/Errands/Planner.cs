using System;
using System.Collections.Generic;
using System.Linq;
using TailorsErrands.Looks;
using TailorsErrands.Owned;
using TailorsErrands.Ways;

namespace TailorsErrands.Errands;

/// <summary>
/// Finds the easiest errands for a whole look, and the order to run them in. That is more than the best way for each piece: one trip can be good for several,
/// a coffer can hold more than one, and money can only be spent once.
/// </summary>
public sealed class Planner
{
    private static readonly Way Nothing = new(WayKind.Unknown, 0, string.Empty, string.Empty);

    private readonly Judge judge;
    private readonly List<Task> tasks = [];
    private readonly List<(Deed Deed, Task Task)> deeds = []; // what was decided for, and what came of it
    private readonly Dictionary<uint, long> left = []; // of the money, after what can be done now

    // Pieces to get, or a dye for them. One of the items is enough.
    private sealed record Want(List<LookPiece> For, uint Count, List<uint> Items);

    // A colour for a piece, and the dyes that make it.
    private readonly record struct Colour(LookPiece Piece, IReadOnlyList<uint> Makers);

    // Something to get in one place or by doing one thing. What goes together becomes one errand later.
    private sealed class Task(uint item, uint count, Way? way, IReadOnlyList<LookPiece> pieces, Turn turn, bool isDye)
    {
        public uint Item => item;

        public uint Count { get; set; } = count;

        /// <summary>Null for a coffer the character has.</summary>
        public Way? Way => way;

        public IReadOnlyList<LookPiece> For { get; set; } = pieces;

        public float Chance { get; init; } = 100;

        public Location? Place { get; set; }

        public Turn Turn { get; set; } = turn;

        /// <summary>A dye is the last thing to get.</summary>
        public bool IsDye => isDye;

        public float Minutes { get; set; }

        /// <summary>What it needs from others, and the items it needs that for.</summary>
        public Dictionary<uint, Task> After { get; } = [];

        public bool IsVisit => this.Place is { Person.Length: > 0 } && way!.Kind is WayKind.Vendor or WayKind.GrandCompany or WayKind.Exchange or WayKind.Upgrade;

        /// <summary>The same for tasks that go together.</summary>
        public string Stop => way == null ? $"open {item}"
            : way.IsMarket ? way.IsSoldOut ? "market, some day" : "market"
            : way.Recipe != 0 ? $"recipe {way.Recipe}"
            : this.IsVisit ? $"visit {this.Place}" : $"{way.Kind} {way.Title}";

        /// <summary>What it costs. The materials of a recipe are not in it.</summary>
        public IEnumerable<Price> Prices => way is { Materials: false } ? way.Prices.Select(price => price.Times(this.Count)) : [];
    }

    private Planner(Judge judge) => this.judge = judge;

    /// <param name="pieces">The pieces of the look.</param>
    /// <param name="judge">Knows what is easy for the character.</param>
    public static List<Errand> For(IReadOnlyList<Wanted> pieces, Judge judge, Belongings belongings)
    {
        var errands = new List<Errand>();
        var wants = new List<Want>();
        foreach (var same in pieces.GroupBy(piece => (piece.Piece.Kind, piece.Piece.Id, piece.Piece.Id == 0 ? piece.Piece.Name : null))) // one ring is enough for both hands
        {
            var wanted = same.First();
            var many = same.Select(one => one.Piece).ToList();
            var (having, where) = belongings.Of(wanted.Piece.Kind, wanted.Piece.Id, wanted.Item);
            if (having == Having.ToUnlock)
                Do(ErrandKind.Unlock, "Use what unlocks it", wanted.Item);
            else if (having == Having.WithRetainer)
                Do(ErrandKind.Fetch, "Call your retainers", wanted.Item);
            else if (having == Having.Missing && wanted.Owned != 0)
                Do(ErrandKind.Swap, "Use what you have", wanted.Owned);
            else if (having == Having.Missing && wanted.Excuse.Length > 0 && wanted.Alike.Count == 0)
                errands.Add(new Errand(ErrandKind.Get, Turn.Never, wanted.Excuse) { Gains = [new Gain(wanted.Item, 1, many)] });
            else if (having == Having.Missing)
                wants.Add(new Want(many, 1, wanted.Excuse.Length > 0 ? [.. wanted.Alike] : [wanted.Item, .. wanted.Alike]));

            void Do(ErrandKind kind, string title, uint item) => errands.Add(new Errand(kind, Turn.Now, title)
            {
                Gains = [new Gain(item, 1, many) { Where = item == wanted.Item ? where : belongings.Of(PieceKind.Gear, item, 0).Where }],
            });
        }

        errands.AddRange(new Planner(judge).Find(wants, LackingFor(pieces, judge)));
        var together = errands.Where(errand => errand.Way == null).GroupBy(errand => (errand.Turn, errand.Title)).Select(same => same.First() with { Gains = [.. same.SelectMany(errand => errand.Gains)] });
        return [.. together.Concat(errands.Where(errand => errand.Way != null)).OrderBy(errand => errand.Turn).ThenByDescending(errand => errand.Kind != ErrandKind.Get)]; // what takes no trip is done first
    }

    /// <summary>
    /// Plans for somebody who does not exist. The first plan for a look takes many times as long as the next ones, because nobody asked about its pieces before,
    /// and the player would notice that.
    /// </summary>
    /// <param name="looks">The gear in each look.</param>
    public static void Practise(WayFinder finder, IEnumerable<IReadOnlyList<uint>> looks)
    {
        var judge = new Judge(finder, new Nobody());
        foreach (var gear in looks)
            For([.. gear.Select(item => new Wanted(new LookPiece { Kind = PieceKind.Gear, Id = item }, item, 0, [.. finder.LikeIt(item)], []))], judge, new Belongings());
    }

    private sealed class Nobody : ICharacter
    {
        public uint Level => 1;

        public bool? Has(Need need) => null;

        public uint CountOf(uint item) => 0;
    }

    // The colours the character has no dye for. The same dye can be good for several.
    private static List<Colour> LackingFor(IReadOnlyList<Wanted> pieces, Judge judge)
    {
        var used = new Dictionary<uint, uint>();
        var lacking = new List<Colour>();
        foreach (var colour in pieces.SelectMany(piece => piece.Dyes.Select(makers => new Colour(piece.Piece, makers))).Where(colour => colour.Makers.Count > 0))
        {
            var dye = colour.Makers.FirstOrDefault(maker => judge.CountOf(maker) > used.GetValueOrDefault(maker));
            if (dye == 0)
                lacking.Add(colour);
            else
                used[dye] = used.GetValueOrDefault(dye) + 1;
        }

        return lacking;
    }

    private List<Errand> Find(List<Want> wants, List<Colour> colours)
    {
        var lost = this.AddBest(wants, Turn.Now, false);
        this.AddSteps();
        this.TakeTurns(this.tasks);

        // A dye waits for its piece. There is no use in one for a piece that may never come. A piece the character has is not in here.
        var turns = this.tasks.SelectMany(task => task.For.Select(piece => (piece, task.Turn))).Concat(lost.SelectMany(errand => errand.Gains).SelectMany(gain => gain.For).Select(piece => (piece, Turn.Never)))
            .GroupBy(one => one.piece, one => one.Item2).ToDictionary(piece => piece.Key, piece => piece.Max());
        foreach (var turn in colours.GroupBy(colour => turns.GetValueOrDefault(colour.Piece)).Where(turn => turn.Key is Turn.Now or Turn.Later).OrderBy(turn => turn.Key).ToList())
        {
            var before = this.tasks.Count;
            lost.AddRange(this.AddBest(
                [.. turn.GroupBy(colour => string.Join(' ', colour.Makers)).Select(same => new Want([.. same.Select(colour => colour.Piece).Distinct()], (uint)same.Count(), [.. same.First().Makers]))],
                turn.Key, true));
            this.TakeTurns(this.tasks[before..]);
        }

        foreach (var turn in this.tasks.GroupBy(task => task.Turn))
        {
            foreach (var (task, place) in turn.Zip(this.judge.PlacesFor([.. turn.Select(task => task.Way ?? Nothing)])))
                task.Place = place;
        }

        return [.. this.InOrder(), .. lost];
    }

    /// <summary>Decides how to get some things, all of them in the same turn if that is possible.</summary>
    /// <returns>What there is no way to.</returns>
    private List<Errand> AddBest(List<Want> wants, Turn turn, bool isDye)
    {
        var lost = new List<Errand>();
        var possible = new List<(Want Want, List<Deed> Choices)>();
        foreach (var want in wants)
        {
            // Another piece that looks the same has to be easier, not just as easy. On the market board it is enough if it is a good deal cheaper.
            var all = want.Items.SelectMany((item, i) => this.judge.Of(item)
                .Select(option => (Deed: new Deed(item, want.Count, option.Way), option.Prospect, Minutes: option.Minutes + (i == 0 || isDye ? 0 : option.Way.World != 0 ? 0.25f : 1)))).ToList();
            if (all.Count == 0)
            {
                lost.Add(new Errand(ErrandKind.Get, Turn.Never, this.judge.Finder.IsGone(want.Items[0]) ? "Nobody can get it any more" : "No known way to get it") { Gains = [new Gain(want.Items[0], want.Count, want.For)] });
                continue;
            }

            var best = all.Min(choice => choice.Prospect);
            var choices = all.Where(choice => choice.Prospect == best).OrderBy(choice => choice.Minutes).Select(choice => choice.Deed).ToList();
            if (best == Prospect.Possible)
                possible.Add((want, choices));
            else
                this.Add([choices[0]], _ => want.For, best switch { Prospect.Paid => Turn.Paid, Prospect.Closed => Turn.Closed, _ => Turn.Never }, isDye);
        }

        var decided = this.deeds.Where(deed => deed.Task.Turn == turn).Select(deed => new List<Deed> { deed.Deed }).ToList();
        this.Add(this.Choose([.. decided, .. possible.Select(want => want.Choices)])[decided.Count..], i => possible[i].Want.For, turn, isDye);
        return lost;
    }

    /// <returns>What was added for the last of them.</returns>
    private Task? Add(IReadOnlyList<Deed> some, Func<int, IEnumerable<LookPiece>> pieces, Turn turn, bool isDye = false)
    {
        foreach (var act in this.judge.ActsFor(some))
        {
            // Nobody knows how many coffers it takes if something else can be in them. So it is one at a time, first those the character has.
            var way = some[act.For[0]].Way;
            var chance = way.Container != 0 ? way.Chance : 100;
            var have = chance < 100 ? this.judge.CountOf(act.Item) : 0;
            var mine = act.For.SelectMany(pieces).Distinct().ToList();
            this.tasks.Add(new Task(act.Item, have > 0 ? have : chance < 100 ? 1 : act.Count, have > 0 ? null : act.Way, mine, turn, isDye) { Chance = chance });
            this.deeds.AddRange(act.For.Select(i => (some[i], this.tasks[^1])));
        }

        return this.tasks.LastOrDefault();
    }

    // Starts with what is easiest for each piece alone, and tries whether something else is better for all of them together.
    private List<Deed> Choose(List<List<Deed>> wants)
    {
        var chosen = wants.ConvertAll(choices => choices[0]);
        if (wants.Count < 2)
            return chosen;

        // Only what has something in common with another piece can be better than that.
        var keys = wants.ConvertAll(choices => choices.ConvertAll(this.KeysOf));
        var common = keys.SelectMany(want => want.SelectMany(some => some).Distinct()).CountBy(key => key).Where(key => key.Value > 1).Select(key => key.Key).ToHashSet();
        var least = this.judge.Weigh(chosen);
        for (var better = true; better;)
        {
            better = false;
            foreach (var key in common)
                better |= Try([.. chosen.Select((deed, i) => keys[i].FindIndex(some => some.Contains(key)) is >= 0 and var at ? wants[i][at] : deed)]);
            for (var i = 0; i < wants.Count; i++)
            {
                for (var at = 0; at < wants[i].Count; at++)
                {
                    if (at == 0 || keys[i][at].Overlaps(common))
                        better |= Try([.. chosen[..i], wants[i][at], .. chosen[(i + 1)..]]);
                }
            }
        }

        return chosen;

        bool Try(List<Deed> other)
        {
            if (other.SequenceEqual(chosen))
                return false;
            var minutes = this.judge.Weigh(other);
            if (minutes > least - 0.1f)
                return false;
            (chosen, least) = (other, minutes);
            return true;
        }
    }

    // What a way can have in common with others: where it goes, what is done, what is opened and what is paid.
    private HashSet<string> KeysOf(Deed deed)
    {
        var keys = new HashSet<string>();
        if (deed.Way.Container != 0)
            keys.Add($"open {deed.Way.Container}");
        if (this.judge.ActsFor([deed])[0].Way is not { } way)
            return keys;
        keys.UnionWith(way.Places.Select(place => place.Zone));
        if (way.Places.Count == 0)
            keys.Add($"{way.Kind} {way.Title} {way.World}");
        if (!way.Materials)
            keys.UnionWith(way.Prices.Where(price => this.judge.CountOf(price.Item) < price.Count).Select(price => $"pay {price.Item}"));
        return keys;
    }

    // What has to be handed over may have to be got first, and that can take something else again.
    private void AddSteps()
    {
        const int Most = 60; // two things that are traded for each other would go on forever
        var needed = new Dictionary<uint, uint>();
        var steps = new Dictionary<uint, Task>();
        for (var i = 0; i < this.tasks.Count && i < Most; i++)
        {
            var task = this.tasks[i];
            if (task.Turn != Turn.Now || task.Way is null or { Kind: WayKind.Event })
                continue;
            foreach (var price in task.Prices.Where(price => !this.judge.Finder.IsCurrency(price.Item)).ToList())
            {
                var all = needed[price.Item] = needed.GetValueOrDefault(price.Item) + price.Count;
                var have = this.judge.CountOf(price.Item);
                if (all <= have)
                    continue;
                if (steps.TryGetValue(price.Item, out var step))
                {
                    step.For = [.. step.For.Union(task.For)];
                    if (step.Item == price.Item)
                        step.Count = all - have;
                }
                else if (this.judge.Of(price.Item) is [{ Prospect: Prospect.Possible } best, ..])
                {
                    step = steps[price.Item] = this.Add([new Deed(price.Item, all - have, best.Way)], _ => task.For, Turn.Now)!;
                }

                if (step != null && step != task)
                    task.After[price.Item] = step;
            }
        }
    }

    // Money goes to what is easiest first. What it is not enough for has to wait, and so does what needs something from an errand that waits.
    private void TakeTurns(IReadOnlyList<Task> some)
    {
        foreach (var task in some)
            task.Minutes = task.Way == null ? 0 : this.judge.Weigh([new Deed(task.Item, task.Count, task.Way)]);
        foreach (var task in some.Where(task => task is { Turn: Turn.Now, Way: not null }).OrderBy(task => task.Minutes))
        {
            var prices = task.Prices.Where(price => !task.After.ContainsKey(price.Item)).ToList();
            if (this.judge.ReachOf(task.Way!) != Reach.Open || this.judge.QuestsTo(task.Way!.Quest) is { Left: > 1 } || prices.Any(price => Left(price.Item) < price.Count))
                task.Turn = Turn.Later;
            else
                prices.ForEach(price => this.left[price.Item] = Left(price.Item) - price.Count);
        }

        for (var changed = true; changed;)
        {
            changed = false;
            foreach (var task in some.Where(task => task.Turn == Turn.Now && task.After.Values.Any(step => step.Turn != Turn.Now)))
                (task.Turn, changed) = (Turn.Later, true);
        }

        long Left(uint item) => this.left.TryGetValue(item, out var known) ? known : this.judge.CountOf(item);
    }

    // The quickest first, and right after that what else there is to do in the same zone. A trip that is only for dyes comes last.
    private IEnumerable<Errand> InOrder()
    {
        var stops = this.tasks.GroupBy(task => (task.Turn, task.Stop)).Select(stop => stop.ToList()).ToList();
        var zones = stops.GroupBy(ZoneOf).ToDictionary(zone => zone.Key, zone => zone.Min(MinutesOf));
        stops = [.. stops.OrderBy(stop => stop[0].Turn).ThenBy(stop => zones[ZoneOf(stop)]).ThenBy(stop => ZoneOf(stop).Zone).ThenBy(MinutesOf)];
        var done = new HashSet<Task>();
        var spent = new Dictionary<uint, uint>();
        while (stops.Count > 0)
        {
            // A stop can wait for another one that waits for a part of this one. Then it takes two visits.
            var next = stops.Find(stop => stop.All(task => IsReady(task, stop))) ?? stops.Select(stop => stop.FindAll(task => IsReady(task, []))).FirstOrDefault(part => part.Count > 0) ?? stops[0];
            done.UnionWith(next);
            stops = [.. stops.Select(stop => stop.FindAll(task => !done.Contains(task))).Where(stop => stop.Count > 0)];
            yield return this.Describe(next, spent);
        }

        bool IsReady(Task task, List<Task> together) => task.After.Values.All(step => done.Contains(step) || together.Contains(step));
        static (Turn Turn, string Zone) ZoneOf(List<Task> stop) => (stop[0].Turn, stop[0].Place?.Zone ?? stop[0].Stop);
        static float MinutesOf(List<Task> stop) => stop.Min(task => task.Minutes + (task.IsDye ? 10_000 : 0));
    }

    /// <param name="said">What is said about everything on the errand already.</param>
    private string WhereToBuy(Task task, IReadOnlyList<string> said)
        => string.Join(", ", task.Way!.Notes.Take(1).Except(said).Concat(task.Way.World != 0 && this.judge.Finder.MostOf(task.Item) > 1 ? ["sold in stacks"] : []));

    /// <param name="spent">What the errands before cost.</param>
    private Errand Describe(List<Task> stop, Dictionary<uint, uint> spent)
    {
        var isMarket = stop[0].Way is { IsMarket: true };
        if (isMarket) // world by world, and where the character is comes first
            stop = [.. stop.OrderBy(task => task.Way!.World == 0).ThenBy(task => task.Way!.Trouble).ThenBy(task => task.Way!.World)];
        var (way, place, turn) = (stop[0].Way, stop[0].Place, stop[0].Turn);
        var notes = stop.Skip(1).Aggregate(way?.Notes ?? [], (common, task) => [.. common.Intersect(task.Way?.Notes ?? [])]);
        if (isMarket && stop.Count > 1)
            notes = [.. notes.Where(note => note == way!.Notes[0])]; // more about each is on its own page
        var gains = stop.OrderBy(task => task.After.Count).GroupBy(task => task.Item) // a part can be for the look, and another part for something else to get
            .Select(same => new Gain(same.Key, (uint)same.Sum(task => task.Count), [.. same.SelectMany(task => task.For).Distinct()])
            {
                Prices = Together(same.SelectMany(task => task.Prices)),
                Chance = same.First().Chance,
                World = same.First().Way?.World ?? 0,
                Where = isMarket && stop.Count > 1 ? this.WhereToBuy(same.First(), notes) : string.Empty,
            }).ToList();
        if (way == null)
            return new Errand(ErrandKind.Open, turn, "Open what you have") { Gains = gains };

        var costs = new List<Cost>();
        foreach (var price in Together(gains.SelectMany(gain => gain.Prices)))
        {
            var before = spent.GetValueOrDefault(price.Item);
            var have = this.judge.CountOf(price.Item);
            costs.Add(new Cost(price, have > before ? have - before : 0, stop.Select(task => task.After.GetValueOrDefault(price.Item)?.Item ?? 0).Max()));
            spent[price.Item] = (uint)Math.Min(uint.MaxValue, (ulong)before + price.Count);
        }

        var needs = stop.SelectMany(task => task.Way!.Needs).Distinct().Where(need => need.Missing.Length > 0 && this.judge.Has(need) != true).ToList();
        if (place != null && this.judge.Has(place.Visit) == false)
            needs.Add(place.Visit);
        var title = stop[0].IsVisit ? $"Visit {place!.Person}" : !isMarket ? way.Title : stop.All(task => task.Way!.World == 0) ? "Look on the market board" : "Buy on the market board";
        return new Errand(ErrandKind.Get, turn, title)
        {
            Way = way,
            Place = place,
            Gains = gains,
            Costs = costs,
            Needs = needs,
            Notes = notes.Count == 0 && way.Level > 0 ? [$"Level {way.Level}"] : notes,
        };

        static List<Price> Together(IEnumerable<Price> prices) => [.. prices.GroupBy(price => price.Item, price => price.Count).Select(price => new Price(price.Key, (uint)Math.Min(uint.MaxValue, price.Sum(count => count))))];
    }
}
