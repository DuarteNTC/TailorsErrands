using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Lumina;
using Lumina.Data;
using Lumina.Excel.Sheets;
using TailorsErrands.Looks;
using TailorsErrands.Ways;

/// <summary>How to get things: the order of the ways, some pieces I know about, and that there is something to say about all others.</summary>
internal static class WayChecks
{
    public static void Run(GameData game, ItemTags tags, Action<string, object?, object?> check)
    {
        Sorting(check);

        // Somebody who plays in another language gets the same ways.
        var german = Task.Run(() =>
        {
            var other = new GameData(game.DataPath.FullName, new LuminaOptions { DefaultExcelLanguage = Language.German, PanicOnSheetChecksumMismatch = false });
            return (Game: other, Finder: new WayFinder(other));
        });
        var clock = Stopwatch.StartNew();
        var finder = new WayFinder(game);
        Console.WriteLine($"     ways ready in {clock.ElapsedMilliseconds} ms");
        Pieces(game, finder, check);
        Everything(game, finder, tags, check);

        var pieces = game.GetExcelSheet<Item>()!.Where(WayFinder.IsPiece).Select(item => item.RowId).ToList();
        check("pieces that differ in German", string.Join(", ", pieces.Where(piece => !Kinds(finder, piece).SequenceEqual(Kinds(german.Result.Finder, piece))).Take(8)), "");
        check("mistakes in German", Mistakes(german.Result.Game, german.Result.Finder, pieces), "");

        static IEnumerable<WayKind> Kinds(WayFinder finder, uint piece) => finder.Of(piece).Select(way => way.Kind).Order();
    }

    private static void Sorting(Action<string, object?, object?> check)
    {
        static Need Quest(uint id) => new(NeedKind.Quest, id, $"Needs quest {id}");
        static Need Event(uint id) => new(NeedKind.Event, id, $"Only during event {id}", "", true);
        static Way Of(WayKind kind, string name, params Need[] needs) => new(kind, 1, name, name) { Needs = needs };
        static bool? Has(Need need) => need.Id switch { 1 => true, 2 => false, _ => null }; // done, not done, unknown
        static bool IsClear(Way way) => way.Prices.All(price => price.Item != 99); // nobody knows where that is from
        static string InOrder(params Way[] ways) => string.Join(", ", WayBook.Sort(ways, Has, IsClear).Select(option => $"{option.Way.Title}{(option.Others.Count > 0 ? $" +{option.Others.Count}" : "")} {option.Reach}"));

        var (vendor, craft, dungeon) = (Of(WayKind.Vendor, "vendor", Quest(2)), Of(WayKind.Craft, "craft"), Of(WayKind.Duty, "dungeon", Quest(1), Quest(3)));
        check("what can be done now comes first", InOrder(vendor, Of(WayKind.Event, "fair", Event(2)), dungeon, craft), "craft Open, dungeon Open, vendor Locked, fair Closed");
        check("the same with another quest is one way", InOrder(vendor, Of(WayKind.Vendor, "vendor", Quest(1)), Of(WayKind.Vendor, "vendor", Quest(2), Quest(1))), "vendor +2 Open");
        check("the same for another price is not", InOrder(craft, craft with { Prices = [new Price(5, 1)] }), "craft Open, craft Open");
        check("less trouble first", InOrder(craft with { Trouble = 9 }, Of(WayKind.Craft, "easy") with { Trouble = 2 }), "easy Open, craft Open");

        check("what asks for something unknown comes last", InOrder(Of(WayKind.Vendor, "odd") with { Prices = [new Price(99, 1)] }, vendor, craft), "craft Open, odd Open, vendor Locked");

        static Way Fair(uint id, uint state) => new(WayKind.Event, 1, $"fair {id}", "") { Needs = [Event(id), Quest(state)] };
        check("only the last time of an event", string.Join(", ", WayBook.Sort([Fair(7, 1), Fair(9, 1), Fair(8, 1)], _ => false, IsClear).Select(option => $"{option.Way.Title} {option.Reach}")), "fair 9 Closed");
        check("the event that is on", string.Join(", ", WayBook.Sort([Fair(7, 1), Fair(9, 1), Fair(8, 1)], need => need.Id is 1 or 8, IsClear).Select(option => $"{option.Way.Title} {option.Reach}")), "fair 8 Open");

        Way In(params Way[] inner) => Of(WayKind.Duty, "coffer") with { Container = 5, Inner = inner };
        check("one way to the coffer is enough", InOrder(In(vendor, craft)), "coffer Open");
        check("a coffer behind a quest", InOrder(In(vendor)), "coffer Locked");
        check("a coffer nobody can get now", InOrder(In(Of(WayKind.Event, "fair", Event(2)))), "coffer Closed");
        check("a coffer that has to be unlocked itself", InOrder(In(craft) with { Needs = [Quest(2)] }), "coffer Locked");

        var book = new WayBook(() => throw new IOException(), Has);
        check("in a few words", string.Join(" / ", WayBook.Sort([vendor, In(vendor, craft), In(vendor) with { Title = "box" }, craft], Has, IsClear).Select(book.InShort)), "craft / coffer: craft / vendor (locked) / coffer: vendor (locked)");
        check("what closes it", $"{book.ClosedBy(Fair(2, 2))} / {book.ClosedBy(In(Of(WayKind.Event, "fair", Event(2))))} / {book.ClosedBy(vendor)}", "Only during event 2 / Only during event 2 / ");
        check("nothing before it is read", $"{book.Of(1).Count} {book.Failed}", "0 False");
        book.Load();
        for (var i = 0; i < 500 && !book.Failed; i++)
            System.Threading.Thread.Sleep(10);
        check("nothing when that is not possible", $"{book.Of(1).Count} {book.Failed}", "0 True");
    }

    // For somebody who did everything, outside of events.
    private static void Pieces(GameData game, WayFinder finder, Action<string, object?, object?> check)
    {
        var items = game.GetExcelSheet<Item>()!;
        var book = new WayBook(() => finder, need => need.Kind is not (NeedKind.Event or NeedKind.Series or NeedKind.QuestOpen));
        book.Load();
        while (book.Finder == null)
            System.Threading.Thread.Sleep(1);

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
