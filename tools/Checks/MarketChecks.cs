using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Lumina;
using Lumina.Excel.Sheets;
using TailorsErrands.Market;
using TailorsErrands.Ways;

/// <summary>Prices on the market board: what an answer says, when to ask, and which one to buy. Nothing here really asks anybody.</summary>
internal static class MarketChecks
{
    private const uint Gilgamesh = 63, Midgardsormr = 65, Halicarnassus = 406, Adamantoise = 73;

    // A real answer of Universalis for somebody on Gilgamesh, without the parts nobody reads. The last two items are made up: one that is only sold far away, and one nobody sells.
    private const string Sample = """
        {"results":[{"itemId":9293,"nq":{"minListing":{"world":{"price":1300},"dc":{"price":299,"worldId":65},"region":{"price":100,"worldId":95}},"recentPurchase":{"world":{"price":1298,"timestamp":1798713826000}},
        "averageSalePrice":{"world":{"price":1060547.2857142857}},"dailySaleVelocity":{"world":{"quantity":3.7517883850485942}}},"hq":{"minListing":{},"recentPurchase":{},"averageSalePrice":{},"dailySaleVelocity":{}},
        "worldUploadTimes":[{"worldId":63,"timestamp":1798718612581},{"worldId":65,"timestamp":1798713005641},{"worldId":95,"timestamp":1798727210827}]},
        {"itemId":5333,"nq":{"minListing":{"dc":{"price":7,"worldId":73},"region":{"price":7,"worldId":34}}},"hq":{"minListing":{"world":{"price":40},"dc":{"price":2,"worldId":63},"region":{"price":1,"worldId":64}}},"worldUploadTimes":[]},
        {"itemId":7,"nq":{"minListing":{"region":{"price":999999999,"worldId":34}}},"hq":{"minListing":{}},"worldUploadTimes":[{"worldId":34,"timestamp":1798701052984}]},
        {"itemId":8,"nq":{"minListing":{}},"hq":{"minListing":{}},"worldUploadTimes":null}],"failedItems":[1]}
        """;

    public static void Run(GameData game, WayFinder finder, Action<string, object?, object?> check)
    {
        Answers(check);
        Questions(check);
        Lessons(check);
        Choices(check);
        Ways(game, finder, check);
    }

    private static void Answers(Action<string, object?, object?> check)
    {
        var quotes = MarketPrices.Read(Sample, Gilgamesh);
        string Of(uint item) => quotes.GetValueOrDefault(item) is { } quote ? string.Join(" / ", new[] { quote.Here, quote.Near, quote.Far }.Select(listing => listing == null ? "-" : $"{listing.Price} on {listing.World} {listing.Seen:HH:mm}".Trim())) : "unknown";
        check("three places", Of(9293), "1365 on 63 12:03 / 313 on 65 10:30 / 105 on 95 14:26");
        check("the better of the two qualities", Of(5333), "42 on 63 / 2 on 63 / 1 on 64");
        check("only far away", Of(7), "- / - / 1049999998 on 34 07:10");
        check("nobody sells it", Of(8), "- / - / -");
        check("an item it does not know", Of(1), "unknown");
        check("an empty answer", MarketPrices.Read("{}", Gilgamesh).Count, 0);
    }

    // What is asked, and when. A question takes until the check says so.
    private static void Questions(Action<string, object?, object?> check)
    {
        long now = 5_000_000;
        var world = Gilgamesh;
        var isOn = true;
        var asked = new ConcurrentQueue<string>(); // since the last look at it
        var answer = new TaskCompletionSource<string?>();
        var isOpen = false; // a question was asked and has no answer yet
        var prices = new MarketPrices((on, items) =>
        {
            asked.Enqueue($"{on}: {(items.Count > 5 ? items.Count : string.Join(",", items))}");
            return answer.Task;
        }, () => world, () => isOn, () => now, _ => { });

        check("nothing to ask", $"{Pass(100)} {prices.State}", " Ready");
        check("not known yet", prices.Find(9293), null);
        prices.Find(5333);
        prices.Find(9293);
        check("one question for all", $"{Pass(100)} {prices.State}", "63: 5333,9293 Asking");
        prices.Find(9293);
        prices.Find(7);
        check("no second one before the answer", Pass(5_000), "");
        var version = prices.Version;
        Reply(Sample);
        check("the answer is there", $"{prices.Find(9293)?.Near?.Price} {prices.Version > version}", "313 True");
        check("what came up since then", Pass(100), "63: 7");
        Reply(Sample);
        prices.Find(9293);
        prices.Find(7);
        check("not again", $"{Pass(29 * 60_000)} {prices.State}", " Ready");
        check("still good half an hour later", $"{Pass(60_000)}{prices.Find(9293)?.Near?.Price}", "313");
        check("but it is asked about again", $"{Pass(100)} {prices.Find(9293)?.Near?.Price}", "63: 9293 313");
        Reply("""{"results":[],"failedItems":[9293]}""");
        check("an item it does not know any more", $"{prices.Find(9293)} {Pass(1_000)}", " ");

        for (var item = 1u; item <= 250; item++)
            prices.Find(1000 + item);
        var (first, tooSoon) = (Pass(1_100), Pass(100));
        Reply("{}");
        check("many items", $"{first} / {tooSoon} / {Pass(1_100)}", "63: 100 /  / 63: 100");
        Reply("{}");
        check("the last of them", Pass(1_100), "63: 50");
        Reply("{}");

        // No answer: it waits longer every time, and does not collect questions in the meantime.
        var waits = new List<string>();
        foreach (var _ in Enumerable.Range(0, 7))
        {
            prices.Find(20);
            Pass(1_100);
            Fail();
            var state = prices.State;
            var seconds = 0;
            for (; prices.State == MarketState.Silent; now += 1_000, seconds++)
                prices.Find(20);
            waits.Add($"{state} {seconds}");
        }

        check("no answer", string.Join(", ", waits), "Silent 60, Silent 120, Silent 240, Silent 480, Silent 960, Silent 960, Silent 960");
        prices.Find(9293);
        Pass(1_100);
        Reply(Sample);
        prices.Find(20);
        Pass(1_100);
        Reply("not what it should be");
        now += 59_000;
        var before = prices.State;
        now += 1_000;
        check("after an answer it starts over", $"{before} {prices.State}", "Silent Ready");

        world = Halicarnassus;
        check("another world has its own prices", $"{prices.Find(9293)} {Pass(1_100)}", " 406: 9293");
        world = Gilgamesh;
        Reply(Sample);
        check("an answer that comes after the trip", $"{prices.Find(9293)?.Here?.World}", "63");
        world = 0;
        check("nobody is logged in", $"{prices.Find(9293)} {prices.State} {Pass(1_100)}", " Off ");
        world = Gilgamesh;
        prices.Find(30);
        isOn = false;
        check("switched off", $"{prices.Find(9293)} {prices.State} {Pass(1_100)}", " Off ");
        isOn = true;
        check("switched on again", $"{prices.Find(9293)?.Near?.Price} {prices.State} {Pass(1_100)}", "313 Ready ");

        string Pass(long time)
        {
            now += time;
            prices.Update();

            // A question is asked in the background. On a busy computer that takes a while to begin.
            if (isOpen)
                Task.Delay(20).Wait();
            else if (prices.State == MarketState.Asking)
                SpinWait.SpinUntil(() => !asked.IsEmpty, 10_000);
            isOpen |= !asked.IsEmpty;
            var news = string.Join(" + ", asked);
            asked.Clear();
            return news;
        }

        void Reply(string text) => End(open => open.SetResult(text));

        void Fail() => End(open => open.SetException(new HttpRequestException("no connection")));

        void End(Action<TaskCompletionSource<string?>> how)
        {
            var (last, open) = (prices.Version, answer);
            (answer, isOpen) = (new TaskCompletionSource<string?>(), false); // the next question may come at once
            how(open);
            for (var i = 0; i < 1000 && prices.Version == last; i++)
            {
                Task.Delay(1).Wait();
                prices.Update();
            }
        }
    }

    // What the character sees at a market board counts more than what somebody else saw there before.
    private static void Lessons(Action<string, object?, object?> check)
    {
        long now = 5_000_000;
        var world = Gilgamesh;
        var questions = 0;
        var prices = new MarketPrices((_, _) =>
        {
            questions++;
            return Task.FromResult<string?>(Sample);
        }, () => world, () => true, () => now, _ => { });
        string Of(uint item) => prices.Find(item) is { } quote ? string.Join(" / ", new[] { quote.Here, quote.Near, quote.Far }.Select(listing => listing == null ? "-" : $"{listing.Price} on {listing.World}")) : "unknown";

        // What a page that is open does for a while.
        string Wait(long time, uint item)
        {
            var before = questions;
            for (var end = now + time; now < end; now += 1_000)
            {
                prices.Find(item);
                prices.Update();
                for (var i = 0; i < 1000 && prices.State == MarketState.Asking; i++)
                {
                    Task.Delay(1).Wait();
                    prices.Update();
                }
            }

            return $"{questions - before} asked";
        }

        string Learn(uint item, uint price)
        {
            prices.Learn(item, price);
            return Of(item);
        }

        check("what others saw", $"{Wait(1_000, 9293)}: {Of(9293)}", "1 asked: 1365 on 63 / 313 on 65 / 105 on 95");
        var version = prices.Version;
        check("cheaper here than they said", $"{Learn(9293, 900)} {prices.Version > version}", "900 on 63 / 313 on 65 / 105 on 95 True");
        check("cheaper than anywhere near", Learn(9293, 300), "300 on 63 / 300 on 63 / 105 on 95");
        check("no need to ask", Wait(10 * 60_000, 9293), "0 asked");
        check("that one is gone", Learn(9293, 400), "400 on 63 / 400 on 63 / 105 on 95");
        check("so somebody else may be cheaper now", $"{Wait(59_000, 9293)}, {Wait(2_000, 9293)}: {Of(9293)}", "0 asked, 1 asked: 1365 on 63 / 313 on 65 / 105 on 95");
        prices.Learn(9293, 300);
        check("nobody sells it here any more", $"{Learn(9293, 0)}, {Wait(61_000, 9293)}: {Of(9293)}", "- / - / 105 on 95, 1 asked: 1365 on 63 / 313 on 65 / 105 on 95");

        world = Midgardsormr;
        check("on a world nobody asked about", Learn(9293, 250), "250 on 65 / 250 on 65 / 250 on 65");
        world = Gilgamesh;
        check("back home it is the one near", Of(9293), "1365 on 63 / 250 on 65 / 105 on 95");
        world = Halicarnassus;
        prices.Learn(9293, 10);
        world = Gilgamesh;
        check("but nobody knows how far away another one is", Of(9293), "1365 on 63 / 250 on 65 / 105 on 95");
        world = 0;
        version = prices.Version;
        prices.Learn(9293, 1);
        check("nobody is logged in to see something", prices.Version, version);
    }

    private static void Choices(Action<string, object?, object?> check)
    {
        static string Best(uint gil, uint here, uint near, uint far) => new Quote(At(here, 1), At(near, 2), At(far, 3)).BestFor(gil) is { } best ? $"{best.World}" : "none";
        static Listing? At(uint price, uint world) => price == 0 ? null : new Listing(price, world, null);
        const uint Rich = 100_000_000, Some = 1_000_000;
        check("the cheapest is here", Best(Some, 1_000, 1_000, 1_000), "1");
        check("a trip for next to nothing", Best(Some, 5_000, 1_000, 1), "1");
        check("a trip that saves something", $"{Best(Some, 20_000, 5_000, 4_000)} {Best(Rich, 20_000, 5_000, 4_000)}", "2 1");
        check("a trip that saves much", $"{Best(Some, 3_000_000, 1_500_000, 1_499_000)} {Best(Rich, 3_000_000, 1_500_000, 1_499_000)}", "2 2");
        check("nobody sells it here", Best(Some, 0, 5_000_000, 4_960_000), "2");
        check("a longer trip that saves much", Best(Some, 3_000_000, 2_900_000, 300_000), "3");
        check("enough gil only for that one", Best(Some, 1_002_000, 999_000, 998_000), "2");
        check("only far away", Best(Some, 0, 0, 70), "3");
        check("nobody sells it", Best(Some, 0, 0, 0), "none");
    }

    // What it means for the ways to get something.
    private static void Ways(GameData game, WayFinder finder, Action<string, object?, object?> check)
    {
        const uint Gaskins = 26461; // from the market board, a recipe, and another piece looks the same
        var worlds = game.GetExcelSheet<World>()!;
        check("names of worlds", string.Join(" ", new[] { Gilgamesh, Midgardsormr, Halicarnassus, Adamantoise }.Select(world => worlds.GetRow(world).Name)), "Gilgamesh Midgardsormr Halicarnassus Adamantoise");

        var seen = DateTime.UtcNow.AddHours(-3.5);
        Listing here = new(1_365, Gilgamesh, seen), near = new(313, Midgardsormr, seen), dear = new(90_000, Gilgamesh, seen), far = new(10_000, Halicarnassus, null);
        var market = new PretendMarket();
        var who = new PretendCharacter { Bags = { [Price.Gil] = 1_200_000 } };
        string Told(Quote? quote)
        {
            market.Knows = _ => quote;
            var option = new Judge(finder, who, market).Of(Gaskins).First(option => option.Way.Kind == WayKind.MarketBoard);
            return $"{option.Reach} {option.Way.Short} [{string.Join(" | ", option.Way.Notes.Concat(option.Way.Needs.Select(need => need.Missing)))}] {string.Join(", ", option.Way.Prices.Select(finder.InWords))}";
        }

        check("without a price", Told(null), "Open Market board [] ");
        check("where the character is", Told(new Quote(here, near, near)), "Open 1,365 gil, market board [On Gilgamesh, where you are, seen 3 hours ago | 313 gil on Midgardsormr] 1,365 gil");
        check("on another world", Told(new Quote(dear, near, near)), "Open 313 gil, market board of Midgardsormr [On Midgardsormr, seen 3 hours ago | 90,000 gil on Gilgamesh, where you are] 313 gil");
        check("in another data center", Told(new Quote(null, null, far)), "Open 10,000 gil, market board of Halicarnassus [On Halicarnassus, in another data center | Nobody sells one where you are] 10,000 gil");
        check("nobody sells it", Told(new Quote(null, null, null)), "Locked Market board, once somebody sells one [Nobody in your region sells one right now] ");
        market.Knows = _ => new Quote(here, near, near);
        check("something that comes in stacks", new Judge(finder, who, market).Of(5333).First(option => option.Way.Kind == WayKind.MarketBoard).Way.Notes[^1], "The price is for one, but stacks are only sold whole");

        // A piece in a coffer that is for sale. The piece itself is not.
        const uint Weapon = 45048;
        var coffer = finder.Of(Weapon).First(way => way.Container != 0).Container;
        market.Knows = item => item == coffer ? new Quote(here, near, near) : null;
        market.Asked.Clear();
        var sold = new Judge(finder, who, market);
        check("something inside of a coffer", $"{sold.Of(Weapon)[0].Way.Short}: {sold.Inside(sold.Of(Weapon)[0].Way)[0].Way.Short}", "In Figmental Weapon Coffer: 1,365 gil, market board");
        check("what was asked for it", string.Join(" ", market.Asked), $"{coffer}");

        // Which way is the easiest depends on the price.
        string First(uint gil, uint price)
        {
            who.Bags[Price.Gil] = gil;
            market.Knows = _ => new Quote(here with { Price = price }, null, null);
            return new Judge(finder, who, market).Of(Gaskins)[0].Way.Kind.ToString();
        }

        check("the easiest way", $"{First(1_200_000, 20_000)} {First(1_200_000, 1_100_000)} {First(100_000_000, 1_100_000)} {First(1_200_000, 999_999_999)}", "MarketBoard Craft MarketBoard Craft");

        var judge = new Judge(finder, who, market);
        judge.Of(Gaskins);
        var same = judge.IsCurrent();
        market.Knows = _ => new Quote(here with { Price = 7 }, null, null);
        check("a new price", $"{same} {judge.IsCurrent()}", "True False");
        var book = new WayBook(() => finder, who, market);
        book.Load();
        while (book.Finder == null)
            Task.Delay(1).Wait();
        var before = book.Of(Gaskins)[0].Way.Short;
        market.Knows = _ => new Quote(here with { Price = 8 }, null, null);
        var between = book.Of(Gaskins)[0].Way.Short;
        market.Version++;
        check("a page that is open gets it at once", $"{before} / {between} / {book.Of(Gaskins)[0].Way.Short}", "7 gil, market board / 7 gil, market board / 8 gil, market board");
        check("how long ago", string.Join(", ", new[] { 0, 1.5, 5, 59.6, 61, 119, 125, 1500, 3000, 100_000 }.Select(minutes => Words.Ago(DateTime.UtcNow.AddMinutes(-minutes)))),
            "just now, just now, 5 minutes ago, 60 minutes ago, an hour ago, an hour ago, 2 hours ago, yesterday, 2 days ago, 69 days ago");
    }
}
