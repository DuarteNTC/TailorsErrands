using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Lumina;
using Lumina.Excel.Sheets;
using TailorsErrands.Errands;
using TailorsErrands.Looks;
using TailorsErrands.Owned;
using TailorsErrands.Plates;
using TailorsErrands.Ways;

/// <summary>The errands for a whole look: some looks I know about, and what must be true for any look and anybody.</summary>
internal sealed class ErrandChecks(GameData game, ItemTags tags, WayFinder finder, Action<string, object?, object?> check)
{
    private readonly Lumina.Excel.ExcelSheet<Item> items = game.GetExcelSheet<Item>()!;
    private readonly Lumina.Excel.ExcelSheet<Stain> stains = game.GetExcelSheet<Stain>()!;
    private PretendCharacter who = new();
    private Belongings mine = new();
    private PretendMarket market = new();

    public void Run()
    {
        this.Trips();
        this.Steps();
        this.AlreadyThere();
        this.OutOfReach();
        this.Dyes();
        this.OnTheMarket();
        this.Anything();
    }

    // One trip can be good for several pieces, and money can only be spent once.
    private void Trips()
    {
        string[] jewellery = ["The Emperor's New Earrings", "The Emperor's New Necklace", "The Emperor's New Bracelet", "The Emperor's New Ring"];
        this.Reset(200);
        this.Expect("one visit for all", "Now Visit Goberin [The Emperor's New Earrings, The Emperor's New Necklace, The Emperor's New Bracelet, The Emperor's New Ring] 172 gil", [.. jewellery, jewellery[3]]);
        check("one ring for both hands", string.Join(" ", this.Plan(this.Look(jewellery[3], jewellery[3])).Select(errand => $"{errand.Gains[0].Count} for {errand.Gains[0].For.Count}")), "1 for 2");
        this.Reset(100);
        this.Expect("not enough money for all", "Now Visit Goberin [The Emperor's New Necklace, The Emperor's New Ring] 73 gil | Later Visit Goberin [The Emperor's New Earrings, The Emperor's New Bracelet] 99 gil of 27", jewellery);
        this.Reset();
        this.Expect("one duty for two", "Now The Skydeep Cenote [Skydeep Coat of Scouting, Skydeep Thighboots of Striking]", "Skydeep Coat of Scouting", "Skydeep Thighboots of Striking");
        this.Expect("another one that looks the same, from the same duty", "Now Anamnesis Anyder [Anamnesis Choker of Aiming, Anamnesis Hose of Aiming]", "Anamnesis Choker of Slaying", "Anamnesis Hose of Aiming");

        this.Reset(5_000);
        this.Expect("another one that looks the same", "Now Visit Sileas [Danburite Ring] 1,735 gil", "Goshenite Ring");

        // Each of them has something easier, but not both together.
        const string Book = "Darklight Grimoire", Robe = "Warlock's Robe";
        this.Expect("the duty for one", $"Now The Wanderer's Palace [{Book}]", Book);
        this.Expect("the duty for both", $"Now Amdapor Keep [{Book}, {Robe}]", Book, Robe);
        const string Wheel = "Zelkova Spinning Wheel", Jacket = "Zonureskin Jacket of Crafting";
        this.Reset(1_000_000);
        this.Expect("the visit for one", $"Now Visit Local Merchant [{Wheel}] 39,744 gil", Wheel);
        this.Expect("the visit for the other", $"Now Visit Tholl Junkmonger [{Jacket}] 40,075 gil", Jacket);
        this.Expect("the visit for both", $"Now Visit Godgyth [{Wheel}, {Jacket}] 79,819 gil", Wheel, Jacket);
    }

    // What is traded for a piece has to be there first.
    private void Steps()
    {
        this.Reset(1_000_000);
        this.who.Bags[this.Id("Allagan Tomestone of Mathematics")] = 2_000;
        string[] gear = ["Augmented Historia Gloves of Aiming", "Augmented Historia Boots of Striking"], costume = ["Boltfiend's Costume Slacks", "Boltfiend's Costume Swallowtail"];
        this.Expect("the older ones look the same", "Now Visit Zircon [Historia Gloves of Aiming, Historia Boots of Striking] 990 Allagan Tomestones of Mathematics", gear);
        const string First = "Now Visit Zircon [Historia Gloves of Aiming, Historia Boots of Striking] 990 Allagan Tomestones of Mathematics", Between = "Visit Ryubool Ja [2 Spools of Evercharged Twine] 1,200 Sacks of Nuts";
        const string Last = "Visit Theone [Augmented Historia Gloves of Aiming, Augmented Historia Boots of Striking] Historia Gloves of Aiming (coming) 2 Spools of Evercharged Twine (coming) Historia Boots of Striking (coming)", Colour = "Visit Unsynrael [2 Pots of Standard Spectrum Dye] 432 gil";
        this.Expect("but they take no dye, and there is nothing to pay the next step with", $"{First} | Later {Between} of 0 | Later {Last} | Later {Colour}", this.Dyed([1], gear));
        this.who.Bags[this.Id("Sack of Nuts")] = 1_500;
        this.Expect("step by step", $"{First} | Now {Between} | Now {Last} | Now {Colour}", this.Dyed([1], gear));
        this.who.Bags[this.Id("Historia Gloves of Aiming")] = 1;
        this.who.Bags[this.Id("Evercharged Twine")] = 1;
        this.Expect("some of it is there", "Now Visit Theone [Augmented Historia Gloves of Aiming] Historia Gloves of Aiming Evercharged Twine | Now Visit Zircon [Historia Boots of Striking] 495 Allagan Tomestones of Mathematics", gear);

        this.Expect("a duty before a trade", "Now Eden's Promise: Litany [2 Pairs of Gauntlets of Lost Antiquity] | Now Visit Mowen's Merchant [Edenmete Dress Sleeves of Casting] 2 Pairs of Gauntlets of Lost Antiquity (coming)", "Edenmete Dress Sleeves of Casting");
        this.Expect("two that look the same, from one visit", "Later Visit Scrip Exchange [Boltfiend's Slacks, Boltfiend's Swallowtail] 300 Purple Crafters' Scrips of 0", costume);
        this.Expect("one coffer for both", "Later Visit Enie [Boltfiend's Costume Coffer] 3,000 Skybuilders' Scrips of 0 | Later Visit Eilonwy [2 Pots of Standard Spectrum Dye] 432 gil", this.Dyed([1], costume));
    }

    // Somebody who has something for each piece.
    private void AlreadyThere()
    {
        const uint Glasses = 37; // the Rose-colored Spectacles
        this.Reset();
        this.mine.Add(this.Id("Loboskin Shoes"), new Place(Storage.Retainer, "Ann"));
        this.mine.Add(this.Id("Augmented Facet Gaskins of Striking"), new Place(Storage.GlamourDresser));
        this.mine.Add(tags.UnlockItem(PieceKind.Facewear, Glasses), new Place(Storage.Inventory));
        this.mine.Add(this.Id("Pearl Earrings"), new Place(Storage.Armoire));
        this.who.Bags[this.Id("Boltfiend's Costume Coffer")] = 1;
        var look = this.Look("Loboskin Shoes", "Facet Gaskins of Striking", "Pearl Earrings", "Boltfiend's Costume Swallowtail");
        look.Add(new LookPiece { Kind = PieceKind.Facewear, Id = Glasses, Name = "Rose-colored Spectacles" });
        this.Expect("nothing to go for", "Now Call your retainers [Loboskin Shoes] | Now Use what you have [Augmented Facet Gaskins of Striking] | Now Use what unlocks it [The Faces We Wear - Rose-colored Spectacles] | Now Open what you have [Boltfiend's Costume Coffer]", look);
        check("where it is", string.Join(" / ", this.Plan(look).SelectMany(errand => errand.Gains).Select(gain => gain.Where)), "With your retainer Ann / In the glamour dresser / Use the item that unlocks it: in your inventory / ");
        this.Expect("nothing to do", "", "Pearl Earrings");
    }

    private void OutOfReach()
    {
        this.Reset(1_000_000);
        this.Expect("not now, not for gil and not at all", "Closed Event: Moogle Treasure Trove [Cactuar Earring] Irregular Tomestone of Pageantry of 0 | Paid Buy it on the online store [Alternative Leather Ribbon] | "
            + "Never Nobody can get it any more [Dated Bronze Gladius] | Never No known way to get it [Donut Earring]", "Dated Bronze Gladius", "Cactuar Earring", "Alternative Leather Ribbon", "Donut Earring");
        this.Expect("not in the game", "Never Not found in the game [No Such Ring]", [new LookPiece { Name = "No Such Ring" }]);
        this.Expect("only another one that looks the same", "Later Visit Agora Merchant [Augmented Avatar's Scythe] 600 Allagan Tomestones of Poetics of 0", "Avatar's Scythe");
        this.Expect("the clothes of the wedding that is free", "Now The Ceremony of Eternal Bonding [Tights of Eternal Innocence]", "Tights of Eternal Passion");
        this.Expect("only the others take a dye", "Paid The Ceremony of Eternal Bonding [Tights of Eternal Passion]", this.Dyed([1], ["Tights of Eternal Passion"]));
        this.who.Did = need => need.Kind is not (NeedKind.Series or NeedKind.QuestOpen);
        this.Expect("while the event is on", "Later Event: Moogle Treasure Trove [Cactuar Earring] Irregular Tomestone of Pageantry of 0", "Cactuar Earring");
        this.who.Did = need => need.Kind != NeedKind.Zone;
        this.Expect("a zone the character has not been to", "Now Look on the market board [Loboskin Shoes]", "Loboskin Shoes");
        this.who.Did = _ => false;
        this.Expect("a quest first", "Later Visit Varsarudh [Tiamat Gauntlets]", "Tiamat Gauntlets");
        check("what is missing for it", string.Join(" / ", this.Plan(this.Look("Tiamat Gauntlets"))[0].Needs.Select(need => need.Missing)), "Needs the quest A Bold Decision / You have not been to Old Sharlayan yet");
    }

    private void Dyes()
    {
        const string Bottoms = "Now Visit Calamity Salvager [Mirage Bottoms] 1,000 gil", Shoes = "Now Visit Br'uk Ogaw [Loboskin Shoes] 28,259 gil";
        string[] both = ["Loboskin Shoes", "Mirage Bottoms"];
        var white = this.Id("Standard Spectrum Dye");
        var lost = this.items.First(item => item.DyeCount > 0 && WayFinder.IsPiece(item) && finder.Of(item.RowId).Count == 0 && !finder.IsGone(item.RowId) && !finder.LikeIt(item.RowId).Any()).Name.ToString();
        this.Reset(1_000_000);
        this.Expect("on the way, and none for what never comes", $"{Bottoms} | Now Visit Nanabe [4 Pots of Standard Spectrum Dye] 864 gil | {Shoes} | Never No known way to get it [{lost}]", this.Dyed([1, 1], [.. both, lost]));
        this.Expect("a dye only others sell", $"{Bottoms} | {Shoes} | Now Look on the market board [2 Pots of General-Purpose Jet Black Dye]", this.Dyed([102], both));
        this.who.Bags[white] = 3;
        this.Expect("some dyes are there", $"{Bottoms} | Now Visit Nanabe [Standard Spectrum Dye] 216 gil | {Shoes}", this.Dyed([1, 1], both));
        this.who.Bags[white] = 4;
        this.Expect("all of them are there", $"{Bottoms} | {Shoes}", this.Dyed([1, 1], both));
        this.who.Bags.Remove(white);
        both.ToList().ForEach(name => this.mine.Add(this.Id(name), new Place(Storage.GlamourDresser)));
        this.Expect("only the dyes are missing", "Now Visit Unsynrael [2 Pots of Standard Spectrum Dye] 432 gil", this.Dyed([1], both));
    }

    // Pieces that are nowhere else, with prices.
    private void OnTheMarket()
    {
        const uint Here = 63, Near = 65, Far = 406;
        var onlyThere = this.items.Where(item => WayFinder.IsPiece(item) && finder.Of(item.RowId) is [{ Kind: WayKind.MarketBoard }]).Select(item => item.RowId).ToList();
        var alone = onlyThere.Where(item => !finder.LikeIt(item).Any()).Take(4).ToArray();
        var single = alone[0];
        var pair = onlyThere.Select(item => (Item: item, Like: finder.LikeIt(item).Where(onlyThere.Contains).FirstOrDefault())).First(two => two.Like != 0);
        var prices = new Dictionary<uint, (uint Price, uint World)>();
        void Sells(params (uint Item, uint Price, uint World)[] some)
        {
            prices = some.ToDictionary(one => one.Item, one => (one.Price, one.World));
            this.market.Knows = item => prices.TryGetValue(item, out var one) ? Only(one.Price, one.World) : new Quote(null, null, null);
        }

        static Quote Only(uint price, uint world) => new Listing(price, world, DateTime.UtcNow.AddHours(-2)) is var listing && world == Here ? new Quote(listing, listing, listing) : new Quote(null, world == Near ? listing : null, listing);
        string Plan(params uint[] pieces) => string.Join(" | ", this.Plan([.. pieces.Select(piece => new LookPiece { Kind = PieceKind.Gear, Id = piece })])
            .Select(errand => $"{errand.Turn} {errand.Title} [{string.Join(", ", errand.Gains.Select(gain => $"{Array.IndexOf(alone, gain.Item)}{(gain.Where.Length > 0 ? $" {gain.Where}" : "")}"))}]"
                + $"{string.Concat(errand.Notes.Select(note => $" {note}"))}{string.Concat(errand.Costs.Select(cost => $" {finder.InWords(cost.Price)}{(cost.IsEnough ? "" : $" of {cost.Have}")}"))}{string.Concat(errand.Needs.Select(need => $" {need.Missing}"))}"));

        this.Reset(1_000_000);
        check("before the prices are there", Plan(alone), "Now Look on the market board [0, 1, 2, 3]");
        Sells((alone[0], 4_000, Near), (alone[1], 5_000, Here), (alone[2], 6_000, Far), (alone[3], 7_000, Here));
        check("world by world", Plan(alone), "Now Buy on the market board [1 On Gilgamesh, where you are, seen 2 hours ago, 3 On Gilgamesh, where you are, seen 2 hours ago, 0 On Midgardsormr, seen 2 hours ago, 2 On Halicarnassus, in another data center, seen 2 hours ago] 22,000 gil");
        string Worlds(params uint[] pieces) => string.Join(" ", this.Plan([.. pieces.Select(piece => new LookPiece { Kind = PieceKind.Gear, Id = piece })]).SelectMany(errand => errand.Gains).Select(gain => gain.World));
        check("and where that is", Worlds(alone), "63 63 65 406");
        Sells((alone[0], 4_000, Here), (alone[1], 5_000, Here));
        check("all on the same world", Plan(alone[..2]), "Now Buy on the market board [0, 1] On Gilgamesh, where you are, seen 2 hours ago 9,000 gil");
        check("nobody sells the other two", Plan(alone), "Now Buy on the market board [0, 1] On Gilgamesh, where you are, seen 2 hours ago 9,000 gil | Later Look on the market board [2, 3] Nobody in your region sells one right now");
        Sells((alone[0], 600_000, Here), (alone[1], 700_000, Here), (alone[2], 999_999_999, Here), (alone[3], 999_999_999, Here));
        check("enough for one of them", Plan(alone[..2]), "Now Buy on the market board [0] On Gilgamesh, where you are, seen 2 hours ago 600,000 gil | Later Buy on the market board [1] On Gilgamesh, where you are, seen 2 hours ago 700,000 gil of 400000");
        check("more than anybody has", Plan(alone[2..]), "Later Buy on the market board [2, 3] On Gilgamesh, where you are, seen 2 hours ago 1,999,999,998 gil of 1000000");
        this.market.Knows = item => item == alone[0] ? Only(4_000, Here) : null;
        check("one price is not known", Plan(alone[..2]), "Now Buy on the market board [0 On Gilgamesh, where you are, seen 2 hours ago, 1] 4,000 gil");
        check("nowhere to go for that one", Worlds(alone[..2]), "63 0");

        alone = [pair.Item, pair.Like];
        Sells((pair.Item, 60_000, Here), (pair.Like, 5_000, Here));
        check("the other one that looks the same is much cheaper", Plan(pair.Item), "Now Buy on the market board [1] On Gilgamesh, where you are, seen 2 hours ago 5,000 gil");
        Sells((pair.Item, 60_000, Here), (pair.Like, 55_000, Here));
        check("and not much cheaper", Plan(pair.Item), "Now Buy on the market board [0] On Gilgamesh, where you are, seen 2 hours ago 60,000 gil");
        var dye = this.Id("General-purpose Jet Black Dye");
        this.Reset(1_000_000);
        this.market.Knows = item => item == dye || item == single ? Only(9_000, Here) : null;
        check("dyes come in stacks", string.Join(" | ", this.Plan(this.Dyed([102], "Loboskin Shoes", "Mirage Bottoms")).SelectMany(errand => errand.Gains).Where(gain => gain.Item == dye).Select(gain => $"{gain.Count} {gain.Where} {gain.Prices[0].Count}")), "2  18000");
        check("next to something else", string.Join(" | ", this.Plan([.. this.Dyed([102], "Loboskin Shoes"), new LookPiece { Kind = PieceKind.Gear, Id = single }]).SelectMany(errand => errand.Gains).Select(gain => gain.Where).Where(where => where.Length > 0)), "sold in stacks");
        Sells((pair.Like, 55_000, Here));
        check("only the other one is there", Plan(pair.Item), "Now Buy on the market board [1] On Gilgamesh, where you are, seen 2 hours ago 55,000 gil");
    }

    // Any pieces, for people who did any part of the game and have any things.
    private void Anything()
    {
        const int Rounds = 500;
        var gear = this.items.Where(WayFinder.IsPiece).Select(item => item.RowId).ToList();
        var glasses = game.GetExcelSheet<Glasses>()!.Select(row => row.RowId).Where(row => tags.UnlockItem(PieceKind.Facewear, row) != 0).ToList();
        var random = new Random(7);
        var wrong = new List<string>();
        var (most, all, again) = (0d, 0, 0);
        var asked = new List<int>();
        for (var round = 0; round < Rounds; round++)
        {
            this.Someone(random);
            var look = Enumerable.Range(0, random.Next(1, 14)).Select(_ => random.Next(12) == 0
                ? new LookPiece { Kind = PieceKind.Facewear, Id = glasses[random.Next(glasses.Count)] }
                : new LookPiece { Kind = PieceKind.Gear, Id = gear[random.Next(gear.Count)], Dyes = [(uint)random.Next(0, 60), (uint)random.Next(0, 3)] }).ToList();
            foreach (var piece in look.Where(_ => random.Next(6) == 0))
                this.mine.Add(piece.Id, new Place((Storage)random.Next(Enum.GetValues<Storage>().Length), "Ann"));

            var start = Stopwatch.GetTimestamp();
            var plan = this.Plan(look);
            most = Math.Max(most, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            all += plan.Count;
            asked.Add(this.market.Asked.Count);
            again += plan.Count - plan.DistinctBy(errand => (errand.Turn, errand.Title, errand.Place)).Count();
            foreach (var what in this.MistakesIn(plan, look).Take(1))
                wrong.Add($"round {round}: {what}");
        }

        Console.WriteLine($"     {all} errands for {Rounds} looks, {again} of them to a place for the second time. The longest took {most:0} ms");
        Console.WriteLine($"     prices wanted for a look: {asked.Average():0} on average, at most {asked.Max()}");
        check("mistakes", wrong.Count == 0 ? "" : $"{wrong.Count}, such as {string.Join(" || ", wrong.Take(4))}", "");
    }

    private void Someone(Random random)
    {
        var (seed, did, has) = ((uint)random.Next(), random.Next(0, 101), random.Next(0, 101)); // shares in percent
        this.who = new PretendCharacter
        {
            Level = (uint)random.Next(1, 101),
            Did = need => Dice((uint)need.Kind * 1000003, need.Id) < did ? true : need.Kind == NeedKind.Achievement ? null : false,
            Others = item => Dice(17, item) * 7 % 100 >= has ? 0 : finder.IsCurrency(item) ? finder.MostOf(item) / (1 + Dice(19, item)) : Dice(23, item) < 20 ? 1 + (Dice(29, item) % 3) : 0,
        };
        this.mine = new Belongings();

        // Some prices are not known, some things nobody sells, and some are for sale for any price.
        var known = random.Next(0, 101);
        this.market = new PretendMarket { Knows = item => Dice(37, item) >= known ? null : new Quote(Some(41, item, 63), Some(43, item, 65), Some(47, item, 406)) };
        Listing? Some(uint kind, uint item, uint world) => Dice(kind, item) < 30 ? null : new Listing((uint)Math.Min(999_999_999, Math.Exp(Dice(kind + 100, item) / 4.5)) + 1, world, null);

        uint Dice(uint kind, uint id) => ((((id + kind) * 2654435761) ^ seed) * 2246822519 >> 12) % 100;
    }

    private IEnumerable<string> MistakesIn(List<Errand> plan, List<LookPiece> look)
    {
        // Everything that is not at hand must be in it, and nothing else.
        var pieces = plan.SelectMany(errand => errand.Gains).SelectMany(gain => gain.For).ToHashSet();
        foreach (var piece in look.Where(piece => this.mine.Of(piece.Kind, piece.Id, this.ItemOf(piece)).Having is Having.Missing or Having.WithRetainer or Having.ToUnlock && !pieces.Contains(piece)))
            yield return $"{piece.Kind} {piece.Id} is not in it";
        if (!pieces.IsSubsetOf(look))
            yield return "a piece from somewhere else";

        var spent = new Dictionary<uint, ulong>();
        foreach (var (i, errand) in plan.Index())
        {
            var words = this.InWords(errand);
            if (i > 0 && plan[i - 1].Turn > errand.Turn)
                yield return $"too late: {words}";
            if (errand.Title.Length == 0 || errand.Gains.Count == 0 || errand.Gains.Any(gain => gain.Count == 0 || gain.For.Count == 0 || gain.Item == 0) || errand.Gains.DistinctBy(gain => gain.Item).Count() < errand.Gains.Count)
                yield return $"without something: {words}";
            foreach (var cost in errand.Costs)
            {
                if (cost.From != 0 && !plan.Take(i + 1).Any(before => before.Gains.Any(gain => gain.Item == cost.From)))
                    yield return $"needs something that comes later: {words}";
                if (errand.Turn == Turn.Now && !cost.IsEnough)
                    yield return $"not enough: {words}";
                if (errand.Turn == Turn.Now && cost.From == 0 && (spent[cost.Price.Item] = spent.GetValueOrDefault(cost.Price.Item) + cost.Price.Count) > this.who.CountOf(cost.Price.Item))
                    yield return $"paid twice: {words}";
            }

            if (errand.Turn == Turn.Now && errand.Needs.FirstOrDefault(need => this.who.Has(need) == false) is { } need)
                yield return $"{need.Missing}: {words}";
        }
    }

    private void Reset(uint gil = 0) => (this.who, this.mine, this.market) = (new PretendCharacter { Bags = { [Price.Gil] = gil } }, new Belongings(), new PretendMarket());

    private uint Id(string name) => this.items.First(item => item.Name.ToString() == name).RowId;

    private List<LookPiece> Look(params string[] names) => this.Dyed([], names);

    private List<LookPiece> Dyed(uint[] dyes, params string[] names) => [.. names.Select(name => new LookPiece { Kind = PieceKind.Gear, Id = this.Id(name), Name = name, Dyes = [.. dyes] })];

    private uint ItemOf(LookPiece piece) => piece.Kind switch { PieceKind.Gear => piece.Id, PieceKind.Unknown => 0u, _ => tags.UnlockItem(piece.Kind, piece.Id) };

    private List<Errand> Plan(List<LookPiece> look) => Planner.For([.. look.Select(this.Want)], new Judge(finder, this.who, this.market), this.mine);

    // Nearly what the plugin does.
    private Wanted Want(LookPiece piece)
    {
        var item = this.ItemOf(piece);
        int channels = Channels(piece.Id), dyes = Math.Min(piece.Dyes.FindLastIndex(dye => dye != 0) + 1, channels);
        var alike = piece.Kind == PieceKind.Gear ? finder.LikeIt(piece.Id).Where(other => Channels(other) >= dyes).ToList() : [];
        var isMissing = this.mine.Of(piece.Kind, piece.Id, item).Having == Having.Missing;
        var toDye = piece.Kind == PieceKind.Gear ? PlatePlan.ToDye(piece, default, channels).Where(dye => dye.Dye != 0).Select(dye => PlatePlan.DyesFor(this.stains.GetRow(dye.Dye))).ToList() : [];
        return new Wanted(piece, item, isMissing ? alike.Find(other => this.mine.Of(PieceKind.Gear, other, other).Having != Having.Missing) : 0, alike, toDye, piece.Kind == PieceKind.Unknown ? "Not found in the game" : "");

        int Channels(uint gear) => piece.Kind == PieceKind.Gear ? this.items.GetRow(gear).DyeCount : 0;
    }

    private string InWords(Errand errand)
    {
        var gains = errand.Gains.Select(gain => gain.Item == 0 ? gain.For[0].Name : finder.InWords(new Price(gain.Item, gain.Count)));
        var costs = errand.Costs.Select(cost => $" {finder.InWords(cost.Price)}{(cost.From != 0 ? " (coming)" : cost.IsEnough ? "" : $" of {cost.Have}")}");
        return $"{errand.Turn} {errand.Title} [{string.Join(", ", gains)}]{string.Concat(costs)}";
    }

    private void Expect(string what, string expected, params string[] pieces) => this.Expect(what, expected, this.Look(pieces));

    private void Expect(string what, string expected, List<LookPiece> look) => check(what, string.Join(" | ", this.Plan(look).Select(this.InWords)), expected);
}
