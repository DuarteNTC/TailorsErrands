using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using TailorsErrands.Ways;

namespace TailorsErrands.Market;

/// <summary>
/// Remembers what things cost on the market board, and has somebody look up what it does not know. Only what a page is about is ever asked for, many items in one
/// question, and again only after half an hour. Call it on the main thread.
/// </summary>
/// <param name="ask">Gets the world and the items, and brings the answer. Null if there is none.</param>
/// <param name="world">The world the character is on, 0 while nobody is logged in.</param>
/// <param name="isOn">Whether the player wants to see prices.</param>
/// <param name="clock">Milliseconds since some moment.</param>
public sealed class MarketPrices(Func<uint, IReadOnlyList<uint>, Task<string?>> ask, Func<uint> world, Func<bool> isOn, Func<long> clock, Action<string> log) : IMarket
{
    /// <summary>How many items fit in one question.</summary>
    public const int Most = 100;

    private const long Fresh = 30 * 60_000, Soon = 60_000, Pause = 1_000, FirstWait = 60_000, LongestWait = 16 * FirstWait;
    private static readonly JsonSerializerOptions Form = new(JsonSerializerDefaults.Web);

    private readonly Dictionary<(uint World, uint Item), (Quote? Quote, long Until)> known = [];
    private readonly HashSet<uint> wanted = []; // on the last world
    private (uint World, List<uint> Items, Task<Dictionary<uint, Quote>?> Answer, long Since)? asking;
    private uint lastWorld; // 0 while nobody wants to know a price
    private long nextQuestion;
    private long silentUntil;
    private long wait = FirstWait;

    public int Version { get; private set; }

    public MarketState State => this.Here() == 0 ? MarketState.Off : this.asking != null || this.wanted.Count > 0 ? MarketState.Asking : clock() < this.silentUntil ? MarketState.Silent : MarketState.Ready;

    public Quote? Find(uint item)
    {
        var here = this.Here();
        if (here == 0)
            return null;
        var isKnown = this.known.TryGetValue((here, item), out var found);
        if ((!isKnown || clock() >= found.Until) && clock() >= this.silentUntil && !(this.asking is { } question && question.World == here && question.Items.Contains(item)))
            this.wanted.Add(item); // what is known already is still good until the answer is there
        return found.Quote;
    }

    public void Learn(uint item, uint price)
    {
        var here = this.Here();
        if (here == 0)
            return;
        var seen = price == 0 ? null : new Listing(price, here, DateTime.UtcNow);
        if (!this.known.ContainsKey((here, item)))
            this.known[(here, item)] = (new Quote(seen, seen, seen), clock() + Fresh);
        foreach (var place in this.known.Keys.Where(place => place.Item == item).ToList())
        {
            var (quote, until) = this.known[place];

            // If the cheapest one far and wide is gone, it takes another look to find out which one is next. By then Universalis should know about this, too.
            var isOver = new[] { quote?.Near, quote?.Far }.Any(listing => listing?.World == here && !(seen?.Price <= listing.Price));
            this.known[place] = (new Quote(Newer(quote?.Here), Newer(quote?.Near), Newer(quote?.Far)), isOver ? Math.Min(until, clock() + Soon) : until);

            // For somebody on another world it is not known how far away this one is.
            Listing? Newer(Listing? listing) => listing?.World == here || (place.World == here && seen != null && !(listing?.Price <= seen.Price)) ? seen : listing;
        }

        this.Version++;
    }

    /// <summary>Sends the next question and takes in the answer to the last one. Call it all the time.</summary>
    public void Update()
    {
        var here = this.Here();
        if (this.asking is { Answer.IsCompleted: true } done)
            this.TakeIn(done.World, done.Items, done.Answer, clock() - done.Since);
        if (this.asking != null || this.wanted.Count == 0 || clock() < this.nextQuestion)
            return;
        var items = this.wanted.Order().Take(Most).ToList();
        this.wanted.ExceptWith(items);
        this.nextQuestion = clock() + Pause;
        this.asking = (here, items, Task.Run(async () => await ask(here, items).ConfigureAwait(false) is { } answer ? Read(answer, here) : null), clock());
    }

    /// <summary>Reads an answer in the form of Universalis.</summary>
    /// <param name="answer">Of its aggregated prices, for a world.</param>
    internal static Dictionary<uint, Quote> Read(string answer, uint here)
    {
        var found = new Dictionary<uint, Quote>();
        foreach (var result in JsonSerializer.Deserialize<Answer>(answer, Form)?.Results ?? [])
        {
            var seen = (result.WorldUploadTimes ?? []).GroupBy(time => time.WorldId).ToDictionary(times => times.Key, times => times.Max(time => time.Timestamp));
            var lowest = new[] { result.Nq?.MinListing, result.Hq?.MinListing }.OfType<Places>().ToList(); // both look the same
            found[result.ItemId] = new Quote(Cheapest(places => places.World), Cheapest(places => places.Dc), Cheapest(places => places.Region));

            Listing? Cheapest(Func<Places, Entry?> where)
            {
                if (lowest.Select(where).OfType<Entry>().Where(entry => entry.Price > 0).MinBy(entry => entry.Price) is not { } entry)
                    return null;
                var world = entry.WorldId ?? here; // it does not say so for the world that was asked about
                return new Listing(entry.Price + (entry.Price / 20), world, seen.TryGetValue(world, out var time) ? DateTimeOffset.FromUnixTimeMilliseconds(time).UtcDateTime : null);
            }
        }

        return found;
    }

    // What was wanted on another world is of no use on this one.
    private uint Here()
    {
        var here = isOn() ? world() : 0;
        if (here != this.lastWorld)
            this.wanted.Clear();
        return this.lastWorld = here;
    }

    private void TakeIn(uint on, List<uint> items, Task<Dictionary<uint, Quote>?> answer, long took)
    {
        this.asking = null;
        this.Version++;
        if (answer is { IsCompletedSuccessfully: true, Result: { } quotes })
        {
            foreach (var item in items)
                this.known[(on, item)] = (quotes.GetValueOrDefault(item), clock() + Fresh);
            this.wait = FirstWait;
            log($"Universalis knows the prices of {quotes.Count} of {items.Count} items on world {on}. It took {took} ms");
            return;
        }

        // Whatever is wrong there, more questions would not help. Pages that are still open ask again later.
        this.silentUntil = clock() + this.wait;
        log($"No prices from Universalis{(answer.Exception?.InnerException is { } problem ? $": {problem.Message}" : string.Empty)}. The next question is in {this.wait / 1000} s");
        this.wait = Math.Min(2 * this.wait, LongestWait);
        this.wanted.Clear();
    }

    // The parts of the answer that matter.
    private sealed record Answer(List<Result>? Results);

    private sealed record Result(uint ItemId, Quality? Nq, Quality? Hq, List<Upload>? WorldUploadTimes);

    private sealed record Quality(Places? MinListing);

    private sealed record Places(Entry? World, Entry? Dc, Entry? Region);

    private sealed record Entry(uint Price, uint? WorldId);

    private sealed record Upload(uint WorldId, long Timestamp);
}
