using System;
using System.Collections.Generic;
using System.Linq;
using TailorsErrands.Looks;
using TailorsErrands.Owned;
using TailorsErrands.Plates;

/// <summary>Putting a look on a glamour plate, with <see cref="PretendPlates"/> in place of the game.</summary>
internal static class PlateChecks
{
    private static long time;

    public static void Run(Action<string, object?, object?> check)
    {
        Plans(check);
        Steps(check);
    }

    private static LookPiece Gear(Slot slot, uint id, params uint[] dyes) => new() { Kind = PieceKind.Gear, Slot = slot, Id = id, Name = $"Piece {id}", Dyes = [.. dyes] };

    private static StoredPiece InDresser(uint place, uint item, byte first = 0, byte second = 0) => new(Storage.GlamourDresser, place, item, new Colours(first, second));

    private static StoredPiece InArmoire(uint place, uint item) => new(Storage.Armoire, place, item, default);

    // Colour 5 is made by 50 and 51, 6 by 60, and 99 takes a colour off. Items from 900 on take one dye, all others two.
    private static IReadOnlyList<uint> DyesFor(byte colour) => colour switch { 0 => [99], 5 => [50, 51], 6 => [60], _ => [] };

    private static int Channels(uint item) => item >= 900 ? 1 : 2;

    private static string Show(PlatePlan plan) => string.Join("; ", new[]
    {
        string.Join(", ", plan.Pieces.Select(piece => $"{piece.Slot}={piece.Piece.Id} {(piece.From is { } from ? $"{from.Storage} {from.Place}" : "stays")}{string.Concat(piece.Dyeings.Select(dye => $" {dye.Channel}:{dye.Dye}/{dye.Item}"))}")),
        plan.NotStored.Count > 0 ? $"without {string.Join(" ", plan.NotStored.Select(piece => piece.Id))}" : "",
        plan.MissingDyes.Count > 0 ? $"no dye {string.Join(" ", plan.MissingDyes.Select(dye => $"{dye.Piece.Id}:{dye.Dye}/{dye.Item}"))}" : "",
        plan.ToClear.Count > 0 ? $"clear {string.Join(" ", plan.ToClear)}" : "",
        plan.IsDone ? "done" : "",
    }.Where(part => part.Length > 0));

    private static void Plans(Action<string, object?, object?> check)
    {
        string Plan(LookPiece[] pieces, StoredPiece[] stored, Dictionary<uint, int>? bag = null, params (int Slot, uint Item, byte First, byte Second)[] plate)
        {
            var content = new PlateSlot[plate.Length > 0 ? 12 : 0];
            foreach (var (slot, item, first, second) in plate)
                content[slot] = new PlateSlot(item, new Colours(first, second));
            return Show(PlatePlan.Of(new Look { Pieces = [.. pieces] }, stored.ToLookup(piece => piece.Item), content, Channels, DyesFor, bag ?? []));
        }

        check("the copy that has the colours", Plan([Gear(Slot.Body, 100, 5, 6)], [InDresser(3, 100), InDresser(7, 100, 5, 6), InDresser(8, 100, 5)]), "3=100 GlamourDresser 7");
        check("the copy that needs fewer dyes", Plan([Gear(Slot.Body, 100, 5, 6)], [InDresser(3, 100), InDresser(8, 100, 5)], new() { [50] = 9, [60] = 9 }), "3=100 GlamourDresser 8 1:6/60");
        check("the dresser before the armoire", Plan([Gear(Slot.Head, 100)], [InArmoire(1, 100), InDresser(9, 100), InDresser(4, 100)]), "2=100 GlamourDresser 4");
        check("one dye for each piece, the first kind first", Plan([Gear(Slot.Body, 100, 5), Gear(Slot.Legs, 101, 5), Gear(Slot.Feet, 102, 5)], [InDresser(0, 100), InDresser(1, 101), InDresser(2, 102)], new() { [51] = 1, [50] = 1 }),
            "3=100 GlamourDresser 0 0:5/50, 5=101 GlamourDresser 1 0:5/51, 6=102 GlamourDresser 2; no dye 102:5/51");
        var several = PlatePlan.Of(new Look { Pieces = [Gear(Slot.Body, 100, 5, 6), Gear(Slot.Legs, 101, 5, 7), Gear(Slot.Feet, 102, 5)] },
            new[] { InDresser(0, 100), InDresser(1, 101), InDresser(2, 102) }.ToLookup(piece => piece.Item), [], Channels, DyesFor, new Dictionary<uint, int> { [51] = 1 });
        check("dyes to use up and to get", $"{string.Join(", ", several.UsedDyes)} and {string.Join(", ", several.LackingDyes)}", "(51, 1) and (60, 1), (51, 2)");
        check("a colour without a dye", Plan([Gear(Slot.Body, 100, 7)], [InDresser(0, 100)]), "3=100 GlamourDresser 0; no dye 100:7/0");
        check("two rings, and one too many", Plan([Gear(Slot.Ring, 100), Gear(Slot.Ring, 101), Gear(Slot.Ring, 102)], [InDresser(0, 100), InDresser(1, 101), InDresser(2, 102)]), "10=100 GlamourDresser 0, 11=101 GlamourDresser 1; without 102");
        check("a colour the page says nothing about", Plan([Gear(Slot.Body, 100)], [InDresser(0, 100, 5, 6)], new() { [99] = 9 }), "3=100 GlamourDresser 0");
        check("undyed on the page", Plan([Gear(Slot.Body, 100, 0, 6)], [InDresser(0, 100, 5, 6)], new() { [99] = 9 }), "3=100 GlamourDresser 0 0:0/99");
        var unknown = Gear(Slot.Body, 100, 0);
        unknown.UnknownDyes.Add("No Such Dye");
        check("a dye the game does not know", Plan([unknown], [InDresser(0, 100, 5)], new() { [99] = 9 }), "3=100 GlamourDresser 0");
        check("a piece that takes one dye", Plan([Gear(Slot.Body, 900, 5, 6)], [InDresser(0, 900)], new() { [50] = 9, [60] = 9 }), "3=900 GlamourDresser 0 0:5/50");
        check("on the plate already, with one of the dyes", Plan([Gear(Slot.Body, 100, 5, 6)], [InDresser(0, 100)], new() { [50] = 9, [60] = 9 }, (3, 100, 5, 0)), "3=100 stays 1:6/60");
        check("on the plate, but not stored any more", Plan([Gear(Slot.Body, 100)], [], null, (3, 100, 0, 0)), "3=100 stays; done");
        check("a copy with the colours instead of the one on the plate", Plan([Gear(Slot.Body, 100, 5)], [InDresser(2, 100, 5)], null, (3, 100, 0, 0)), "3=100 GlamourDresser 2");
        check("something else on the plate", Plan([Gear(Slot.Body, 100)], [InDresser(0, 100)], null, (0, 7, 0, 0), (3, 8, 0, 0)), "3=100 GlamourDresser 0; clear 0");
        check("a piece that is not stored", Plan([Gear(Slot.Body, 100), Gear(Slot.Legs, 101)], [InDresser(0, 100)], null, (5, 7, 0, 0)), "3=100 GlamourDresser 0; without 101; clear 5");
        check("facewear and accessories", Plan([Gear(Slot.Body, 100), new LookPiece { Kind = PieceKind.Facewear, Slot = Slot.Facewear, Id = 100 }, new LookPiece { Kind = PieceKind.FashionAccessory, Slot = Slot.FashionAccessory, Id = 100 }], [InDresser(0, 100)]), "3=100 GlamourDresser 0");
        var unwanted = Gear(Slot.Ring, 101);
        unwanted.Removed = true;
        check("a piece the player removed", Plan([unwanted, Gear(Slot.Ring, 102)], [InDresser(0, 101), InDresser(1, 102)], null, (10, 101, 0, 0), (11, 101, 0, 0)), "10=102 GlamourDresser 1; clear 11");
        check("a piece the game does not know", Plan([Gear(Slot.Body, 100), new LookPiece()], [InDresser(0, 100)]), "3=100 GlamourDresser 0; without 0");
    }

    private static void Steps(Action<string, object?, object?> check)
    {
        var look = new Look { Pieces = [Gear(Slot.Body, 100, 5), Gear(Slot.Legs, 101), Gear(Slot.Ring, 102), Gear(Slot.Ring, 103, 0, 6)] };

        PretendPlates Game()
        {
            var game = new PretendPlates();
            game.InDresser.AddRange([InDresser(11, 100), InDresser(12, 102), InDresser(13, 103)]);
            game.InArmoire.Add(InArmoire(77, 101));
            game.Bag[50] = 2;
            game.Bag[60] = 1;
            return game;
        }

        PlateMaker Maker(PretendPlates game) => new(game, Channels, DyesFor, () => time, _ => { });

        // Until there is something to do for the player, or for ten seconds.
        string Go(PretendPlates game, PlateMaker maker)
        {
            for (var i = 0; i < 100; i++)
            {
                maker.Update();
                if (maker.Step is PlateStep.Saved or PlateStep.Stopped || (maker.Step == PlateStep.Asking && game.Asks))
                    break;
                game.Tick();
                time += 100;
            }

            return maker.Step == PlateStep.Stopped ? $"Stopped: {maker.Problem}" : $"{maker.Step}";
        }

        string Content(PretendPlates game, int plate) => string.Join(" ", game.Saved(plate).Select((slot, at) => (slot, at)).Where(x => x.slot.Item != 0).Select(x => $"{x.at}={x.slot.Item}:{x.slot.Dyes.First}:{x.slot.Dyes.Second}"));

        const string Whole = "3=100:5:0 5=101:0:0 10=102:0:0 11=103:0:6";
        var game = Game();
        game.SetSaved(4, 0, new PlateSlot(7, default));
        var maker = Maker(game);
        maker.Craft(look, 4);
        check("filling a plate", Go(game, maker), "Asking");
        check("what the game is told", string.Join(", ", game.Clicks), "plate 4, put 100 in 3 from GlamourDresser 11, put 101 in 5 from Armoire 77, put 102 in 10 from GlamourDresser 12, put 103 in 11 from GlamourDresser 13, clear 0, dye 3 0:5 with 50, dye 11 1:6 with 60, save");
        check("nothing is saved before the player says yes", Content(game, 4), "0=7:0:0");
        maker.OnSaved(4); // too early to be about this
        game.Answer(true);
        maker.OnSaved(3);
        check("a yes is not enough", Go(game, maker), "Stopped: The game did not say that it saved it. Look at the plate in the game's window.");
        maker.OnSaved(3);
        check("the game saves another plate", maker.Step, PlateStep.Stopped);
        maker.OnSaved(4);
        check("the game says so a little late", maker.Step, PlateStep.Saved);
        check("the plate", Content(game, 4), Whole);
        check("dyes left", $"{game.Bag[50]} {game.Bag[60]}", "1 0");
        maker.Reset();
        check("nothing left to do", $"{maker.Step}, {Show(maker.PlanFor(look, 4)!)}", "Idle, 3=100 stays, 5=101 stays, 10=102 stays, 11=103 stays; done");

        game = Game();
        maker = Maker(game);
        maker.Craft(look, 0);
        Go(game, maker);
        game.Answer(false);
        check("the player says no", Go(game, maker), "Stopped: The pieces are still in the game's window. You can change and save them there, or try again.");
        check("a no saves nothing", $"{Content(game, 0)}{game.Bag[50]}", "2");
        game.Clicks.Clear();
        maker.Craft(look, 0);
        check("another try after a no", $"{Go(game, maker)}: {string.Join(", ", game.Clicks)}", "Asking: save");
        game.Answer(true);
        maker.OnSaved(0); // before the plugin sees that the question is gone
        check("saved after all", $"{Go(game, maker)} {Content(game, 0)}", $"Saved {Whole}");

        game = Game();
        maker = Maker(game);
        maker.Craft(look, 0);
        Go(game, maker);
        game.Answer(false);
        Go(game, maker);
        maker.OnSaved(0);
        check("saved in the game's window after a no", maker.Step, PlateStep.Saved);

        game = Game();
        maker = Maker(game);
        game.Put(0, InDresser(1, 7));
        game.Clicks.Clear();
        maker.Craft(look, 4);
        check("changes on another plate", $"{Go(game, maker)}: {string.Join(", ", game.Clicks)}", "Asking: plate 4");
        game.Answer(false);
        check("the player keeps them", $"{Go(game, maker)} {game.Current[0].Item}", "Stopped: Plate 1 still has changes in the game's window that are not saved. 7");
        maker.Craft(look, 4);
        Go(game, maker);
        game.Answer(true);
        check("the player discards them", $"{Go(game, maker)} {game.Selected} {game.Clicks[^1]}", "Asking 4 save");

        game = Game();
        maker = Maker(game);
        game.Put(0, InDresser(1, 7));
        maker.Craft(look, 0);
        Go(game, maker);
        game.Answer(true);
        Go(game, maker);
        game.Answer(true);
        maker.Update();
        maker.OnSaved(0);
        check("changes on the same plate do not get in the look", $"{Go(game, maker)} {Content(game, 0)}", $"Saved {Whole}");

        game = Game();
        game.Refused.Add(102);
        maker = Maker(game);
        maker.Craft(look, 2);
        check("a piece for another race", $"{Go(game, maker)} {game.Clicks.Contains("save")}", "Stopped: The game does not let your character use this piece: Piece 102. The others are in the game's window. False");

        game = Game();
        game.ArmoireLoaded = false;
        maker = Maker(game);
        maker.Craft(look, 2);
        check("the armoire comes first", $"{Go(game, maker)} {game.Clicks[0]}", "Asking open armoire");
        game = Game();
        game.ArmoireLoaded = false;
        game.OnArmoireLoaded = game.InArmoire.Clear;
        maker = Maker(game);
        maker.Craft(look, 2);
        check("a piece that left the armoire", $"{Go(game, maker)} {string.Join(", ", game.Clicks)}", "Stopped: Some of the pieces are no longer in the glamour dresser or the armoire. open armoire, plate 2");

        game = Game();
        maker = Maker(game);
        maker.Craft(look, 2);
        Go(game, maker);
        game.State = PlateWindowState.Closed;
        check("the window closes", Go(game, maker), "Stopped: The glamour plates were closed before it was saved.");
        game = Game();
        maker = Maker(game);
        maker.Craft(look, 2);
        Go(game, maker);
        game.Answer(true);
        maker.Update();
        game.State = PlateWindowState.Closed;
        check("the window closes after a yes", Go(game, maker), "Stopped: The game closed the glamour plates and did not say that it saved this one. Open them again to see what is on it.");

        game = Game();
        game.SilentAboutQuestions = true;
        maker = Maker(game);
        maker.Craft(look, 2);
        check("the game does not ask", Go(game, maker), "Stopped: The game did not ask whether to save it. The pieces are in the game's window.");

        game = Game();
        game.InDresser.RemoveAll(piece => piece.Item == 102);
        maker = Maker(game);
        maker.Craft(look, 2);
        Go(game, maker);
        game.Answer(true);
        maker.Update();
        maker.OnSaved(2);
        check("a look without one of its pieces", $"{Go(game, maker)} {Content(game, 2)}, without {maker.Plan!.NotStored.Single().Name}", "Saved 3=100:5:0 5=101:0:0 11=103:0:6, without Piece 102");

        game = Game();
        game.State = PlateWindowState.Closed;
        maker = Maker(game);
        maker.Craft(look, 2);
        maker.OpenPlates();
        maker.Update();
        check("nothing happens without the dresser", $"{maker.Step} {game.Clicks.Count} {maker.PlanFor(look, null) == null}", "Idle 0 True");
        game.State = PlateWindowState.Dresser;
        maker.OpenPlates();
        maker.Update();
        maker.Update();
        check("the plates open once", $"{string.Join(", ", game.Clicks)}, {maker.Game}", "open plates, Plates");
        maker.Craft(look, 20);
        check("there is no plate 21", maker.Step, PlateStep.Idle);

        game = Game();
        game.SetSaved(7, 3, new PlateSlot(100, new Colours(5, 0)));
        maker = Maker(game);
        var plans = maker.PlansFor(new Look { Pieces = [look.Pieces[0]] }, Enumerable.Range(0, PlateMaker.Plates).Select(plate => (int?)plate));
        check("plates that have the look", string.Join(" ", plans.Select((plan, plate) => (plan, plate)).Where(x => x.plan.IsDone).Select(x => x.plate)), "7");
    }
}
