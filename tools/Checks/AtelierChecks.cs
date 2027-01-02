using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Lumina;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using TailorsErrands.Looks;

/// <summary>The atelier: what there is to wear, making a look, and giving it to others as text.</summary>
internal static class AtelierChecks
{
    public static void Run(GameData game, LookMatcher matcher, Action<string, object?, object?> check)
    {
        var items = game.GetExcelSheet<Item>()!;
        var clock = Stopwatch.StartNew();
        var wardrobe = new Wardrobe(items, items, game.GetExcelSheet<Glasses>()!, game.GetExcelSheet<Ornament>()!, game.GetExcelSheet<ClassJob>()!,
            game.GetExcelSheet<RawRow>(name: "ClassJobCategory")!, game.GetExcelSheet<EquipSlotCategory>()!, game.GetExcelSheet<EquipRaceCategory>()!);
        Console.WriteLine($"     wardrobe with {wardrobe.Count} pieces ready in {clock.ElapsedMilliseconds} ms: {string.Join(", ", Enum.GetValues<Slot>().Select(slot => $"{slot} {wardrobe.Find(new Wish(slot, "", 0, false, Sorting.Newest)).Count}"))}");
        Garments(wardrobe, items, check);
        Making(wardrobe, check);
        Rings(check);
        Texts(game, wardrobe, matcher, check);
    }

    private static void Garments(Wardrobe wardrobe, ExcelSheet<Item> items, Action<string, object?, object?> check)
    {
        string Find(Slot slot, string text, uint job = 0, bool dyeable = false, Sorting sorting = Sorting.Name, int most = 6)
            => string.Join(", ", wardrobe.Find(new Wish(slot, text, job, dyeable, sorting)).Take(most).Select(garment => garment.Name));

        check("a search with words in another order", Find(Slot.Body, "cyclas anchor"), "Anchorite's Cyclas");
        check("a search with signs", Find(Slot.Body, "Anchorite’s CYCLAS"), "Anchorite's Cyclas");
        check("a search in the wrong place", Find(Slot.Head, "anchorite's cyclas"), "");
        check("only signs in a search", wardrobe.Find(new Wish(Slot.Ring, " ' ", 0, false, Sorting.Newest)).Count, wardrobe.Find(new Wish(Slot.Ring, "", 0, false, Sorting.Newest)).Count);
        check("the newest first", IsSorted(wardrobe.Find(new Wish(Slot.Body, "", 0, false, Sorting.Newest)).Select(garment => -(long)garment.Id)), true);
        check("the highest item level first", IsSorted(wardrobe.Find(new Wish(Slot.Body, "", 0, false, Sorting.ItemLevel)).Select(garment => -(long)garment.ItemLevel)), true);
        check("only what takes a dye", wardrobe.Find(new Wish(Slot.Body, "", 0, true, Sorting.Newest)).All(garment => garment.Channels > 0), true);
        check("facewear starts with the first colour", Find(Slot.Facewear, "oval spectacles", sorting: Sorting.Newest, most: 3), "Simple Oval Spectacles, Silver Simple Oval Spectacles, Gold Simple Oval Spectacles");
        check("spectacles that can not be used any more", Find(Slot.FashionAccessory, "spectacles"), "");
        check("accessories", Find(Slot.FashionAccessory, "fat cat"), "Fat Cat Parasol");

        uint Job(string name) => wardrobe.Jobs.First(job => job.Name == name).Id;
        check("jobs", string.Join(" / ", wardrobe.Jobs.GroupBy(job => job.Group).Select(group => string.Join(" ", group.Select(job => job.Name)))),
            "PLD WAR DRK GNB / WHM SCH AST SGE / MNK DRG NIN SAM RPR VPR BST / BRD MCH DNC / BLM SMN RDM PCT BLU / CRP BSM ARM GSM LTW WVR ALC CUL / MIN BTN FSH");
        check("a weapon for its job", $"{Find(Slot.MainHand, "kotetsu", Job("SAM"))}|{Find(Slot.MainHand, "kotetsu", Job("PLD"))}", "Kotetsu|");
        check("a filter for a job leaves facewear alone", wardrobe.Find(new Wish(Slot.Facewear, "", Job("SAM"), false, Sorting.Newest)).Count > 700, true);

        // By rows of ClassJobCategory, with one piece for each.
        var everything = Enum.GetValues<Slot>().SelectMany(slot => wardrobe.Find(new Wish(slot, "", 0, false, Sorting.Newest))).ToList();
        string Who(params int[] rows) => wardrobe.NameOf(wardrobe.JobsFor(rows.Select(row => everything.First(garment => garment.Jobs == row))));
        foreach (var (rows, expected) in new (int[], string)[]
        {
            ([], "Every job"), ([1], "Every job"), ([38], "PLD"), ([76], "DRG RPR"), ([59], "PLD WAR DRK GNB"), ([32], "MIN BTN FSH"), ([33], "Disciple of the Hand"), ([31], "Disciple of Magic"),
            ([34], "Disciples of War or Magic"), ([30], "Disciple of War"), ([1, 30, 76], "DRG RPR"), ([84, 102], "MNK SAM BST"), ([30, 31], ""), ([33, 34], ""),
        })
            check($"who can wear all of {string.Join(" and ", rows)}", Who(rows), expected);

        string Glamour(params (Slot Slot, string Text, string Job)[] worn) => wardrobe.NameOf(wardrobe.JobsForGlamour(worn.Select(one => wardrobe.Find(new Wish(one.Slot, one.Text, Job(one.Job), false, Sorting.Newest))[0])));
        check("clothes of two jobs as a glamour", Glamour((Slot.Body, "", "PLD"), (Slot.Legs, "", "WHM")), "Every job");
        check("with a weapon", Glamour((Slot.Body, "", "WHM"), (Slot.MainHand, "kotetsu", "SAM")), "SAM");

        var (woman, man) = (new Wearer(8, 1), new Wearer(1, 0));
        string Fits(string name) => $"{wardrobe.Fits(Named(wardrobe, name), woman)} {wardrobe.Fits(Named(wardrobe, name), man)}";
        check("clothes for everybody", Fits("Brioso Gilet"), "True True");
        foreach (var (row, expected) in new[] { (2, "False True"), (3, "True False") })
        {
            var some = wardrobe.Find(new Wish(Slot.Body, "", 0, false, Sorting.Newest)).Where(garment => garment.Wearers == row).ToList();
            check($"for one sex only, {some.Count} such as {some[0].Name}", some.All(garment => $"{wardrobe.Fits(garment, woman)} {wardrobe.Fits(garment, man)}" == expected), true);
        }

        foreach (var (name, expected) in new[] { ("Hyuran Tunic", "False True"), ("Hyuran Chemisette", "False False"), ("Viera Chestwrap", "True False"), ("Viera Harness", "False False") })
            check($"the first clothes of a race, {name}", Fits(name), expected);
        check("numbers that do not fit", items.Count(item => item.ClassJobCategory.RowId > 255 || item.EquipRestriction.RowId > 255 || item.EquipSlotCategory.RowId > 255 || item.LevelItem.RowId > ushort.MaxValue), 0);

        static bool IsSorted(IEnumerable<long> numbers) => numbers.Zip(numbers.Skip(1)).All(pair => pair.First <= pair.Second);
    }

    private static void Making(Wardrobe wardrobe, Action<string, object?, object?> check)
    {
        var atelier = new Atelier((kind, id) => wardrobe.Find(kind, id)!.Name) { Wardrobe = wardrobe };
        var changes = 0;
        atelier.Changed += _ => changes++;
        string Now() => string.Join(", ", Spots.Of(atelier.Look.Kept()).Select(placed => $"{placed.Spot} {placed.Piece.Name}{string.Concat(placed.Piece.Dyes.Select(dye => $":{dye}"))}")) + $" ({changes})";
        void Wear(Spot spot, string name) => atelier.Wear(spot, Named(wardrobe, name));

        check("nothing on", $"{Now()} {atelier.Look.Own} {atelier.CanUndo}", " (0) True False");
        Wear(Spot.Body, "Brioso Gilet");
        Wear(Spot.Head, "Weathered Coif (Grey)");
        check("two pieces, in order", Now(), "Head Weathered Coif (Grey), Body Brioso Gilet:0:0 (2)");
        atelier.Dye(Spot.Body, 1, 5);
        atelier.Dye(Spot.Body, 1, 5);
        atelier.Dye(Spot.Body, 2, 7);
        atelier.Dye(Spot.Head, 0, 7);
        atelier.Dye(Spot.Feet, 0, 7);
        check("a dye, and some that can not be", Now(), "Head Weathered Coif (Grey), Body Brioso Gilet:0:5 (3)");
        var one = wardrobe.Find(new Wish(Slot.Body, "", 0, false, Sorting.Newest)).First(garment => garment.Channels == 1);
        atelier.Dye(Spot.Body, 0, 9);
        atelier.Wear(Spot.Body, one);
        check("the next piece gets the dyes", Now(), $"Head Weathered Coif (Grey), Body {one.Name}:9 (5)");
        atelier.Undo();
        check("a step back", Now(), "Head Weathered Coif (Grey), Body Brioso Gilet:9:5 (6)");
        Wear(Spot.Body, "Brioso Gilet");
        check("the same piece again takes it off", Now(), "Head Weathered Coif (Grey) (7)");
        atelier.TakeOff(Spot.Body);
        check("off already", Now(), "Head Weathered Coif (Grey) (7)");
        for (var i = 0; i < 9; i++)
            atelier.Undo();
        check("all the way back", $"{Now()} {atelier.CanUndo}", " (12) False");

        // What covers something else.
        var two = wardrobe.Find(new Wish(Slot.MainHand, "", 0, false, Sorting.Newest)).First(garment => garment.Shape == 13);
        var shield = wardrobe.Find(new Wish(Slot.OffHand, "", 0, false, Sorting.Newest))[0];
        atelier.Wear(Spot.OffHand, shield);
        atelier.Wear(Spot.MainHand, two);
        check("a weapon for two hands", Now(), $"MainHand {two.Name}{string.Concat(Enumerable.Repeat(":0", two.Channels))} (14)");
        atelier.Wear(Spot.OffHand, shield);
        check("a shield after it", Now(), $"OffHand {shield.Name}{string.Concat(Enumerable.Repeat(":0", shield.Channels))} (15)");
        atelier.Begin();
        var robe = wardrobe.Find(new Wish(Slot.Body, "", 0, false, Sorting.Newest)).First(garment => garment.Shape == 19);
        foreach (var (spot, name) in new[] { (Spot.Head, "Oval Spectacles"), (Spot.Hands, "Reaper's Armguards"), (Spot.Legs, "Hemiskin Brais of Maiming"), (Spot.Ears, "Weathered Earrings") })
            Wear(spot, name);
        check($"what {robe.Name} covers", string.Join(", ", atelier.Wear(Spot.Body, robe).Select(piece => piece.Name)), "Oval Spectacles, Reaper's Armguards, Hemiskin Brais of Maiming");

        // Rings say on which hand they are.
        atelier.Begin();
        Wear(Spot.LeftRing, "Weathered Ring");
        check("one ring on the left", Now().Split(" (")[0], "LeftRing Weathered Ring");
        Wear(Spot.RightRing, "Weathered Ring");
        atelier.TakeOff(Spot.LeftRing);
        check("then only the right one", Now().Split(" (")[0], "RightRing Weathered Ring");

        // A look from somewhere else stays the way it is.
        var other = new Look { Title = "A", Author = "B", Link = "C", Pieces = [Piece(wardrobe, "Oval Spectacles"), Piece(wardrobe, "Brioso Gilet", 1, 2), Piece(wardrobe, "Weathered Ring"), Piece(wardrobe, "Weathered Ring")] };
        other.Pieces[0].Removed = true;
        atelier.Open(other);
        check("a copy of a look", $"{atelier.Look.Title} {atelier.Look.Author} {atelier.Look.Link} {atelier.Look.Own} {Now().Split(" (")[0]}", "A B  True Body Brioso Gilet:1:2, RightRing Weathered Ring, LeftRing Weathered Ring");
        check("an exact copy", $"{atelier.CopyOf == other} {atelier.CanUndo}", "True False");
        var copied = atelier.Look;
        atelier.Open(other);
        check("the same look again", atelier.Look == copied, true);
        atelier.Dye(Spot.Body, 0, 8);
        check("not an exact copy any more", atelier.CopyOf, null);
        atelier.TakeOff(Spot.RightRing);
        check("the copy changes", Now().Split(" (")[0], "Body Brioso Gilet:8:2, LeftRing Weathered Ring");
        check("the look it came from does not", $"{string.Join(" ", other.Pieces.Select(piece => piece.Name))} {string.Join(" ", other.Pieces[1].Dyes)} {other.Pieces.Any(piece => piece.LeftHand)}", "Oval Spectacles Brioso Gilet Weathered Ring Weathered Ring 1 2 False");
        var copy = atelier.Look;
        atelier.Begin();
        atelier.Open(copy);
        check("an own look is changed itself", atelier.Look == copy, true);
        copy.Pieces[0].Removed = true;
        Wear(Spot.Body, "Plain Hooded Tunic");
        check("nothing to put back into a place that is taken", copy.Pieces.Count(piece => piece.Slot == Slot.Body), 1);

        atelier.Begin();
        atelier.Copy([new WornPiece(Spot.Body, PieceKind.Gear, Named(wardrobe, "Brioso Gilet").Id, 3, 4), new WornPiece(Spot.Head, PieceKind.Gear, Named(wardrobe, "Oval Spectacles").Id, 3, 4), new WornPiece(Spot.Feet, PieceKind.Gear, 1, 0, 0),
            new WornPiece(Spot.LeftRing, PieceKind.Gear, Named(wardrobe, "Weathered Ring").Id, 0, 0), new WornPiece(Spot.Facewear, PieceKind.Facewear, 2, 0, 0)]);
        check("what somebody wears", Now().Split(" (")[0], "Head Oval Spectacles:3, Body Brioso Gilet:3:4, LeftRing Weathered Ring, Facewear Silver Oval Spectacles");
    }

    private static void Rings(Action<string, object?, object?> check)
    {
        string Hands(params bool[] left) => string.Join(" ", Spots.Of(left.Select((left, i) => new LookPiece { Slot = Slot.Ring, Id = (uint)i, LeftHand = left })).Select(ring => ring.Spot?.ToString() ?? "-"));
        check("a ring that does not say its hand", Hands(false), "RightRing");
        check("a ring for the left hand", Hands(true), "LeftRing");
        check("two rings", $"{Hands(true, false)}, {Hands(false, true)}, {Hands(false, false)}, {Hands(true, true)}", "LeftRing RightRing, RightRing LeftRing, RightRing LeftRing, LeftRing RightRing");
        check("three rings", Hands(false, true, false), "RightRing LeftRing -");
        check("the places of the game", string.Join(" ", Enum.GetValues<Spot>().TakeWhile(spot => spot < Spot.Facewear).Select(Spots.Worn)), "0 1 2 3 4 6 7 8 9 10 11 12");
    }

    private static void Texts(GameData game, Wardrobe wardrobe, LookMatcher matcher, Action<string, object?, object?> check)
    {
        var stains = game.GetExcelSheet<Stain>()!;
        string Dye(uint dye) => stains.GetRow(dye).Name.ToString();
        var look = new Look { Pieces = [Piece(wardrobe, "Weathered Coif (Grey)"), Piece(wardrobe, "Brioso Gilet", 0, 1), Piece(wardrobe, "Hemiskin Brais of Maiming", 10), Piece(wardrobe, "Weathered Ring"), Piece(wardrobe, "Weathered Ring")] };
        look.Pieces[3].LeftHand = true;
        look.Pieces.Add(new LookPiece { Kind = PieceKind.Facewear, Slot = Slot.Facewear, Id = 1, Name = "Simple Oval Spectacles" });
        look.Pieces.Add(new LookPiece { Name = "No Such Piece" });
        var text = LookText.Write("Sunday Best", "Test Tailor", look.Pieces, Dye);
        const string Expected = "Sunday Best\nby Test Tailor\nHead: Weathered Coif (Grey)\nBody: Brioso Gilet, Undyed, Snow White\nLegs: Hemiskin Brais of Maiming, Dalamud Red\nLeft ring: Weathered Ring\nRight ring: Weathered Ring\nFacewear: Simple Oval Spectacles\nOther: No Such Piece";
        check("a look as text", text, Expected);
        var page = LookText.Read(text.Replace("\n", "\r\n") + "\r\n")!;
        check("read again", LookText.Write(page.Title, page.Author, matcher.Match(page, "", DateTime.UnixEpoch).Pieces, Dye), Expected);
        check("only the pieces", LookText.Read("- head : Oval Spectacles\n* BODY: Brioso Gilet,undyed , jet black") is { } some ? $"{some.Title}|{some.Author}|{string.Join("; ", some.Pieces.Select(piece => $"{piece.Slot}={piece.Name}[{string.Join("|", piece.Dyes)}]"))}" : "", "||head=Oval Spectacles[]; BODY=Brioso Gilet[|jet black]");
        check("another text", LookText.Read("Hello\nby somebody\nheadless: yes"), null);
        check("no text", LookText.Read(""), null);
        check("without an author", LookText.Write("A", "", [Piece(wardrobe, "Weathered Ring")], Dye), "A\nRight ring: Weathered Ring");

        // Every piece and every dye has to come back as itself.
        var lost = new List<string>();
        foreach (var slot in Enum.GetValues<Slot>())
        {
            foreach (var garment in wardrobe.Find(new Wish(slot, "", 0, false, Sorting.Name)))
            {
                var piece = new LookPiece { Kind = garment.Kind, Slot = garment.Slot, Id = garment.Id, Name = garment.Name, Dyes = [.. Enumerable.Repeat(1u, garment.Channels)] };
                var back = matcher.Match(LookText.Read(LookText.Write("A", "", [piece], Dye))!, "", DateTime.UnixEpoch).Pieces[0];
                if (back.Kind != piece.Kind || back.Slot != piece.Slot || wardrobe.Find(back.Kind, back.Id)?.Name != garment.Name || !back.Dyes.SequenceEqual(piece.Dyes))
                    lost.Add($"{garment.Slot} {garment.Id} {garment.Name}");
            }
        }

        check($"pieces that do not survive as text, of {wardrobe.Count}", string.Join(", ", lost.Take(8)), "");
        var gilet = Piece(wardrobe, "Brioso Gilet", 0, 0);
        var paled = new List<string>();
        foreach (var stain in stains.Where(stain => stain.RowId != 0 && stain.Name.ByteLength > 0))
        {
            gilet.Dyes[1] = stain.RowId;
            if (matcher.Match(LookText.Read(LookText.Write("A", "", [gilet], Dye))!, "", DateTime.UnixEpoch).Pieces[0].Dyes[1] != stain.RowId)
                paled.Add($"{stain.RowId} {stain.Name}");
        }

        check("dyes that do not survive as text", string.Join(", ", paled), "");
    }

    private static Garment Named(Wardrobe wardrobe, string name)
        => Enum.GetValues<Slot>().Take((int)Slot.Ring + 1).SelectMany(slot => wardrobe.Find(new Wish(slot, name, 0, false, Sorting.Name))).First(garment => garment.Name == name);

    private static LookPiece Piece(Wardrobe wardrobe, string name, params uint[] dyes)
        => Named(wardrobe, name) is var garment ? new LookPiece { Kind = garment.Kind, Slot = garment.Slot, Id = garment.Id, Name = garment.Name, Dyes = [.. dyes] } : new LookPiece();
}
