using System;
using System.Collections.Generic;
using System.Linq;
using Lumina;
using Lumina.Excel.Sheets;
using TailorsErrands.Automation;
using Action = System.Action;

/// <summary>Errands that the plugin runs by itself. The game and the other plugins are pretended, see <see cref="PretendBoard"/>, so nobody buys anything here.</summary>
internal static class AutomationChecks
{
    private const uint Here = 63, Near = 65, Far = 406;
    private const long Moment = 100; // milliseconds

    public static void Run(GameData game, Action<string, object?, object?> check)
    {
        Steps(check);
        Prices(game, check);
        Shopping(check);
        OtherWorlds(check);
        Cities(game, check);
        Duties(game, check);
        Farming(check);
    }

    // How a job is run, whatever it is about.
    private static void Steps(Action<string, object?, object?> check)
    {
        long now = 0;
        var said = new List<string>();
        var runner = new Runner(() => now, _ => { }, said.Add);
        void Pass(long time)
        {
            for (var end = now + time; now < end; now += Moment)
                runner.Update();
        }

        var ready = false;
        var job = new Chore(() => [new Wait(() => ready, "It took too long."), new Wait(() => false, Patience: 1_000), new Wait(() => true)]);
        check("it begins", $"{runner.Start(job)} {runner.State} {runner.Start(new Chore(() => []))} {runner.Job == job}", "True Working False True");
        Pass(1_000);
        check("it waits", $"{job.Steps} {job.Ended}", "1 0");
        ready = true;
        Pass(Moment);
        check("it goes on", job.Steps, 2);
        Pass(900);
        check("with patience", job.Steps, 2);
        job.Goals[0].Got = 1;
        Pass(1_000);
        check("it is done", $"{runner.State} {runner.Problem} {job.Ended} {string.Join("|", said)}", "Done  1 Chore: You have everything.");
        runner.Reset();
        check("and forgotten", $"{runner.State} {runner.Job}", "Idle ");

        string Fate(Chore chore, Action? during = null)
        {
            said.Clear();
            runner.Start(chore);
            Pass(500);
            during?.Invoke();
            Pass(10_000);
            return $"{runner.State}: {runner.Problem} ended {chore.Ended}, told {said.Count}";
        }

        check("something takes too long", Fate(new Chore(() => [new Wait(() => false, "It took too long.")])), "Stopped: It took too long. ended 1, told 1");
        check("something is missing in the end", Fate(new Chore(() => [])), "Stopped: Not everything worked out. ended 1, told 1");
        check("the player stops it", Fate(new Chore(() => [new Wait(() => false, Patience: long.MaxValue)]), () => runner.Stop()), "Stopped: You stopped it. ended 1, told 0");
        check("a mistake", Fate(new Chore(() => throw new InvalidOperationException("A bug"))), "Stopped: Something went wrong. The game or another plugin may have been updated. ended 1, told 1");
        check("something is in the way all the time", Fate(new Chore(() => [new Wait(() => false, Patience: long.MaxValue)]) { Trouble = "It rains." }), "Stopped: It rains. ended 1, told 1");
        runner.Reset();
        runner.Stop();
        runner.Hear(1);
        check("nothing to stop", $"{runner.State}", "Idle");
    }

    // The number in the question before something is bought. The words are from the game.
    private static void Prices(GameData game, Action<string, object?, object?> check)
    {
        check("a price in English", ShoppingTrip.LargestNumber("Purchase 1 Brioso Gilet for 105,342 gil (5,016 fee included)?"), 105_342L);
        check("in German", ShoppingTrip.LargestNumber("1 Brioso-Gilet für 105.342 Gil (inklusive 5.016 Gil Steuern) kaufen?"), 105_342L);
        check("in French", ShoppingTrip.LargestNumber("Acheter 1 gilet pour 1\u00A0105\u00A0342 gils (taxe de 5\u00A0016 gils incluse) ?"), 1_105_342L);
        check("in Japanese", ShoppingTrip.LargestNumber("ブリオーソジレ1個を105,342ギル（手数料5,016ギル込）で購入します。よろしいですか？"), 105_342L);
        check("many for little", ShoppingTrip.LargestNumber("Purchase 99 Pots of Dye for 207 gil (9 fee included)?"), 207L);
        check("without a number", ShoppingTrip.LargestNumber("Proceed with the transaction?"), -1L);
        check("more than a number can hold", ShoppingTrip.LargestNumber("For 99999999999999999999999 gil?"), -1L);
        var question = game.GetExcelSheet<Addon>()!.GetRow(11513).Text.ExtractText();
        check("the game still asks about a price", question.Contains("gil", StringComparison.Ordinal) && question.Contains('?'), true);
    }

    private static void Shopping(Action<string, object?, object?> check)
    {
        var trip = new Trip();
        trip.Board.Sell(Here, 7, (1, 1, 1_050), (2, 1, 999), (3, 1, 2_000));
        check("the cheapest one", trip.Buy((7, 1, Here, 1_100)), "Done: 1x7 Bought for 999 gil");
        check("what it clicks", trip.Clicks, "open, search 7, choose 7, take 2, yes, close");
        check("what it pays, and what it learns", $"{trip.Me.Gil} {string.Join(" ", trip.Learned)} {trip.Hushed}", "999001 (7, 999) True False");

        trip = new Trip();
        trip.Board.IsNear = false;
        trip.Board.Sell(Here, 7, (1, 1, 500));
        check("it walks to the board", $"{trip.Buy((7, 1, Here, 500))} / {trip.Clicks}", "Done: 1x7 Bought for 500 gil / go to board, open, search 7, choose 7, take 1, yes, close");
        trip = new Trip { Board = { IsNear = false }, Traveller = { IsThere = false } };
        check("nobody who walks", trip.Buy((7, 1, Here, 500)), $"Stopped: {ShoppingTrip.NoTraveller} 0x7");
        trip = new Trip { Board = { IsNear = false }, Traveller = { Blocked = { [0] = "No route." } } };
        check("no way to a board", trip.Buy((7, 1, Here, 500)), "Stopped: Did not get to a market board. No route. 0x7");
        trip = new Trip { Board = { IsStuck = true } };
        check("it does not open", $"{trip.Buy((7, 1, Here, 500))} / {trip.Clicks}", "Stopped: The market board did not open. 0x7 / open, go to board, open, go to board, open");

        trip = new Trip();
        trip.Board.Sell(Here, 7, (1, 1, 1_101));
        trip.Board.Sell(Here, 8, (2, 1, 10));
        check("too dear, but the other one is not", trip.Buy((7, 1, Here, 1_100), (8, 1, Here, 10)), "Stopped: Not everything worked out. 0x7 It costs 1,101 gil now. You agreed to 1,100 gil., 1x8 Bought for 10 gil");
        check("it does not touch the dear one", $"{trip.Clicks} {string.Join(" ", trip.Learned)}", "open, search 7, choose 7, search 8, choose 8, take 2, yes, close (7, 1101) (8, 10)");

        trip = new Trip();
        trip.Board.Sell(Here, 7, (1, 1, 500), (2, 1, 510), (3, 1, 900));
        trip.Board.Refusals[1] = 387;
        check("somebody was faster", $"{trip.Buy((7, 1, Here, 550))} / {trip.Clicks}", "Done: 1x7 Bought for 510 gil / open, search 7, choose 7, take 1, yes, search 7, choose 7, take 2, yes, close");
        trip = new Trip();
        trip.Board.Sell(Here, 7, (1, 1, 500), (2, 1, 900));
        trip.Board.Refusals[1] = 387;
        check("and the next one is too dear", trip.Buy((7, 1, Here, 550)), "Stopped: Not everything worked out. 0x7 It costs 900 gil now. You agreed to 550 gil.");
        trip = new Trip();
        trip.Board.Sell(Here, 7, [.. Enumerable.Range(1, 9).Select(id => ((ulong)id, 1u, 500L))]);
        for (ulong id = 1; id < 10; id++)
            trip.Board.Refusals[id] = 387;
        check("it does not try forever", $"{trip.Buy((7, 1, Here, 550))} {trip.Board.Clicks.Count(click => click.StartsWith("take", StringComparison.Ordinal))}", "Stopped: Not everything worked out. 0x7 The game did not sell it. 5");
        trip = new Trip();
        trip.Board.Sell(Here, 7, (1, 1, 500), (2, 1, 510));
        trip.Board.Silent.Add(1);
        check("the game does not ask", trip.Buy((7, 1, Here, 550)), "Done: 1x7 Bought for 510 gil");
        trip = new Trip();
        check("nobody sells one", $"{trip.Buy((7, 1, Here, 500))} {string.Join(" ", trip.Learned)}", "Stopped: Not everything worked out. 0x7 Nobody sells one here right now. (7, 0)");

        foreach (var (message, problem) in new[] { (388u, "Your bags are full."), (1681u, "Your bags are full."), (1682u, "You do not have enough gil."), (4249u, "The game does not let this character buy on the market board.") })
        {
            trip = new Trip();
            trip.Board.Sell(Here, 7, (1, 1, 500));
            trip.Board.Sell(Here, 8, (2, 1, 500));
            trip.Board.Refusals[1] = message;
            check($"message {message}", $"{trip.Buy((7, 1, Here, 500), (8, 1, Here, 500))} {trip.Board.Clicks.Contains("search 8")}", $"Stopped: {problem} 0x7, 0x8 False");
        }

        trip = new Trip { Me = { Gil = 499 } };
        trip.Board.Sell(Here, 7, (1, 1, 500));
        check("not enough gil", $"{trip.Buy((7, 1, Here, 500))} / {trip.Clicks}", "Stopped: You do not have enough gil. 0x7 / open, search 7, choose 7, close");
        trip = new Trip { Me = { Room = 0 } };
        trip.Board.Sell(Here, 7, (1, 1, 500));
        check("no room", trip.Buy((7, 1, Here, 500)), "Stopped: Your bags are full. 0x7");
        trip = new Trip();
        trip.Board.Sell(Here, 7, (1, 1, 500));
        trip.Board.Refusals[1] = 389;
        check("only one of it", trip.Buy((7, 1, Here, 500)), "Stopped: Not everything worked out. 0x7 You can only have one of it.");

        trip = new Trip { Board = { Warnings = { [7] = Subject.NotNow, [8] = Subject.NoUse } } };
        trip.Board.Sell(Here, 7, (1, 1, 500));
        trip.Board.Sell(Here, 8, (2, 1, 500));
        check("for another job, and for nobody", trip.Buy((7, 1, Here, 500), (8, 1, Here, 500)), "Stopped: Not everything worked out. 1x7 Bought for 500 gil, 0x8 Not bought, because your character can never use it.");
        check("what it answers", trip.Clicks, "open, search 7, choose 7, take 1, yes, tick, yes, search 8, choose 8, take 2, yes, no, close");
        trip = new Trip { Board = { EarlyWarnings = { [7] = Subject.NotNow }, Warnings = { [7] = Subject.NotNow } } };
        trip.Board.Sell(Here, 7, (1, 1, 500));
        check("a warning before the price, too", $"{trip.Buy((7, 1, Here, 500))} / {trip.Clicks}", "Done: 1x7 Bought for 500 gil / open, search 7, choose 7, take 1, yes, yes, tick, yes, close");
        trip = new Trip { Board = { Warnings = { [7] = Subject.Other } } };
        trip.Board.Sell(Here, 7, (1, 1, 500));
        check("something unknown after the price", $"{trip.Buy((7, 1, Here, 500))} / {trip.Clicks} {trip.Me.Gil}", "Stopped: The game asks something else than expected. Please answer it yourself. 0x7 / open, search 7, choose 7, take 1, yes, close 1000000");
        trip = new Trip { Board = { Warnings = { [7] = Subject.NotNow }, IsBroken = true } };
        trip.Board.Sell(Here, 7, (1, 1, 500));
        check("the box does not work", $"{trip.Buy((7, 1, Here, 500))} {trip.Me.Gil}", "Stopped: The game did not take the tick in its question. 0x7 1000000");
        trip = new Trip { Board = { Warnings = { [7] = Subject.NotNow }, IsAnswered = true } };
        trip.Board.Sell(Here, 7, (1, 1, 500));
        check("another plugin answers the warning, too", $"{trip.Buy((7, 1, Here, 500))} {trip.Me.Gil}", "Done: 1x7 Bought for 500 gil 999500");
        trip = new Trip { Board = { Surprise = 1 } };
        trip.Board.Sell(Here, 7, (1, 1, 500));
        check("another price in the question", $"{trip.Buy((7, 1, Here, 900))} / {trip.Clicks} {trip.Me.Gil}", "Stopped: The game asks something else than expected. Please answer it yourself. 0x7 / open, search 7, choose 7, take 1, close 1000000");
        trip = new Trip { Board = { IsAnswered = true } };
        trip.Board.Sell(Here, 7, (1, 1, 500), (2, 1, 500));
        check("another plugin says yes first", $"{trip.Buy((7, 1, Here, 500))} {trip.Me.Bags[7]} {trip.Me.Gil}", "Done: 1x7 Bought for 500 gil 1 999500");

        trip = new Trip();
        trip.Board.Sell(Here, 7, (1, 3, 330), (2, 1, 105), (3, 1, 120), (4, 99, 990));
        check("two of four offers", $"{trip.Buy((7, 2, Here, 230))} {string.Join(" ", trip.Learned)}", "Done: 2x7 Bought for 225 gil (7, 105) (7, 120)");
        trip = new Trip();
        trip.Board.Sell(Here, 7, (1, 3, 330), (2, 1, 105), (3, 1, 120));
        check("a stack that is cheaper than one by one", $"{trip.Buy((7, 4, Here, 460))} {trip.Me.Bags[7]}", "Done: 4x7 Bought for 435 gil 4");
        trip = new Trip();
        trip.Board.Sell(Here, 7, (1, 1, 100), (2, 1, 300));
        check("only one of the two is cheap", trip.Buy((7, 2, Here, 220)), "Stopped: Not everything worked out. 1x7 1 bought for 100 gil. It costs 300 gil now. You agreed to 120 gil.");

        trip = new Trip();
        trip.Board.Sell(Here, 7, (1, 1, 500));
        check("somebody closes the board", trip.Buy(() => trip.Board.Clicks.Contains("search 7"), () => trip.Board.Close(), (7, 1, Here, 500)), "Stopped: The market board was closed. 0x7");
        trip = new Trip { Me = { IsInDuty = true } };
        check("in a duty", $"{trip.Buy((7, 1, Here, 500))} / {trip.Clicks}", "Stopped: You are in a duty at the moment. 0x7 / ");
    }

    private static void OtherWorlds(Action<string, object?, object?> check)
    {
        Trip Sold()
        {
            var trip = new Trip();
            trip.Board.Sell(Here, 7, (1, 1, 500));
            trip.Board.Sell(Near, 8, (2, 1, 600));
            trip.Board.Sell(Near, 9, (3, 1, 700));
            trip.Board.Sell(Far, 10, (4, 1, 800));
            return trip;
        }

        var trip = Sold();
        check("world by world, and back", trip.Buy((8, 1, Near, 600), (7, 1, Here, 500), (10, 1, Far, 800), (9, 1, Near, 700)), "Done: 1x8 Bought for 600 gil, 1x7 Bought for 500 gil, 1x10 Bought for 800 gil, 1x9 Bought for 700 gil");
        check("the way", $"{string.Join(", ", trip.Board.Clicks.Where(click => click.StartsWith("go", StringComparison.Ordinal) || click.StartsWith("take", StringComparison.Ordinal)))} {trip.Me.World}",
            "take 1, go to 65, go to board, take 2, take 3, go to 406, go to board, take 4, go to 63 63");
        trip = Sold();
        trip.Traveller.Blocked[Near] = "World Visit is closed.";
        check("one world is closed", trip.Buy((8, 1, Near, 600), (10, 1, Far, 800)), "Stopped: Not everything worked out. 0x8 Could not get to World 65. World Visit is closed., 1x10 Bought for 800 gil");
        trip = Sold();
        trip.Traveller.IsThere = false;
        check("nobody who travels", trip.Buy((7, 1, Here, 500), (8, 1, Near, 600)), "Stopped: Not everything worked out. 1x7 Bought for 500 gil, 0x8 Could not get to World 65.");
        trip = Sold();
        trip.Traveller.Blocked[Here] = "World Visit is closed.";
        check("no way back", trip.Buy((8, 1, Near, 600)), "Stopped: The shopping is done. The way back to World 63 did not work out. World Visit is closed. 1x8 Bought for 600 gil");
        trip = Sold();
        trip.Me.Gil = 650;
        check("the money runs out, but it comes home", $"{trip.Buy((8, 1, Near, 600), (9, 1, Near, 700), (10, 1, Far, 800))} {trip.Me.World}", "Stopped: You do not have enough gil. 1x8 Bought for 600 gil, 0x9, 0x10 63");
        trip = Sold();
        trip.Traveller.IsInterrupted = true;
        check("the player takes over", $"{trip.Buy((8, 1, Near, 600), (10, 1, Far, 800))} / {trip.Clicks}", "Stopped: The trip was stopped on the way. 0x8, 0x10 / go to 65");
        trip = Sold();
        check("the player stops it", $"{trip.Buy(() => trip.Traveller.IsOnTheWay, () => trip.Runner.Stop(), (8, 1, Near, 600))} / {trip.Clicks} {trip.Hushed}", "Stopped: You stopped it. 0x8 / go to 65, stop walking True False");
        trip = Sold();
        check("another character", $"{trip.Buy(() => trip.Traveller.IsOnTheWay, () => trip.Me.Character = 2, (8, 1, Near, 600))} / {trip.Clicks}", "Stopped: You changed to another character. 0x8 / go to 65, stop walking");

        var crew = new Crew(trip.Me, trip.Traveller, trip.Board, new PretendHelper(trip.Me), new PretendShopper(trip.Me), new PretendQuests(trip.Me), new PretendMarket(), _ => null, world => $"World {world}", _ => null, _ => { }, _ => { }, _ => { });
        trip.Board.IsNear = true;
        check("able to shop", crew.ObstacleToShopping([Here, Near]), "");
        trip.Traveller.IsThere = false;
        check("at a board, but nobody who travels", $"{crew.ObstacleToShopping([Here, Near])}|{crew.ObstacleToShopping([Near])}", "|Only the plugin MappingTheRealm can take you to another world, and it is not running.");
        trip.Board.IsNear = false;
        check("no board, and nobody who walks", crew.ObstacleToShopping([Here, Near]), ShoppingTrip.NoTraveller);
    }

    // The places where MappingTheRealm knows a market board.
    private static void Cities(GameData game, Action<string, object?, object?> check)
    {
        uint[] boards = [129, 131, 133, 339, 340, 341, 419, 628, 641, 819, 962, 979];
        foreach (var (here, name, expected) in new[]
        {
            (178u, "the inn of Ul'dah", true), (130u, "the other part of Ul'dah", true), (131u, "Ul'dah", true), (128u, "the upper decks", true), (179u, "the inn of Gridania", true), (418u, "Foundation", true),
            (629u, "the inn of Kugane", true), (843u, "the Pendants", true), (339u, "Mist", true), (134u, "Middle La Noscea", false), (140u, "Western Thanalan", false), (759u, "the Doman Enclave", false),
            (478u, "Idyllshire", false), (0u, "nowhere", false),
        })
            check($"a market board in {name}", Towns.HasOne(game.GetExcelSheet<TerritoryType>()!, here, boards), expected);
    }

    private static void Duties(GameData game, Action<string, object?, object?> check)
    {
        var all = game.GetExcelSheet<ContentFinderCondition>()!.Select(duty => DutyFacts.Read(game, duty.RowId)).OfType<DutyFacts>().ToList();
        check("duties with the game's characters", all.Count(duty => duty.HasNpcs), 76);
        string Facts(string name) => game.GetExcelSheet<ContentFinderCondition>()!.Where(duty => duty.Name.ExtractText().Equals(name, StringComparison.OrdinalIgnoreCase)).Select(duty => DutyFacts.Read(game, duty.RowId)).FirstOrDefault()
            is { } found ? $"{found.Kind} {found.Level}/{found.ItemLevel} for {found.Party}{(found.HasNpcs ? " NPCs" : "")}{(found.IsOpen ? " open" : "")}" : "nothing";
        check("an old dungeon", Facts("Sastasha"), "Dungeon 15/0 for 4 NPCs open");
        check("a dungeon of this expansion", Facts("Ihuykatumu"), "Dungeon 91/630 for 4 NPCs");
        check("an old trial", Facts("The Bowl of Embers (Extreme)"), "Trial 50/70 for 8 open");
        check("an alliance raid", Facts("The Labyrinth of the Ancients"), "Raid 50/50 for 24 open");
        check("no duty for a farm", Facts("The Palace of the Dead (Floors 1-10)"), "nothing");

        var dungeon = new DutyFacts(4, 1036, DutyKind.Dungeon, 15, 0, 4, true, true);
        var raid = dungeon with { Kind = DutyKind.Raid, Party = 24, HasNpcs = false, IsOpen = false };
        var me = new PretendAdventurer();
        string Ways(DutyFacts duty) => string.Join(" | ", Enum.GetValues<Company>().Select(with => duty.Obstacle(with, me)));
        check("alone at level 100", Ways(dungeon), " |  | You need a full party of 4 first.");
        me.Party = 3;
        check("with two friends", Ways(dungeon), "Leave your party first. |  | You need a full party of 4 first, and are 3.");
        me.Party = 4;
        check("with three friends", Ways(dungeon), "Leave your party first. |  | ");
        (me.Party, me.Level) = (1, 14);
        check("too early", Ways(dungeon), string.Join(" | ", Enumerable.Repeat("Your job has to be level 15. It is level 14.", 3)));
        me.Level = 0;
        check("with a hammer", Ways(dungeon), string.Join(" | ", Enumerable.Repeat("Change to a job that fights first.", 3)));
        me.Level = 100;
        check("nothing works", Ways(raid), "This duty has no Duty Support. | This duty does not allow it. | This duty is for more than one party.");
    }

    private static void Farming(Action<string, object?, object?> check)
    {
        var farm = new Farm { Helper = { Loot = run => run switch { 1 => [7], 3 => [8], _ => [] } } };
        check("until everything is there", farm.Play(Company.Npcs, (7, 1), (8, 1)), "Done: 1x7 Came in run 1, 1x8 Came in run 3");
        check("as often as it takes", $"{string.Join(", ", farm.Helper.Clicks)}; {string.Join(" ", farm.Me.Rolls)}", "4 Npcs, 4 Npcs, 4 Npcs; 7 8");
        farm = new Farm { Helper = { Loot = _ => [7] }, Me = { Bags = { [7] = 5 } } };
        check("two more of something", $"{farm.Play(Company.Alone, (7, 2))} {farm.Me.Bags[7]}", "Done: 2x7 Came in run 2 7");

        farm = new Farm();
        farm.Helper.Loot = run => run == 1 ? [7] : [];
        farm.Helper.After = run => farm.Me.Party = run == 2 ? 3 : 4;
        farm.Me.Party = 4;
        check("a friend goes to bed", $"{farm.Play(Company.Party, (7, 1), (8, 1))} {farm.Helper.Runs}", "Stopped: You need a full party of 4 first, and are 3. 1x7 Came in run 1, 0x8 2");
        farm = new Farm();
        farm.Helper.After = run => farm.Me.Room = (uint)(8 - (2 * run));
        check("the bags fill up", $"{farm.Play(Company.Alone, (7, 1))} {farm.Helper.Runs}", "Stopped: Your bags are almost full. The duty brings more things than the one you want. 0x7 2");

        farm = new Farm { Helper = { Loot = _ => [7] }, Me = { Condition = 12 } };
        check("worn gear", $"{farm.Play(Company.Alone, (7, 1))} / {string.Join(", ", farm.Helper.Clicks)}", "Done: 1x7 Came in run 1 / repair, 4 Alone");
        farm = new Farm { Helper = { CanRepair = false }, Me = { Condition = 12 } };
        check("nobody repairs it", farm.Play(Company.Alone, (7, 1)), "Stopped: Your gear is almost broken, and AutoDuty did not get it repaired. Repair it before you go on. 0x7");

        farm = new Farm { Helper = { StopsAt = 2 } };
        check("it does not get in", $"{farm.Play(Company.Npcs, (7, 1))} / {string.Join(", ", farm.Helper.Clicks)}", "Stopped: AutoDuty gave up before the duty began. It needs item level 30. 0x7 / 4 Npcs, stop");
        farm = new Farm { Helper = { StopsAt = 4 } };
        check("it stops in the middle", $"{farm.Play(Company.Alone, (7, 1))} / {string.Join(", ", farm.Helper.Clicks)}", "Stopped: AutoDuty stopped in the middle of the duty. 0x7 / 4 Alone, stop");
        farm = new Farm { Me = { DutiesDone = 3 } };
        check("the player leaves early", $"{farm.Play(farm.IsPlaying, () => farm.Me.IsInDuty = false, Company.Alone, (7, 1))} / {string.Join(", ", farm.Helper.Clicks)}", "Stopped: The duty was left before it was over. 0x7 / 4 Alone, stop");
        farm = new Farm();
        check("the player stops AutoDuty and leaves", $"{farm.Play(farm.IsPlaying, () => { farm.Helper.Quit(); farm.Me.IsInDuty = false; }, Company.Alone, (7, 1))} / {string.Join(", ", farm.Helper.Clicks)}", "Stopped: The duty was left before it was over. 0x7 / 4 Alone, stop");
        farm = new Farm { Helper = { Loot = _ => [7] } };
        check("the player leaves with what they came for", $"{farm.Play(() => farm.Me.Bags.ContainsKey(7), () => farm.Me.IsInDuty = false, Company.Alone, (7, 1))} / {string.Join(", ", farm.Helper.Clicks)}", "Done: 1x7 Came in run 1 / 4 Alone");
        farm = new Farm { Helper = { Loot = run => run == 2 ? [7] : [], HasLoading = true } };
        check("a loading screen in the duty", $"{farm.Play(Company.Alone, (7, 1))} / {string.Join(", ", farm.Helper.Clicks)}", "Done: 1x7 Came in run 2 / 4 Alone, 4 Alone");
        farm = new Farm { Helper = { IsWilling = false } };
        check("it does not want to", farm.Play(Company.Alone, (7, 1)), "Stopped: AutoDuty did not take on this duty. 0x7");
        farm = new Farm { Helper = { Obstacle = "AutoDuty is busy with something else." } };
        check("it is busy for somebody else", $"{farm.Play(Company.Alone, (7, 1))} / {string.Join(", ", farm.Helper.Clicks)}", "Stopped: AutoDuty is busy with something else. 0x7 / ");
        farm = new Farm();
        farm.Helper.After = run => farm.Helper.IsThere = run < 2;
        check("it is switched off", $"{farm.Play(Company.Alone, (7, 1))} {farm.Helper.Runs}", "Stopped: The plugin AutoDuty is not running any more. 0x7 2");
        farm = new Farm { Me = { IsInDuty = true } };
        check("already in a duty", $"{farm.Play(Company.Alone, (7, 1))} / {string.Join(", ", farm.Helper.Clicks)}", "Stopped: You are in a duty at the moment. 0x7 / ");

        farm = new Farm();
        check("the player stops it", $"{farm.Play(() => farm.Me.IsInDuty, () => farm.Runner.Stop(), Company.Alone, (7, 1))} / {string.Join(", ", farm.Helper.Clicks)}", "Stopped: You stopped it. 0x7 / 4 Alone, stop");
        farm = new Farm { Helper = { Loot = run => run == 1 ? [7] : [8] }, Me = { Bags = { [7] = 1 } } };
        farm.Helper.After = run =>
        {
            if (run == 1)
                farm.Me.Bags.Clear(); // as if it was not loaded
        };
        check("a loading screen takes nothing away", farm.Play(Company.Alone, (7, 1), (8, 1)), "Done: 1x7 Came in run 1, 1x8 Came in run 2");
    }

    /// <summary>A job that does what a check says.</summary>
    private sealed class Chore(Func<Wait[]> steps) : IJob
    {
        public int Steps { get; private set; }

        public int Ended { get; private set; }

        public string Trouble { get; init; } = string.Empty;

        public string Title => "Chore";

        public string Doing => $"Step {this.Steps}";

        public IReadOnlyList<Goal> Goals { get; } = [new Goal(1, 1)];

        public IEnumerable<Wait> Work()
        {
            foreach (var step in steps())
            {
                this.Steps++;
                yield return step;
            }
        }

        public void Watch()
        {
            if (this.Trouble.Length > 0)
                throw new Halt(this.Trouble);
        }

        public void Hear(uint message)
        {
        }

        public void End() => this.Ended++;
    }

    /// <summary>Runs a job until it is over, and says what became of it.</summary>
    internal abstract class Stand
    {
        private long now;

        protected Stand()
        {
            this.Me = new PretendAdventurer();
            this.Runner = new Runner(() => this.now, _ => { }, _ => { });
        }

        public PretendAdventurer Me { get; }

        public Runner Runner { get; }

        protected abstract void Tick();

        protected string Finish(IJob job, Func<bool>? when, Action? then)
        {
            this.Runner.Start(job);
            for (var i = 0; i < 20_000 && this.Runner.IsWorking; i++)
            {
                this.now += Moment;
                this.Tick();
                this.Runner.Update();
                if (when?.Invoke() != true)
                    continue;
                then!();
                when = null;
            }

            return $"{this.Runner.State}: {(this.Runner.Problem.Length > 0 ? $"{this.Runner.Problem} " : "")}{string.Join(", ", job.Goals.Select(goal => $"{goal.Got}x{goal.Item} {goal.Note}".TrimEnd()))}{(job.Goals.Any(goal => goal.IsNext) ? " (still busy)" : "")}";
        }
    }

    private sealed class Trip : Stand
    {
        private readonly List<bool> hushed = [];

        public Trip()
        {
            this.Board = new PretendBoard(this.Me) { Say = this.Runner.Hear };
            this.Traveller = new PretendTraveller(this.Me, this.Board);
        }

        public PretendBoard Board { get; }

        public PretendTraveller Traveller { get; }

        public List<(uint Item, uint Price)> Learned { get; } = [];

        public string Clicks => string.Join(", ", this.Board.Clicks);

        public string Hushed => string.Join(" ", this.hushed);

        public string Buy(params (uint Item, uint Count, uint World, long Most)[] what) => this.Buy(null, null, what);

        public string Buy(Func<bool>? when, Action? then, params (uint Item, uint Count, uint World, long Most)[] what)
            => this.Finish(new ShoppingTrip([.. what.Select(one => new Purchase(one.Item, one.Count, one.World, one.Most))], this.Me, this.Traveller, this.Board, world => $"World {world}",
                (item, price) => this.Learned.Add((item, price)), this.hushed.Add, _ => { }), when, then);

        protected override void Tick()
        {
            this.Traveller.Tick();
            this.Board.Tick();
        }
    }

    private sealed class Farm : Stand
    {
        public Farm() => this.Helper = new PretendHelper(this.Me);

        public PretendHelper Helper { get; }

        /// <summary>The job has noticed that the duty began.</summary>
        public bool IsPlaying() => this.Runner.Job!.Doing.EndsWith("in the duty");

        public string Play(Company with, params (uint Item, uint Count)[] wanted) => this.Play(null, null, with, wanted);

        public string Play(Func<bool>? when, Action? then, Company with, params (uint Item, uint Count)[] wanted)
            => this.Finish(new DutyFarm(new DutyFacts(4, 1036, DutyKind.Dungeon, 15, 30, 4, true, true), "Sastasha", with, wanted, this.Me, this.Helper), when, then);

        protected override void Tick() => this.Helper.Tick();
    }
}
