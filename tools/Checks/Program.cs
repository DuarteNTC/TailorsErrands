using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Lumina;
using Lumina.Data;
using Lumina.Excel.Sheets;
using TailorsErrands.Looks;
using TailorsErrands.Owned;
using TailorsErrands.Plates;

var failures = 0;
void Check(string name, object? actual, object? expected)
{
    var ok = Equals(actual, expected);
    failures += ok ? 0 : 1;
    Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}: {actual}{(ok ? "" : $", expected {expected}")}");
}

// Links
Check("link", EorzeaCollection.ReadLink(" https://ffxiv.eorzeacollection.com/glamour/123456/some-look \n"), new LookLink(123456, "some-look"));
Check("link without https", EorzeaCollection.ReadLink("ffxiv.eorzeacollection.com/glamour/123456"), new LookLink(123456, ""));
Check("link with extras", EorzeaCollection.ReadLink("https://ffxiv.eorzeacollection.com/glamour/123456/some-look?x=1#top"), new LookLink(123456, "some-look"));
Check("other site", EorzeaCollection.ReadLink("https://example.com/ffxiv.eorzeacollection.com/glamour/1"), null);
Check("lookalike site", EorzeaCollection.ReadLink("https://ffxiv.eorzeacollection.com.example.com/glamour/1"), null);
Check("list of glamours", EorzeaCollection.ReadLink("https://ffxiv.eorzeacollection.com/glamours"), null);
Check("ordinary text", EorzeaCollection.ReadLink("hello"), null);

// A copied page. Its layout follows the tests of CopyGlamour, which were made from a real page.
const string Copied = """
    Eorzea Collection
    Sunday Best
    42

    Cover image
    Second image
    Tags: Casual, Red
    Equipment
    — Weapon —
    WEAPON
    Kotetsu
    ⬤ Jet Black
    — Armor —
    HEAD
    [Oval Spectacles](https://na.finalfantasyxiv.com/lodestone/playguide/db/item/x/)
    ◯ Undyed
    BODY
    Brioso Gilet
    ◯ Undyed ⬤ Snow White
    Gearset
    LEFT RING
    No Such Ring
    ⬤ No Such Dye
    Inspired by
    HEAD
    Someone
    Creator
    Test Tailor from «Gilgamesh»
    Test Tailor
    Intended for
    SAM
    """;
var page = EorzeaCollection.ReadCopiedPage(Copied.Replace("\n", "\r\n"))!;
Check("title", page.Title, "Sunday Best");
Check("author", page.Author, "Test Tailor");
Check("pieces", Flat(page), "WEAPON=Kotetsu[Jet Black]; HEAD=Oval Spectacles[]; BODY=Brioso Gilet[|Snow White]; LEFT RING=No Such Ring[No Such Dye]");
Check("the page fits its link", EorzeaCollection.Fits(new LookLink(1, "sunday-best"), page), true);
Check("the page of another look does not", EorzeaCollection.Fits(new LookLink(1, "monday-worst"), page), false);
Check("a page without gear", EorzeaCollection.ReadCopiedPage("Eorzea Collection\nnothing"), null);
Check("empty clipboard", EorzeaCollection.ReadCopiedPage(""), null);

// The site's data, in the layout Glamaholic reads.
var data = EorzeaCollection.ReadData("""
    {"id":1,"name":"Sunday Best","character":"Test Tailor","server":"Gilgamesh","gear":{
     "head":{"name":"Oval Spectacles","dyes":"none,none"},"body":{"name":"Brioso Gilet","dyes":"none,snow-white"},
     "legs":null,"left_ring":{"name":"","dyes":null},"facewear":{"name":"No Such Glasses"}}}
    """)!;
Check("data", Flat(data), "head=Oval Spectacles[|]; body=Brioso Gilet[|snow-white]; facewear=No Such Glasses[]");
Check("a web page instead of data", EorzeaCollection.ReadData("<!DOCTYPE html>"), null);
Check("data without gear", EorzeaCollection.ReadData("""{"error":"x"}"""), null);

// Matching, with the game's own files.
var launcher = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "launcherConfigV3.json");
using var settings = JsonDocument.Parse(File.ReadAllText(launcher));
var sqpack = Path.Combine(settings.RootElement.GetProperty("GamePath").GetString()!, "game", "sqpack");
var game = new GameData(sqpack, new LuminaOptions { DefaultExcelLanguage = Language.English, PanicOnSheetChecksumMismatch = false });
var items = game.GetExcelSheet<Item>()!;
var stains = game.GetExcelSheet<Stain>()!;
var glasses = game.GetExcelSheet<Glasses>()!;
var ornaments = game.GetExcelSheet<Ornament>()!;
var clock = System.Diagnostics.Stopwatch.StartNew();
var matcher = new LookMatcher(items, glasses, ornaments, stains);
Console.WriteLine($"     matcher ready in {clock.ElapsedMilliseconds} ms");

var look = matcher.Match(page, "", DateTime.UnixEpoch);
Check("matched", string.Join("; ", look.Pieces.Select(p => $"{p.Slot} {p.Kind} {(p.Id == 0 ? "-" : items.GetRow(p.Id).Name)} {string.Join("|", p.Dyes.Select(d => (d == 0 ? "" : stains.GetRow(d).Name.ToString())))}")),
    "MainHand Gear Kotetsu Jet Black; Head Gear Oval Spectacles ; Body Gear Brioso Gilet |Snow White; Unknown Unknown - ");
Check("headgear stays headgear", Find("HEAD", "Oval Spectacles").Kind, PieceKind.Gear);
Check("the same name as facewear", Find("FACEWEAR", "Oval Spectacles").Kind, PieceKind.Facewear);
Check("unknown dye is reported", look.Pieces[^1].UnknownDyes.SingleOrDefault(), "No Such Dye");

// Pieces the player removes keep their place, also when the look is imported again.
string Kept(Look some) => string.Join(", ", some.Kept().Select(piece => $"{piece.Kind} {piece.Name}"));
var page2 = new LookPage("", "", [new PagePiece("HEAD", "Oval Spectacles", []), new PagePiece("FACEWEAR", "Oval Spectacles", []), new PagePiece("RING", "Weathered Ring", []), new PagePiece("RING", "Weathered Ring", []), new PagePiece("", "No Such Piece", [])]);
var before = matcher.Match(page2, "", DateTime.UnixEpoch);
Check("nothing removed yet", before.Kept().Count(), 5);
before.Pieces[0].Removed = before.Pieces[1].Removed = before.Pieces[^1].Removed = true;
Check("without what was removed", Kept(before), "Gear Weathered Ring, Facewear Oval Spectacles");
var again = matcher.Match(page2, "", DateTime.UnixEpoch);
again.RemoveLike(before);
Check("the same after importing it again", Kept(again), Kept(before));
before.Pieces[0].Removed = false;
Check("back in its place", Kept(before), "Gear Oval Spectacles, Gear Weathered Ring, Facewear Oval Spectacles");

// Every piece of gear, dye, pair of glasses and accessory must find something with its own name.
LookPiece Find(string slot, string name, params string[] dyes) => matcher.Match(new LookPage("", "", [new PagePiece(slot, name, dyes)]), "", DateTime.UnixEpoch).Pieces[0];
var gear = items.Where(i => i.EquipSlotCategory.RowId != 0 && i.Name.ToString().Length > 0 && i.ItemUICategory.RowId is not (39 or 62)).ToList(); // no belts and soul crystals
Check($"gear without a match, of {gear.Count}", string.Join(", ", gear.Where(i => Find("", i.Name.ToString()) is var p && (p.Kind != PieceKind.Gear || items.GetRow(p.Id).Name.ToString() != i.Name.ToString())).Take(8).Select(i => $"{i.RowId} {i.Name}")), "");
var dyeRows = stains.Where(s => s.RowId != 0 && s.Name.ToString().Length > 0).ToList();
Check($"dyes without a match, of {dyeRows.Count}", string.Join(", ", dyeRows.Where(s => Find("", "x", s.Name.ToString().ToLowerInvariant().Replace(' ', '-')).Dyes[0] != s.RowId).Select(s => $"{s.RowId} {s.Name}")), "");
var glassRows = glasses.Where(g => g.RowId != 0 && g.Name.ToString().Length > 0).ToList();
Check($"facewear without a match, of {glassRows.Count}", string.Join(", ", glassRows.Where(g => Find("facewear", g.Name.ToString()).Kind != PieceKind.Facewear).Take(8).Select(g => $"{g.RowId} {g.Name}")), "");
var ornamentRows = ornaments.Where(o => o.RowId != 0 && o.Singular.ToString().Length > 0).ToList();
Check($"accessories without a match, of {ornamentRows.Count}", string.Join(", ", ornamentRows.Where(o => Find("fashion", o.Singular.ToString()).Kind != PieceKind.FashionAccessory).Take(8).Select(o => $"{o.RowId} {o.Singular}")), "");

var shared = matcher.SharedNames.ToList();
Console.WriteLine($"     names shared by several items: {shared.Count}");
foreach (var (_, same) in shared.Take(12))
    Console.WriteLine("       " + string.Join(" / ", same.Select(s => $"{s.Id} {items.GetRow(s.Id).Name} ({s.Slot}, model {items.GetRow(s.Id).ModelMain})")));
Console.WriteLine($"     facewear names used twice: {glassRows.GroupBy(g => LookMatcher.Key(g.Name.ToString())).Count(g => g.Count() > 1)}");

// Tags. The first five are the pieces of a real look, with what Eorzea Collection shows for them.
clock.Restart();
var tags = new ItemTags(items, game.GetExcelSheet<Quest>()!, game.GetExcelSheet<GilShop>()!, game.GetSubrowExcelSheet<GilShopItem>()!, game.GetExcelSheet<SpecialShop>()!, glasses, game.GetExcelSheet<FittingShopItemSet>()!);
Console.WriteLine($"     tags ready in {clock.ElapsedMilliseconds} ms");
string TagsOf(string slot, string name) => Find(slot, name) is var p && p.Kind == PieceKind.Unknown ? "no such piece" : Describe(tags.Of(p.Kind, p.Id));
string Describe(Tags t) => $"{(t.OnlineStore ? "store " : "")}{(t.Event == null ? "" : $"{(t.Seasonal ? "seasonal" : "special")}: {t.Event}")}".Trim();
foreach (var (name, expected) in new[]
{
    ("Loyal Housemaid's Brim", "store"), ("Coat of the Daring Duelist", ""), ("Reaper's Armguards", ""), ("Hemiskin Brais of Maiming", ""), ("Scion Healer's Highboots", "store"),
    ("Witch's Hat", "store seasonal: All Saints' Wake Events"),
    ("Dream Hat", "seasonal: Starlight Celebration Events"), // from an event that had no quest
    ("Amatsu Togi", "special: Collaboration Quests"),
    ("Cozy Valentione Beret", "seasonal: Valentione's Day Events"), // still only in the shop of the event
    ("Gambler's Trenchcoat", ""), ("Blood Sword", ""), // cheaper during an event, but always for sale
    ("Augmented Lost Allagan Helm of Fending", ""), ("Great Serpent of Ringa", ""), // Moogle Treasure Trove
})
        Check($"tags of {name}", TagsOf("", name), expected);
var withTags = gear.Select(i => tags.Of(PieceKind.Gear, i.RowId)).ToList();
Console.WriteLine($"     gear: {withTags.Count(t => t.OnlineStore)} from the store, {withTags.Count(t => t.Event != null)} from events, {withTags.Count(t => t.OnlineStore && t.Event != null)} from both, {withTags.Count(t => t.Event == "")} from events without a name: {string.Join(", ", gear.Where(i => tags.Of(PieceKind.Gear, i.RowId).Event == "").Select(i => i.Name))}");
Console.WriteLine($"     event gear that can be traded: {string.Join(", ", gear.Where(i => i.ItemSearchCategory.RowId != 0 && tags.Of(PieceKind.Gear, i.RowId).Event != null).Take(8).Select(i => i.Name))}");
Console.WriteLine($"     store gear that is on the market board: {string.Join(", ", gear.Where(i => i.ItemSearchCategory.RowId != 0 && tags.Of(PieceKind.Gear, i.RowId).OnlineStore).Take(8).Select(i => i.Name))}");
foreach (var (kind, ids) in new[] { (PieceKind.Facewear, glassRows.Select(g => g.RowId)), (PieceKind.FashionAccessory, ornamentRows.Select(o => o.RowId)) })
    Console.WriteLine($"     {kind} with tags: {string.Join(", ", ids.Select(id => (id, tag: Describe(tags.Of(kind, id)))).Where(x => x.tag != "").Take(12).Select(x => $"{(kind == PieceKind.Facewear ? glasses.GetRow(x.id).Name : ornaments.GetRow(x.id).Singular)} ({x.tag})"))}");
Check("seasonal category", game.GetExcelSheet<JournalCategory>()!.GetRow(97).Name.ToString(), "Seasonal Events");

// The models and dyes of a look, against the numbers in the game data.
var blade = gear.First(i => i.EquipSlotCategory.RowId is 1 or 13 && i.DyeCount == 2 && i.ModelSub != 0 && i.ClassJobUse.RowId is not (>= 8 and <= 18)).Name.ToString();
var dressed = Outfit.Of([Find("WEAPON", blade, "jet-black", "snow-white"), Find("BODY", "Brioso Gilet", "none", "snow-white"), Find("HEAD", "Oval Spectacles"), Find("FACEWEAR", "Oval Spectacles"),
    new LookPiece { Kind = PieceKind.Unknown, Slot = Slot.Legs }], items);
Item Named(string name) => items.First(i => i.Name.ToString() == name && i.EquipSlotCategory.RowId != 0);
uint Dye(string name) => stains.First(s => s.Name.ToString() == name).RowId;
Check("model of the body", dressed.Gear[1] & 0xFF_FFFF, Named("Brioso Gilet").ModelMain);
Check("dyes of the body", $"{(dressed.Gear[1] >> 24) & 255} {(dressed.Gear[1] >> 32) & 255}", $"0 {Dye("Snow White")}");
Check($"model of the weapon, {blade}", dressed.Weapons[0] & 0xFFFF_FFFF_FFFF, Named(blade).ModelMain);
Check("the other half of the weapon", dressed.Weapons[1] & 0xFFFF_FFFF_FFFF, Named(blade).ModelSub);
Check("dyes of both halves", string.Join(" / ", dressed.Weapons.Take(2).Select(half => $"{(half >> 48) & 255} {half >> 56}")), $"{Dye("Jet Black")} {Dye("Snow White")} / {Dye("Jet Black")} {Dye("Snow White")}");
var saw = gear.First(i => i.EquipSlotCategory.RowId == 1 && i.ClassJobUse.RowId == 8);
var hammer = gear.First(i => i.EquipSlotCategory.RowId == 2 && i.ClassJobCategory.RowId == saw.ClassJobCategory.RowId);
Check($"{saw.Name} hides {hammer.Name}", string.Join(" ", Outfit.Of([Find("", saw.Name.ToString()), Find("", hammer.Name.ToString())], items).Weapons.Select(model => model == 0 ? "-" : "x")), "x - -");
Check("headgear and facewear", dressed.Gear[0] != 0 && dressed.Glasses != 0, true);
Check("slots without a piece", string.Join(" ", dressed.Gear.Skip(2)), "0 0 0 0 0 0 0 0");
Check("a look without a weapon", string.Join(" ", Outfit.Of([Find("BODY", "Brioso Gilet")], items).Weapons), "0 0 0");
var dyed = Outfit.Of([Find("BODY", "Brioso Gilet", "jet-black", "snow-white"), Find("HEAD", "Weathered Coif (Grey)", "jet-black", "snow-white")], items);
Check("only dyes the piece can take", $"{dyed.Gear[0] >> 24} {(dyed.Gear[1] >> 24) & 255} {dyed.Gear[1] >> 32}", $"0 {Dye("Jet Black")} {Dye("Snow White")}");
string Seen(byte race, byte sex, params string[] names) => string.Join(" ", Outfit.Of(names.Select(name => Find("", name)), items, new Wearer(race, sex)) is var o ? o.Gear.Concat(o.Weapons).Select(model => model == 0 ? "-" : "x") : []);
Check("clothes of another race are left out", $"{Seen(1, 0, "Hyuran Tunic", "Brioso Gilet")} / {Seen(8, 1, "Hyuran Tunic")} / {Seen(1, 1, "Hyuran Tunic")}", "- x - - - - - - - - - - - / - - - - - - - - - - - - - / - - - - - - - - - - - - -");
Check("armour whose model does not fit", string.Join(", ", gear.Where(i => i.EquipSlotCategory.RowId is not (1 or 2 or 13 or 14) && i.ModelMain > 0xFF_FFFF).Take(5).Select(i => $"{i.RowId} {i.Name}")), "");

// What the player has and where.
var having = new Belongings();
having.Add(100, new Place(Storage.Retainer, "Bob"));
having.Add(100, new Place(Storage.Retainer, "Ann"));
having.Add(1_000_100, new Place(Storage.ArmouryChest)); // high quality
having.Add(101, new Place(Storage.Retainer));
having.Add(500_102, new Place(Storage.Inventory)); // collectable
having.Add(1_000_102, new Place(Storage.GlamourDresser));
having.Add(2_000_103, new Place(Storage.Inventory)); // an event item, which has nothing to do with item 103
having.Add(0, new Place(Storage.Inventory));
having.Add(200, new Place(Storage.Inventory)); // unlocks facewear 7 and 8
having.AddUnlocked(PieceKind.Facewear, 8);
string Where(PieceKind kind, uint id, uint unlockItem = 0) => having.Of(kind, id, unlockItem) is var (h, where) ? $"{h}: {where}" : "";
Check("in two kinds of places", Where(PieceKind.Gear, 100), "WithYou: In the armoury chest, with your retainer Ann, with your retainer Bob");
Check("with a retainer without a name", Where(PieceKind.Gear, 101), "WithRetainer: With a retainer");
Check("the dresser comes first", Where(PieceKind.Gear, 102), "Ready: In the glamour dresser, in your inventory");
Check("missing", Where(PieceKind.Gear, 103), "Missing: Missing");
Check("a piece the game does not know", Where(PieceKind.Unknown, 0), "Missing: Missing");
Check("facewear still to unlock", Where(PieceKind.Facewear, 7, 200), "ToUnlock: Use the item that unlocks it: in your inventory");
Check("unlocked facewear", Where(PieceKind.Facewear, 8, 200), "Ready: Unlocked");
Check("the number of facewear is not that of an item", Where(PieceKind.Facewear, 100), "Missing: Missing");
Check("different items", having.Items, 4);
having.Add(300, new Place(Storage.Inventory), 20);
having.Add(1_000_300, new Place(Storage.Retainer, "Ann"), 5);
Check("how many of an item", $"{having.CountOf(300)} {having.CountOf(100)} {having.CountOf(103)}", "25 3 0");
having.Add(301, new Place(Storage.ArmouryChest), 1, new Colours(1, 0));
having.Add(301, new Place(Storage.GlamourDresser));
having.Add(302, new Place(Storage.Inventory), 1, new Colours(3, 4));
Check("the colours of each copy", string.Join(" / ", new uint[] { 301, 302, 303 }.Select(item => having.ColoursOf(item) is var (known, hasUnseen) ? $"{string.Join(", ", known.Select(colours => $"{colours.First}+{colours.Second}"))} {hasUnseen}" : "")), "1+0 True / 3+4 False /  False");
Check("everything read", having.SyncState, "Everything is up to date.");
having.Sources.Add(new Source(Storage.Armoire, "", Freshness.Current, DateTime.UnixEpoch, 5));
having.Sources.Add(new Source(Storage.GlamourDresser, "", Freshness.Earlier, DateTime.UnixEpoch, 5));
Check("something read earlier", having.SyncState, "1 of 2 up to date.");
having.Sources.Add(new Source(Storage.Saddlebag, "", Freshness.Never, null, 0));
having.Sources.Add(new Source(Storage.Retainer, "Ann", Freshness.Never, null, 0));
Check("something never read", having.SyncState, "1 of 4 up to date. Never read: Saddlebag, Retainer Ann.");
Check("the saddlebag's place in the main menu", game.GetExcelSheet<MainCommand>()!.GetRow(77).Name.ToString(), "Chocobo Saddlebag");
Check("facewear without an item that unlocks it", string.Join(", ", glassRows.Where(g => tags.UnlockItem(PieceKind.Facewear, g.RowId) == 0).GroupBy(g => g.Style.RowId).Count()), "0");
Console.WriteLine($"     accessories without an item: {string.Join(", ", ornamentRows.Where(o => tags.UnlockItem(PieceKind.FashionAccessory, o.RowId) == 0).Select(o => o.Singular))}");

// The table behind the outfits in the glamour dresser.
var outfits = game.GetExcelSheet<MirageStoreSetItem>()!.Where(o => o.RowId != 0).ToList();
Check($"outfits that are also a piece of gear, of {outfits.Count}", outfits.Count(o => items.GetRow(o.RowId).EquipSlotCategory.RowId != 0), 0);

AtelierChecks.Run(game, matcher, (name, actual, expected) => Check($"atelier: {name}", actual, expected));
var finder = WayChecks.Run(game, tags, (name, actual, expected) => Check($"ways: {name}", actual, expected));
MarketChecks.Run(game, finder, (name, actual, expected) => Check($"market: {name}", actual, expected));
new ErrandChecks(game, tags, finder, (name, actual, expected) => Check($"errands: {name}", actual, expected)).Run();
AutomationChecks.Run(game, (name, actual, expected) => Check($"automation: {name}", actual, expected));
HelperChecks.Run(game, finder, (name, actual, expected) => Check($"helpers: {name}", actual, expected));
AttentionChecks.Run((name, actual, expected) => Check($"attention: {name}", actual, expected));
CameraChecks.Run((name, actual, expected) => Check($"camera: {name}", actual, expected));

// Glamour plates, first without the game and then the parts of its data they need.
PlateChecks.Run((name, actual, expected) => Check($"plates: {name}", actual, expected));
string DyesFor(string colour) => string.Join(", ", PlatePlan.DyesFor(colour.Length == 0 ? stains.GetRow(0) : stains.First(s => s.Name.ToString() == colour)).Select(dye => items.GetRow(dye).Name));
foreach (var (colour, expected) in new[] { ("", "Terebinth"), ("Snow White", "Standard Spectrum Dye"), ("Jet Black", "Jet Black Dye, General-purpose Jet Black Dye") })
    Check($"dyes for {(colour.Length == 0 ? "no colour" : colour)}", DyesFor(colour), expected);
Check($"colours without a dye, of {dyeRows.Count}", string.Join(", ", dyeRows.Where(s => PlatePlan.DyesFor(s).Count == 0).Select(s => $"{s.RowId} {s.Name}")), "");
Check("gear that takes more than two dyes", gear.Count(i => i.DyeCount > 2), 0);
Check("the slots of a plate", string.Join(" ", Enum.GetValues<Slot>().Take((int)Slot.Ring + 1)), "MainHand OffHand Head Body Hands Legs Feet Ears Neck Wrists Ring");
Check("the game's words for a saved plate", game.GetExcelSheet<LogMessage>()!.GetRow(4382).Text.ToMacroString(), "Glamour plate <num(lnum1)> saved.");
Check("the quest for dyes", game.GetExcelSheet<Quest>()!.Where(q => q.Name.ToString() == "Color Your World").Any(), true);
var armoire = game.GetExcelSheet<Cabinet>()!.Where(row => row.Item.RowId != 0).ToList();
Check($"items with two places in the armoire, of {armoire.Count}", armoire.GroupBy(row => row.Item.RowId).Count(rows => rows.Count() > 1), 0);

Console.WriteLine(failures == 0 ? "All checks passed" : $"{failures} checks failed");
return failures == 0 ? 0 : 1;

static string Flat(LookPage page) => string.Join("; ", page.Pieces.Select(p => $"{p.Slot}={p.Name}[{string.Join("|", p.Dyes)}]"));
