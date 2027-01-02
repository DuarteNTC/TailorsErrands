using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Lumina;
using Lumina.Data;
using Lumina.Data.Files;
using Lumina.Data.Parsing.Layer;
using Lumina.Excel.Sheets;
using TailorsErrands.Looks;
using TailorsErrands.Ways;

/// <summary>How to get things: the order of the ways, some pieces I know about, and that there is something to say about all others.</summary>
internal static class WayChecks
{
    /// <returns>For the checks that need it too, because it takes a moment to make.</returns>
    public static WayFinder Run(GameData game, ItemTags tags, Action<string, object?, object?> check)
    {
        // Somebody who plays in another language gets the same ways.
        var german = Task.Run(() =>
        {
            var other = new GameData(game.DataPath.FullName, new LuminaOptions { DefaultExcelLanguage = Language.German, PanicOnSheetChecksumMismatch = false });
            return (Game: other, Finder: new WayFinder(other));
        });
        var clock = Stopwatch.StartNew();
        var finder = new WayFinder(game);
        Console.WriteLine($"     ways ready in {clock.ElapsedMilliseconds} ms");
        Shortcuts(game, check);
        Sorting(game, finder, check);
        Pieces(game, finder, check);
        Everything(game, finder, tags, check);

        var pieces = game.GetExcelSheet<Item>()!.Where(WayFinder.IsPiece).Select(item => item.RowId).ToList();
        check("pieces that differ in German", string.Join(", ", pieces.Where(piece => !Kinds(finder, piece).SequenceEqual(Kinds(german.Result.Finder, piece))).Take(8)), "");
        check("mistakes in German", Mistakes(german.Result.Game, german.Result.Finder, pieces), "");
        return finder;

        static IEnumerable<WayKind> Kinds(WayFinder finder, uint piece) => finder.Of(piece).Select(way => way.Kind).Order();
    }

    // Two things are read in a way of their own, because Lumina's takes so long that the game stutters. Both have to find the same.
    private static void Shortcuts(GameData game, Action<string, object?, object?> check)
    {
        var people = game.GetExcelSheet<ENpcBase>()!;
        check("what people have to offer", string.Join(", ", people.Where(person => Enumerable.Range(0, People.Offers).Any(i => People.OfferOf(person, i) != person.ENpcData[i].RowId)).Select(person => person.RowId).Take(8)), "");
        check("the most a person can offer", People.Offers, people.First().ENpcData.Count);

        // Two towns, a housing area, the Gold Saucer, a place in the open world and one of the newest zones.
        string[] zones = ["ffxiv/sea_s1/twn/s1t2", "ffxiv/wil_w1/twn/w1t2", "ffxiv/est_e1/hou/e1h1", "ffxiv/wil_w1/evt/w1ea", "ffxiv/fst_f1/fld/f1f1", "ex5/01_xkt_x6/twn/x6t1"];
        var (all, wrong) = (0, new List<string>());
        foreach (var path in zones.SelectMany(zone => (string[])[$"bg/{zone}/level/planevent.lgb", $"bg/{zone}/level/planlive.lgb", $"bg/{zone}/level/planner.lgb"]).Where(game.FileExists))
        {
            var theirs = game.GetFile<LgbFile>(path)!.Layers.SelectMany(layer => layer.InstanceObjects.Where(thing => thing.AssetType == LayerEntryType.EventNPC)
                .Select(thing => (((LayerCommon.ENPCInstanceObject)thing.Object).ParentData.ParentData.BaseId, thing.Transform.Translation.X, thing.Transform.Translation.Z, (uint)layer.FestivalID))).ToList();
            all += theirs.Count;
            if (!People.PeopleIn(game.GetFile(path)!.Data).SequenceEqual(theirs))
                wrong.Add(path);
        }

        check("people in the files of the zones", string.Join(", ", wrong), "");
        check("there are many of them", all > 1000, true);
        check("a file that ends too soon", People.PeopleIn(game.GetFile($"bg/{zones[0]}/level/planevent.lgb")!.Data[..5000]).Count, 0);
        check("no file at all", People.PeopleIn([]).Count, 0);
    }

    private static void Sorting(GameData game, WayFinder finder, Action<string, object?, object?> check)
    {
        const uint Unclear = 40033; // nobody knows where that is from
        uint QuestOf(string name) => game.GetExcelSheet<Quest>()!.First(quest => quest.Name.ToString() == name).RowId;
        uint done = QuestOf("A Bold Decision"), last = QuestOf("The Sweetest Thing"), first = QuestOf("An Ideal Marriage"); // one after the other
        Need did = new(NeedKind.Quest, done, "Needs a quest"), todo = new(NeedKind.Quest, last, "Needs another quest"), untold = new(NeedKind.Achievement, 3, "Needs an achievement");
        var who = new PretendCharacter { Did = need => need.Kind switch { NeedKind.Quest => need.Id != last && need.Id != first, NeedKind.Achievement => null, _ => false } };

        static Need Event(uint id) => new(NeedKind.Event, id, $"Only during event {id}", "", true);
        static Way Of(WayKind kind, string name, params Need[] needs) => new(kind, 1, name, name) { Needs = needs };
        IReadOnlyList<Option> Sort(params Way[] ways) => new Judge(finder, who).Sort(1, ways);
        string InOrder(params Way[] ways) => string.Join(", ", Sort(ways).Select(option => $"{option.Way.Title}{(option.Others.Count > 0 ? $" +{option.Others.Count}" : "")} {option.Reach}"));

        var (vendor, craft, dungeon) = (Of(WayKind.Vendor, "vendor", todo), Of(WayKind.Craft, "craft"), Of(WayKind.Duty, "dungeon", did, untold));
        Way fair = Of(WayKind.Event, "fair", Event(2)), store = Of(WayKind.OnlineStore, "store"), odd = Of(WayKind.Vendor, "odd") with { Prices = [new Price(Unclear, 1)] };
        check("the easiest comes first", InOrder(vendor, dungeon, craft), "craft Open, vendor Locked, dungeon Open");
        check("and what leads nowhere comes last", InOrder(fair, odd, store, vendor), "vendor Locked, store Open, odd Open, fair Closed");
        check("the same with another quest is one way", InOrder(vendor, Of(WayKind.Vendor, "vendor", did), Of(WayKind.Vendor, "vendor", todo, did)), "vendor +2 Open");
        check("the same for another price is not", InOrder(craft, craft with { Prices = [new Price(5, 1)] }), "craft Open, craft Open");
        check("less trouble first", InOrder(craft with { Trouble = 90 }, Of(WayKind.Craft, "easy") with { Trouble = 2 }), "easy Open, craft Open");

        var dear = Of(WayKind.Vendor, "dear") with { Prices = [new Price(Price.Gil, 50_000)] };
        check("with little money", InOrder(dear, craft), "craft Open, dear Open");
        who.Bags[Price.Gil] = 1_000_000;
        check("with much money", InOrder(craft, dear), "dear Open, craft Open");
        who.Bags.Clear();

        Way old = Of(WayKind.Duty, "old") with { Challenge = Challenge.Extreme, Level = 50, Unrestricted = true }, recent = old with { Title = "recent", Level = 100 }, easy = Of(WayKind.Duty, "easy") with { Challenge = Challenge.Dungeon, Level = 100 };
        check("a duty far below the level", InOrder(recent, easy, old), "old Open, easy Open, recent Open");
        who.Level = 50;
        check("the same duties at that level", InOrder(recent, easy, old), "old Open, easy Open, recent Open");
        check("a rare drop", InOrder(old with { Title = "rare", Chance = 2 }, old), "old Open, rare Open");
        who.Level = 100;

        static Way Fair(uint id, Need state) => new(WayKind.Event, 1, $"fair {id}", "") { Needs = [Event(id), state] };
        check("only the last time of an event", InOrder(Fair(7, did), Fair(9, did), Fair(8, did)), "fair 9 Closed");
        who.Did = need => need.Kind != NeedKind.Event || need.Id == 8;
        check("the event that is on", InOrder(Fair(7, did), Fair(9, did), Fair(8, did)), "fair 8 Open");
        who.Did = need => need.Kind switch { NeedKind.Quest => need.Id != last && need.Id != first, NeedKind.Achievement => null, _ => false };

        const uint Coffer = 33046;
        Way In(params Way[] inner) => Of(WayKind.Duty, "coffer") with { Container = Coffer, Inner = inner };
        check("one way to the coffer is enough", InOrder(In(vendor, craft)), "coffer Open");
        check("a coffer behind a quest", InOrder(In(vendor)), "coffer Locked");
        check("a coffer nobody can get now", InOrder(In(fair)), "coffer Closed");
        check("a coffer that has to be unlocked itself", InOrder(In(craft) with { Needs = [todo] }), "coffer Locked");
        check("a coffer only for real money", InOrder(In(store), vendor), "vendor Locked, coffer Open");
        who.Bags[Coffer] = 1;
        check("the same for somebody who has it", InOrder(craft, In(fair)), "coffer Open, craft Open");
        who.Bags.Clear();

        var book = new WayBook(() => finder, who, new PretendMarket());
        check("nothing before it is read", $"{book.Of(1).Count} {book.Judge == null} {book.Failed}", "0 True False");
        Wait(book);
        check("in a few words", string.Join(" / ", new[] { craft, In(craft), vendor, In(vendor) with { Container = Coffer + 1 } }.Select(way => book.InShort(Sort(way)[0]))), "craft / coffer: craft / vendor (locked) / coffer: vendor (locked)");
        var judge = book.Judge!;
        check("what closes it", $"{judge.ClosedBy(Fair(2, todo))} / {judge.ClosedBy(In(fair))} / {judge.ClosedBy(vendor)}", "Only during event 2 / Only during event 2 / ");
        check("quests on the way", $"{judge.QuestsFor(todo)} / {judge.QuestsFor(did)} / {judge.QuestsFor(untold)}", "QuestLine { Left = 2, Quest = 70299, Next = An Ideal Marriage, Place = Curious Courier, Unnamed Island (12.5, 28.8) } /  / ");

        const uint ForGil = 13775;
        judge.Of(ForGil);
        check("nothing has changed", $"{judge.IsCurrent()} {book.Judge == judge}", "True True");
        who.Bags[1] = 5;
        check("other money", judge.IsCurrent(), false);
        judge = new Judge(finder, who);
        judge.Of(ForGil);
        who.Did = _ => false;
        check("other things done", judge.IsCurrent(), false);

        var failing = new WayBook(() => throw new IOException(), who, new PretendMarket());
        Wait(failing);
        check("nothing when that is not possible", $"{failing.Of(1).Count} {failing.Judge == null} {failing.Failed}", "0 True True");
    }

    private static void Wait(WayBook book)
    {
        book.Load();
        for (var i = 0; i < 1000 && book.Finder == null && !book.Failed; i++)
            System.Threading.Thread.Sleep(5);
    }

    // For somebody who did everything outside of events, and has enough gil but nothing else.
    private static void Pieces(GameData game, WayFinder finder, Action<string, object?, object?> check)
    {
        var items = game.GetExcelSheet<Item>()!;
        var book = new WayBook(() => finder, new PretendCharacter { Bags = { [Price.Gil] = 1_200_000 } }, new PretendMarket());
        Wait(book);

        string Best(uint item) => book.Of(item) is [var best, ..] ? $"{book.InShort(best)}{(best.Way.Places.Count > 0 ? $" @ {best.Way.Places[0]}" : "")}" : finder.IsGone(item) ? "gone" : "unknown";
        foreach (var (id, expected) in new (uint, string)[]
        {
            (13775, "1,980 gil, Western Thanalan @ Goberin, Western Thanalan (12.2, 15.1)"),
            (43288, "28,259 gil, Tuliyollal @ Br'uk Ogaw, Tuliyollal (12.7, 12.6)"),
            (32649, "1,000 gil, Limsa Lominsa Upper Decks @ Calamity Salvager, Limsa Lominsa Upper Decks (11.4, 14.4)"),
            (33953, "Free from Varsarudh, Old Sharlayan @ Varsarudh, Old Sharlayan (11.8, 9.9)"),
            (1618, "1,060 Serpent Seals @ Serpent Quartermaster, New Gridania (9.9, 11.0)"),
            (11784, "70 Centurio Seals, Foundation @ Yolaine, Foundation (13.1, 11.8)"),
            (15694, "75 Purple Crafters' Scrips, Limsa Lominsa Lower Decks @ Scrip Exchange, Limsa Lominsa Lower Decks (6.1, 12.0)"),
            (20507, "100,000 MGP, The Gold Saucer @ Gold Saucer Attendant, The Gold Saucer (5.1, 6.7)"),
            (22361, "6 Ananta Dreamstaves, The Fringes @ Madhura, The Fringes (21.0, 26.3)"),
            (40108, "600 Allagan Tomestones of Poetics, Old Sharlayan @ Agora Merchant, Old Sharlayan (11.6, 11.3)"),
            (41579, "3,000 Seafarer's Cowries, Unnamed Island @ Horrendous Hoarder, Unnamed Island (12.7, 28.4)"),
            (26461, "Market board"),
            (22762, "The Swallow's Compass, level 70"),
            (8688, "Ceremony of Eternal Bonding @ Claribel, East Shroud (17.6, 18.3)"), // and not only a swap of the two kinds of it
            (30767, "Quest: For Want of a Memory"),
            (46592, "Historia Gloves of Aiming + Evercharged Twine, Solution Nine @ Theone, Solution Nine (8.5, 13.6)"),
            (12985, "FATE: We Fought a Dzu"),
            (21990, "The next step of Galatyn +2"),
            (52413, "Online store, for real money"),
            (16048, "Online store, for real money"), // rather than a trade for something nobody knows how to get

            // Inside of something
            (33069, "In Boltfiend's Costume Coffer: 3,000 Skybuilders' Scrips, The Firmament"),
            (45048, "In Figmental Weapon Coffer: Market board"),

            // Only during an event, so other ways are better if there are any
            (33712, "Event: Moogle Treasure Trove @ Itinerant Moogle, Limsa Lominsa Lower Decks (9.4, 11.7)"),
            (13162, "Pharos Sirius (Hard), level 60"),

            // What is traded for them
            (30227, "Memoria Misera (Extreme), level 80"), (38533, "The Sil'dihn Subterrane, level 90"), (46735, "AAC Cruiserweight M4 (Savage), level 100"), (23165, "The Palace of the Dead"),
        })
            check($"{id} {items.GetRow(id).Name}", Best(id), expected);

        Way The(uint item, WayKind kind) => finder.Of(item).First(way => way.Kind == kind);
        var recipe = The(26461, WayKind.Craft);
        check("a recipe", $"{recipe.Title}. {string.Join(", ", recipe.Prices.Take(2).Select(finder.InWords))} and {recipe.Prices.Count - 2} more. {string.Join(", ", recipe.Needs.Select(need => need.Missing))}",
            "Craft it: Weaver, level 80, 2 stars. 2 Bolts of Ethereal Silk, 2 Circles of Chalicotherium Leather and 4 more. Needs Weaver level 80, Needs Master Weaver VII");
        check("the page in the store", $"{The(16048, WayKind.OnlineStore).Link} {The(52413, WayKind.OnlineStore).Link}", "https://store.finalfantasyxiv.com/ffxivstore/en-us/product/572 https://store.finalfantasyxiv.com/ffxivstore/en-us");
        check("quests that open a shop", string.Join(", ", The(33953, WayKind.Vendor).Needs.Select(need => need.Missing)), "Needs the quest A Bold Decision");
        check("a quest of an event that is over", string.Join(", ", The(35866, WayKind.Vendor).Needs.Select(need => $"{need.Missing} {need.Final}")), "Only if you did the quest A Feast to Remember back then. Event: All Saints' Wake (2021) True");
        check("a quest of an event for its own shop", string.Join(", ", The(50310, WayKind.Event).Needs.Select(need => $"{need.Missing} {need.Final}")), "Only during the event Hatching Tide (2026) True, Needs the quest Of Weeds and Whimsy False");
        check("words of the game", $"{finder.About(28723)} / {finder.About(26461)}", "A note of promise received for the delivery of facet equipment. / ");
        check("money", string.Join(" ", new uint[] { 1, 28, 26461, 38533 }.Select(finder.IsCurrency)), "True True False False");
        check("nobody can get it", $"{Best(100)} {Best(40033)}", "gone unknown");
        check("looks the same", string.Join(", ", finder.LikeIt(26461).Select(item => items.GetRow(item).Name)), "Augmented Facet Gaskins of Striking");
    }

    private static void Everything(GameData game, WayFinder finder, ItemTags tags, Action<string, object?, object?> check)
    {
        var items = game.GetExcelSheet<Item>()!;
        var clock = Stopwatch.StartNew();
        var pieces = items.Where(WayFinder.IsPiece).Select(item => item.RowId).ToList();
        var without = pieces.Where(piece => finder.Of(piece).Count == 0).ToList();
        var gone = without.Count(finder.IsGone);
        Console.WriteLine($"     {pieces.Count} pieces described in {clock.ElapsedMilliseconds} ms. Nobody can get {gone} of them any more, and for {without.Count - gone} no way is known");
        Console.WriteLine($"     {string.Join(", ", pieces.SelectMany(piece => finder.Of(piece).Select(way => way.Kind).Distinct()).CountBy(kind => kind).OrderByDescending(kind => kind.Value).Select(kind => $"{kind.Key} {kind.Value}"))}");
        check("no way is known for less than one piece in ten", (without.Count - gone) * 10 < pieces.Count, true);
        check("mistakes", Mistakes(game, finder, pieces), "");

        // The other parts of the plugin know some things too.
        check("pieces from the store without its page", string.Join(", ", pieces.Where(piece => tags.Of(PieceKind.Gear, piece).OnlineStore && !finder.Of(piece).Any(way => way.Kind == WayKind.OnlineStore)).Take(8)), "");
        var unlocks = game.GetExcelSheet<Glasses>()!.Select(row => tags.UnlockItem(PieceKind.Facewear, row.RowId)).Concat(game.GetExcelSheet<Ornament>()!.Select(row => tags.UnlockItem(PieceKind.FashionAccessory, row.RowId))).Where(item => item != 0).Distinct().ToList();
        check($"items that unlock something and are no piece, of {unlocks.Count}", string.Join(", ", unlocks.Except(pieces).Take(8)), "");

        var like = pieces.ToDictionary(piece => piece, piece => finder.LikeIt(piece).ToHashSet());
        check("pieces that look the same from one side only", string.Join(", ", pieces.Where(piece => like[piece].Any(other => other == piece || !like[other].Contains(piece))).Take(8)), "");
        Console.WriteLine($"     {pieces.Count(piece => like[piece].Count > 0)} pieces look like another one, at most {like.Values.Max(others => others.Count)} others");
    }

    /// <summary>What must never be, for any piece. The first few that are wrong.</summary>
    private static string Mistakes(GameData game, WayFinder finder, List<uint> pieces)
    {
        var items = game.GetExcelSheet<Item>()!;
        var duties = game.GetExcelSheet<ContentFinderCondition>()!;
        var recipes = game.GetExcelSheet<Recipe>()!;
        var found = new List<string>();
        foreach (var piece in pieces)
        {
            foreach (var way in finder.Of(piece))
            {
                Look(piece, way);
                foreach (var inner in way.Inner)
                    Look(way.Container, inner);
                if (way.Inner.Any(inner => inner.Inner.Count > 0 || inner.Container != 0) || (way.Container == 0 && way.Inner.Count > 0))
                    Say("something inside of something inside");
            }

            void Look(uint item, Way way)
            {
                if (IsBad(way.Title) || IsBad(way.Short))
                    Say($"words: {way.Title} / {way.Short}");
                if (way.Icon == 0)
                    Say($"no icon: {way.Title}");
                if (way.Notes.FirstOrDefault(IsBad) is { } note)
                    Say($"a note of {way.Title}: {note}");
                if (way.Prices.Any(price => price.Count == 0 || IsBad(finder.InWords(price))))
                    Say($"a price of {way.Title}");
                if (way.Places.FirstOrDefault(place => IsBad(place.Zone) || place.X is not (>= 1 and <= 43) || place.Y is not (>= 1 and <= 43) || (place.Person.Length > 0 && IsBad(place.Person))) is { } place)
                    Say($"a place of {way.Title}: {place}");
                if (way.Needs.FirstOrDefault(need => (need.Missing.Length > 0 && IsBad(need.Missing)) || (need.Met.Length > 0 && IsBad(need.Met)) || (need.Final && need.Missing.Length == 0)) is { } need)
                    Say($"a need of {way.Title}: {need.Missing} / {need.Met}");
                if (way.Duty != 0 && duties.GetRowOrDefault(way.Duty) is not { Name.ByteLength: > 0 })
                    Say($"a duty that is not there: {way.Title}");
                if (way.Recipe != 0 && recipes.GetRowOrDefault(way.Recipe)?.ItemResult.RowId != item)
                    Say($"a recipe for something else: {way.Title}");
                if (way.Link.Length > 0 && !way.Link.StartsWith("https://store.finalfantasyxiv.com/", StringComparison.Ordinal))
                    Say($"a link to {way.Link}");
            }

            void Say(string what) => found.Add($"{piece} {items.GetRow(piece).Name}: {what}");
        }

        return found.Count == 0 ? string.Empty : $"{found.Count}, such as {string.Join("; ", found.Take(6))}";

        // Empty, or with signs that are only meant for the game.
        static bool IsBad(string words) => words.Length == 0 || words != words.Trim() || words.Any(letter => char.IsControl(letter) || letter is '<' or (>= '\uE000' and < '\uF900')) || words.Contains("[p]") || words.Contains("[a]");
    }
}
