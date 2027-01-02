using System;
using System.Collections.Generic;
using System.Linq;
using Lumina;
using Lumina.Excel.Sheets;
using TailorsErrands.Automation;
using TailorsErrands.Ways;
using Action = System.Action;

/// <summary>Visits to people who sell things, and quests.</summary>
internal static class HelperChecks
{
    public static void Run(GameData game, WayFinder finder, Action<string, object?, object?> check)
    {
        Money(game, check);
        People(game, finder, check);
        Visits(check);
        Quests(check);
    }

    private static void Money(GameData game, Action<string, object?, object?> check)
    {
        var items = game.GetExcelSheet<Item>()!;
        foreach (var purse in Purses.Read(game).GroupBy(one => one.Value, one => one.Key).Where(purse => purse.Key != Purse.Tomestones))
            check($"money of the kind {purse.Key}", string.Join(", ", purse.Select(item => items.GetRow(item).Name.ToString())), purse.Key switch
            {
                Purse.Gil => "Gil",
                Purse.CompanySeals => "Storm Seal, Serpent Seal, Flame Seal",
                Purse.Pvp => "Wolf Mark, Trophy Crystal",
                Purse.Hunt => "Allied Seal, Centurio Seal, Sack of Nuts",
                Purse.Mgp => "MGP",
                Purse.BicolorGemstones => "Bicolor Gemstone",
                Purse.Firmament => "Skybuilders' Scrip",
                Purse.Scrips => "Purple Crafters' Scrip, Purple Gatherers' Scrip, Orange Crafters' Scrip, Orange Gatherers' Scrip",
                Purse.Cosmocredits => "Cosmocredit, Lunar Credit, Phaenna Credit, Oizys Credit, Auxesia Credit",
                _ => "Enlightenment Silver Piece, Enlightenment Gold Piece, Sanguinite, Enlightenment Silver Obol, Enlightenment Gold Obol",
            });
        var stones = Purses.Read(game).Where(one => one.Value == Purse.Tomestones).Select(one => items.GetRow(one.Key).Name.ToString()).ToList();
        check("tomestones", $"{stones.Count > 2} {stones.All(name => name.StartsWith("Allagan Tomestone of "))}", "True True");
    }

    // Everybody who sells something has to be somebody the plugin can walk to.
    private static void People(GameData game, WayFinder finder, Action<string, object?, object?> check)
    {
        WayKind[] shops = [WayKind.Vendor, WayKind.GrandCompany, WayKind.Exchange, WayKind.Upgrade];
        var names = game.GetExcelSheet<ENpcResident>()!;
        var purses = Purses.Read(game);
        var pieces = game.GetExcelSheet<Item>()!.Where(WayFinder.IsPiece).Select(item => item.RowId).ToList();
        var visits = pieces.Select(piece => finder.Of(piece).Concat(finder.Of(piece).SelectMany(way => way.Inner)).Where(way => shops.Contains(way.Kind)).ToList()).Where(ways => ways.Count > 0).ToList();
        var places = visits.SelectMany(ways => ways).SelectMany(way => way.Places).ToList();
        check("people without a number", places.Count(place => place.Npc == 0), 0);
        check("people with another name", string.Join(", ", places.DistinctBy(place => place.Npc).Where(place => !Words.Clean(names.GetRow(place.Npc).Singular).Equals(place.Person, StringComparison.OrdinalIgnoreCase)).Select(place => $"{place.Npc} {place.Person}").Take(5)), "");
        var bought = visits.Count(ways => ways.Any(way => way is { Places.Count: > 0, Prices: [var price] } && purses.ContainsKey(price.Item)));
        Console.WriteLine($"     {visits.Count} of {pieces.Count} pieces are from a shop or a trade, {bought} of them for money that Knightshopper knows");
        check("most of them are for money", bought * 2 > visits.Count, true);
    }

    private static void Visits(Action<string, object?, object?> check)
    {
        Ware first = new(7, 1, Purse.Gil), second = new(8, 2, Purse.Scrips), other = new(9, 1, null);
        var trip = new Visit();
        check("bought by the helper", $"{trip.Go(true, first, second)} / {trip.Clicks}", "Done: 1x7 You have it now, 2x8 You have it now / 1x7 for Gil from 5, 2x8 for Scrips from 5");
        trip = new Visit { Me = { Bags = { [8] = 3 } } };
        check("more than they have", $"{trip.Go(true, second)} / {trip.Clicks}", "Done: 2x8 You have it now / 5x8 for Scrips from 5");
        trip = new Visit();
        check("only go there", $"{trip.Go(false, trip.IsThere, () => trip.Me.Bags[7] = 1, first)} / {trip.Clicks}", "Done: 1x7 You have it now / go to person 5, talk to 5");
        trip = new Visit();
        check("the rest is for the player", $"{trip.Go(true, trip.IsThere, () => trip.Me.Bags[9] = 1, first, other)} / {trip.Clicks}", "Done: 1x7 You have it now, 1x9 You have it now / 1x7 for Gil from 5, go to person 5, talk to 5");
        trip = new Visit { Shopper = { Unknown = { 7 } } };
        check("the helper does not know it", $"{trip.Go(true, trip.IsThere, () => trip.Me.Bags[7] = 1, first)} / {trip.Clicks}", "Done: 1x7 You have it now / 1x7 for Gil from 5, go to person 5, talk to 5");
        trip = new Visit();
        check("the player does nothing", trip.Go(false, first), "Stopped: You are with Somebody, but did not get everything yet. 0x7");
        trip = new Visit { Shopper = { Refusal = "Not allowed." } };
        check("the helper is not allowed to", $"{trip.Go(true, first, second)} / {trip.Clicks}", "Stopped: Not allowed. 0x7, 0x8 / 1x7 for Gil from 5");
        trip = new Visit { Shopper = { Failures = { [7] = "Knightshopper says: no way." } } };
        check("the helper comes back without one", $"{trip.Go(true, first, second)} / {trip.Clicks}", "Stopped: Not everything worked out. 0x7 Knightshopper says: no way., 2x8 You have it now / 1x7 for Gil from 5, 2x8 for Scrips from 5");
        trip = new Visit();
        check("the player stops the helper", $"{trip.Go(true, () => trip.Shopper.IsBusy, () => trip.Runner.Stop(), first)} / {trip.Clicks}", "Stopped: You stopped it. 0x7 / 1x7 for Gil from 5, stop");
        trip = new Visit();
        check("the player stops the walk", $"{trip.Go(false, () => trip.Traveller.IsOnTheWay, () => trip.Runner.Stop(), first)} / {trip.Clicks}", "Stopped: You stopped it. 0x7 / go to person 5, stop walking");
        trip = new Visit { Traveller = { IsInterrupted = true } };
        check("the player walks away", trip.Go(false, first), "Stopped: The trip was stopped on the way. 0x7");
        trip = new Visit { Traveller = { Blocked = { [5] = "No route." } } };
        check("no way to the person", trip.Go(false, first), "Stopped: Did not get to Somebody. No route. 0x7");
        trip = new Visit { Traveller = { IsThere = false } };
        check("nobody who walks", trip.Go(false, first), $"Stopped: {VendorTrip.NoTraveller} 0x7");
        trip = new Visit { Me = { IsInDuty = true } };
        check("no visits from a duty", $"{trip.Go(true, first)} / {trip.Clicks}", "Stopped: You are in a duty at the moment. 0x7 / ");
        trip = new Visit();
        check("no visits for another character", $"{trip.Go(true, () => trip.Shopper.IsBusy, () => trip.Me.Character = 2, first)} / {trip.Clicks}", "Stopped: You changed to another character. 0x7 / 1x7 for Gil from 5, stop");
    }

    private static void Quests(Action<string, object?, object?> check)
    {
        var story = new Story(1, 2, 3) { Quests = { Rewards = { [3] = 7 } } };
        check("quests for a reward", $"{story.Play(true)} / {story.Clicks} / {story.Wanted}", "Done: 1x7 You have it now / start 1, start 2, start 3 / 7, nothing");
        story = new Story(1, 2);
        check("quests that open something", $"{story.Play(false)} / {story.Clicks} / {story.Wanted} / {story.Runner.Job!.Success}", "Done: 1x7 Nothing is in the way any more / start 1, start 2 / nothing / The quests are done. Now you can get it.");
        check("how many there were", $"{((QuestRun)story.Runner.Job).Done} of {((QuestRun)story.Runner.Job).All}", "2 of 2");
        story = new Story(3);
        check("another reward was taken", story.Play(true), "Stopped: Not everything worked out. 0x7 The quest is done, but it is not in your bags.");
        story = new Story(1, 2) { Quests = { Unknown = { 2 } } };
        check("a quest it does not know", $"{story.Play(false)} / {story.Clicks}", "Stopped: Questionable does not know the way through Quest 2. Do that quest yourself, then go on here. 0x7 / start 1");
        story = new Story(1, 2) { Quests = { Locked = { [2] = "Level 50." } } };
        check("a quest that is locked", $"{story.Play(false)} / {story.Clicks}", "Stopped: Questionable cannot begin Quest 2. Level 50. 0x7 / start 1, start 2");
        story = new Story(1, 2) { Quests = { Failures = { [1] = "Died too often." } } };
        check("it gives up", $"{story.Play(false)} / {story.Clicks}", "Stopped: Questionable stopped in Quest 1. Died too often. 0x7 / start 1, stop");
        story = new Story(1) { Quests = { IsStuck = true } };
        check("it does nothing any more", $"{story.Play(false)} / {story.Clicks}", "Stopped: Questionable does not go on with Quest 1. 0x7 / start 1, stop");
        story = new Story(1, 2);
        check("the player stops the quests", $"{story.Play(true, () => story.Quests.Left.Count == 1 && story.Quests.IsBusy, () => story.Runner.Stop())} / {story.Clicks} / {story.Wanted}", "Stopped: You stopped it. 0x7 / start 1, start 2, stop / 7, nothing");
        story = new Story(1);
        check("it is switched off in a quest", story.Play(false, () => story.Quests.IsBusy, () => story.Quests.IsThere = false), "Stopped: The plugin Questionable is not running any more. 0x7");
        story = new Story(1) { Lag = 15 };
        check("the plan is a moment behind", $"{story.Play(false)} / {story.Clicks}", "Done: 1x7 Nothing is in the way any more / start 1");
        story = new Story(1) { Quests = { NeedsPlayer = true } };
        var turn = string.Empty;
        story.Play(false, () => story.Quests.IsBusy, () => { story.Runner.Update(); turn = story.Runner.Job!.Doing; });
        check("it is the player's turn", turn, "Quest 1: it is your turn, Questionable cannot do this step");
    }

    private sealed class Visit : AutomationChecks.Stand
    {
        public Visit()
        {
            this.Board = new PretendBoard(this.Me);
            this.Traveller = new PretendTraveller(this.Me, this.Board);
            this.Shopper = new PretendShopper(this.Me);
            this.Me.Talk = person => this.Shopper.Clicks.Add($"talk to {person}");
        }

        public PretendTraveller Traveller { get; }

        public PretendShopper Shopper { get; }

        public string Clicks => string.Join(", ", this.Shopper.Clicks.Where(click => !click.StartsWith("talk")).Concat(this.Board.Clicks).Concat(this.Shopper.Clicks.Where(click => click.StartsWith("talk"))));

        private PretendBoard Board { get; }

        public bool IsThere() => this.Runner.Job is VendorTrip { HasArrived: true } && this.Runner.Job.Doing.EndsWith("your turn");

        public string Go(bool buys, params Ware[] wares) => this.Go(buys, null, null, wares);

        public string Go(bool buys, Func<bool>? when, Action? then, params Ware[] wares) => this.Finish(new VendorTrip(wares, 5, "Somebody", buys, this.Me, this.Traveller, this.Shopper), when, then);

        protected override void Tick()
        {
            this.Traveller.Tick();
            this.Shopper.Tick();
        }
    }

    private sealed class Story : AutomationChecks.Stand
    {
        private readonly List<string> wanted = [];
        private (QuestLine? Line, int Age) known;

        public Story(params uint[] left)
        {
            this.Quests = new PretendQuests(this.Me);
            this.Quests.Left.AddRange(left);
            this.known = (this.Quests.Line, 0);
        }

        public PretendQuests Quests { get; }

        /// <summary>For how many moments the plan still has the quest that was just done.</summary>
        public int Lag { get; init; }

        public string Clicks => string.Join(", ", this.Quests.Clicks);

        /// <summary>What was asked to take as a reward.</summary>
        public string Wanted => string.Join(", ", this.wanted);

        public string Play(bool isReward, Func<bool>? when = null, Action? then = null)
            => this.Finish(new QuestRun("The last quest", [(7, 1)], isReward, () => this.known.Line, quest => !this.Quests.Left.Contains(quest), items => this.wanted.Add(items.Count == 0 ? "nothing" : string.Join(" ", items)), this.Me, this.Quests), when, then);

        protected override void Tick()
        {
            this.Quests.Tick();
            if (this.known.Line == this.Quests.Line)
                this.known.Age = 0;
            else if (this.known.Age++ >= this.Lag)
                this.known = (this.Quests.Line, 0);
        }
    }
}
