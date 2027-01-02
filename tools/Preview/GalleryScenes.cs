using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using TailorsErrands;
using TailorsErrands.Automation;
using TailorsErrands.Character;
using TailorsErrands.Gallery;
using TailorsErrands.Looks;
using TailorsErrands.Owned;
using TailorsErrands.Pages;
using TailorsErrands.Plates;
using TailorsErrands.Ways;
using TailorsErrands.Windows;
using Action = System.Action;

/// <summary>Every page of the gallery, and what the clicks there do. The names of its pictures start with "g-".</summary>
internal sealed class GalleryScenes
{
    public required Places Places { get; init; }
    public required Session Session { get; init; }
    public required Configuration Configuration { get; init; }
    public required List<Look> Looks { get; init; }
    public required WayBook Book { get; init; }
    public required EnglishNames Names { get; init; }
    public required IDataManager Data { get; init; }
    public required PretendMarket Market { get; init; }
    public required LookImporter Importer { get; init; }
    public required WindowFrame Frame { get; init; }
    public required Runner Runner { get; init; }
    public required PretendAdventurer Me { get; init; }
    public required PretendBoard Board { get; init; }
    public required PretendTraveller Traveller { get; init; }
    public required PretendHelper Helper { get; init; }

    public required PretendShopper Shopper { get; init; }

    public required PretendQuests Quests { get; init; }
    public required PretendPlates Plates { get; init; }
    public required PlateMaker Maker { get; init; }
    public required Belongings Having { get; init; }
    public required List<WornPiece> Worn { get; init; }
    public required PreviewCamera Camera { get; init; }

    /// <summary>Takes a picture. -2 leaves open what is open.</summary>
    public required Action<string, int, Vector2?> Shot { get; init; }
    public required Action<Vector2, bool, float> Click { get; init; }
    public required Action Draw { get; init; }
    public required Action<string, int> Type { get; init; }
    public required Action<Vector2?> Point { get; init; }
    public required Action<(Storage, string, Freshness)[]> Sources { get; init; }
    public required Func<string, bool> IsWanted { get; init; }

    /// <summary>What the character has and did. Null for what somebody in the middle of the story did.</summary>
    public required Action<Belongings?, Func<Need, bool?>?, uint, uint> Know { get; init; }
    public required Action<Look?> Wear { get; init; }
    public required Action<string?> Hinder { get; init; }
    public required Action<Wearer?> BeSomebody { get; init; }
    public required Action<int> Pass { get; init; }
    public required Func<string> Asked { get; init; }
    public required Func<int> Saves { get; init; }

    private const uint Much = 1_203_000;

    private static readonly Func<Need, bool?> Veteran = need => need.Kind is not (NeedKind.Event or NeedKind.Series);

    public void Run()
    {
        foreach (var (name, draw) in new (string, Action)[] { ("g-home", this.Home), ("g-remove", this.Removal), ("g-errands", this.Errands), ("g-pieces", this.Pieces), ("g-ways", this.Ways), ("g-run", this.RunErrands), ("g-visit", this.Visits), ("g-quests", this.DoQuests), ("g-plate", this.PlatePages), ("g-atelier", this.Atelier), ("g-else", this.Else), ("g-speed", this.Speed) })
        {
            if (!this.IsWanted(name))
                continue;
            this.Know(this.Having, null, 90, Much);
            this.Session.GoHome();
            draw();
        }
    }

    private void Home()
    {
        this.Shot("g-home", -1, null);
        this.Shot("g-home-hover", -1, this.Middle("look", 3));
        this.Press("look", 3);
        this.Shot("g-home-chosen", -1, null);
        Same("one click only chooses", null, this.Session.Open);
        this.Press("look", 3);
        Same("the second one opens", this.Looks[3], this.Session.Open);
        this.Press("back");
        this.Press("Open the look");
        Same("the button opens it, too", this.Looks[3], this.Session.Open);
        this.Press("Looks");
        this.Press("ready");
        this.Shot("g-home-ready", -1, null);
        this.Press("all");
        this.Press("##search");
        this.Type("doll", 0);
        this.Shot("g-home-search", -1, null);
        this.Type("qqq", 0);
        this.Shot("g-home-nothing", -1, null);
        this.Press("##search clear");
        Same("the search is empty again", string.Empty, this.Session.Words.Search);

        // The settings.
        this.Press("settings");
        this.Shot("g-home-menu", -1, null);
        this.Shot("g-home-menu-hover", -1, this.Middle("The book"));
        for (var i = 1; i < Palette.All.Count; i++)
        {
            this.Press($"colours {Palette.All[i].Name}");
            Same("the colours", i, this.Configuration.GalleryColours);
            this.Shot($"g-home-colours-{Palette.All[i].Name}", -1, null);
        }

        this.Press($"colours {Palette.All[0].Name}");
        var prices = this.Configuration.MarketPrices;
        this.Press("Market board prices from Universalis");
        Same("no prices", !prices, this.Configuration.MarketPrices);
        this.Press("Market board prices from Universalis");
        this.Press("Lock position and size");
        Same("locked", true, this.Configuration.Locked);
        Same("without a corner to pull at", false, this.Places.Has("size"));
        this.Press("Lock position and size");
        this.Click(new Vector2(300, 300), false, 0);
        Same("a click next to the menu closes it", false, this.Places.Has("The book"));

        this.Know(null, null, 90, Much);
        this.Shot("g-home-logged-out", -1, null);
        this.Know(this.Having, null, 90, Much);

        // New looks, without a picture, and more of them than fit.
        var pictures = this.Looks.Select(look => look.Picture).ToList();
        this.Looks.ForEach(look => look.Picture = string.Empty);
        this.Shot("g-home-new", -1, null);
        this.Looks.Zip(pictures).ToList().ForEach(pair => pair.First.Picture = pair.Second);
        for (var i = 0; i < 12; i++)
            this.Configuration.Looks.Add(new Look { Title = i == 0 ? "The Extraordinarily Long Name of a Glamour" : i == 1 ? "雪の国の仕立て屋" : $"Number {i}", Author = "Somebody With A Very Long Name", Pieces = this.Looks[i % this.Looks.Count].Pieces, Picture = this.Looks[i % this.Looks.Count].Picture });
        this.Shot("g-home-many", -1, null);
        this.Click(new Vector2(620, 400), false, -20);
        this.Shot("g-home-many-end", -1, null);
        this.Shot("g-home-many-strip", this.Configuration.Looks.Count - 1, null);
        this.Configuration.Looks.RemoveRange(this.Looks.Count, 12);
        this.Session.GoHome();
    }

    private void Removal()
    {
        // These have no picture, so no file of the player is touched.
        var mine = new Look { Title = "To be removed", Own = true, Pieces = this.Looks[0].Pieces };
        var theirs = new Look { Title = "The Extraordinarily Long Name of a Glamour that somebody else has made", Link = "https://example.com/1", Pieces = this.Looks[0].Pieces };
        this.Configuration.Looks.InsertRange(0, [mine, theirs]);
        var (many, saves) = (this.Configuration.Looks.Count, this.Saves());
        this.Draw();
        this.Click(new Vector2(620, 400), false, 30); // to the first ones, wherever the list was left
        this.Shot("g-remove-hint", -1, null);
        ImGui.GetIO().KeyCtrl = true;
        this.Shot("g-remove-ctrl", -1, this.Middle("look", 3));
        ImGui.GetIO().KeyCtrl = false;
        this.Press("look", 0, ctrl: true);
        this.Shot("g-remove-mine", -2, null);
        Same("it asks", mine, this.Session.Removing);
        Same("and removes nothing yet", many, this.Configuration.Looks.Count);
        this.Click(new Vector2(600, 120), false, 0);
        Same("the looks behind it do not react", null, this.Session.Open);
        this.Press("Cancel");
        Same("not any more", null, this.Session.Removing);
        Same("still there", many, this.Configuration.Looks.Count);
        Same("nothing was saved", 0, this.Saves() - saves);
        this.Press("look", 0, ctrl: true);
        this.Press("Remove");
        Same("it is gone", false, this.Configuration.Looks.Contains(mine));
        Same("only that one", many - 1, this.Configuration.Looks.Count);
        Same("it is saved", 1, this.Saves() - saves);

        // From its own page, without Ctrl.
        this.Session.Open = theirs;
        this.Point(null);
        this.Press("Remove look");
        this.Shot("g-remove-theirs", -2, null);
        this.Press("Remove");
        Same("the other one is gone, too", many - 2, this.Configuration.Looks.Count);
        Same("and its page is closed", null, this.Session.Open);

        // With a picture, and something else pressed instead of an answer.
        this.Press("look", 2, ctrl: true);
        this.Shot("g-remove-picture", -2, null);
        this.Press("Atelier");
        this.Session.GoHome();
        this.Draw();
        Same("the question does not come back", null, this.Session.Removing);
        Same("and the look is still there", many - 2, this.Configuration.Looks.Count);

        // Not while the plugin runs an errand for it.
        var desk = typeof(RunDesk).GetField("shown", BindingFlags.NonPublic | BindingFlags.Instance)!;
        desk.SetValue(this.Session.Runs, this.Looks[2]);
        var job = new EndlessJob();
        Same("an errand runs", true, this.Runner.Start(job));
        this.Press("look", 2, ctrl: true);
        this.Shot("g-remove-busy", -2, null);
        this.Press("Remove");
        Same("it stays", true, this.Configuration.Looks.Contains(this.Looks[2]));
        this.Press("Cancel");
        this.Session.Runs.Stop();
        this.Session.Runs.Close();
    }

    private void Errands()
    {
        var nothing = this.Nothing();
        foreach (var (i, look) in this.Looks.Index())
        {
            this.Know(nothing, Veteran, 100, Much);
            this.Wear(look);
            this.Session.Open = look;
            this.Shot($"g-errands-{i + 1}", -2, null);
            this.Click(new Vector2(1100, 600), false, -100);
            this.Shot($"g-errands-{i + 1}-end", -2, null);
            this.Session.GoHome();
            this.Point(null);
        }

        // From an errand to the map, and to the page about what it brings.
        this.Session.Open = this.Looks[0];
        this.Point(null);
        this.Shot("g-errands-knot", -2, this.Middle("knot", 1));
        this.Press("Map");
        Same("the button of an errand", true, this.Asked().StartsWith("ShowOnMap", StringComparison.Ordinal));

        this.Know(this.Having, null, 90, Much);
        this.Shot("g-errands-some", -2, null);
        this.Know(nothing, need => need.Kind switch { NeedKind.Quest => need.Id < 66000, NeedKind.QuestOpen => true, NeedKind.Achievement => null, NeedKind.Zone => need.Id < 500, _ => false }, 60, 0);
        this.Shot("g-errands-early", -2, null);
        this.Know(null, null, 90, Much);
        this.Shot("g-errands-logged-out", -2, null);

        // Somebody who has everything.
        var all = this.Nothing();
        foreach (var piece in this.Looks[0].Pieces)
            all.Add(piece.Id, new Place(Storage.GlamourDresser));
        this.Know(all, Veteran, 100, Much);
        this.Shot("g-errands-none", -2, null);

        // Only from the market board.
        this.Know(this.Nothing(), Veteran, 100, Much);
        var bought = new Look { Title = "Only for gil", Pieces = this.Traded() };
        this.Configuration.Looks.Add(bought);
        this.Session.Open = bought;
        this.Shot("g-errands-market", -2, null);
        var prices = this.Market.Knows;
        foreach (var (state, name) in new[] { (MarketState.Asking, "asking"), (MarketState.Silent, "silent"), (MarketState.Off, "off") })
        {
            (this.Market.Knows, this.Market.State) = (_ => null, state);
            this.Market.Version++;
            this.Shot($"g-errands-market-{name}", -2, null);
        }

        (this.Market.Knows, this.Market.State) = (prices, MarketState.Ready);
        this.Market.Version++;
        this.Configuration.Looks.Remove(bought);

        // Before everything is read, and when that is not possible.
        this.Session.Open = this.Looks[0];
        var reading = typeof(WayBook).GetField("finder", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var done = reading.GetValue(this.Book);
        reading.SetValue(this.Book, new TaskCompletionSource<WayFinder>().Task);
        this.Shot("g-errands-reading", -2, null);
        reading.SetValue(this.Book, Task.FromException<WayFinder>(new IOException()));
        this.Shot("g-errands-failed", -2, null);
        reading.SetValue(this.Book, done);
    }

    private void Pieces()
    {
        foreach (var (i, look) in this.Looks.Index())
        {
            this.Wear(look);
            this.Session.Open = look;
            this.Point(null);
            this.Press("pieces");
            this.Shot($"g-pieces-{i + 1}", -2, i == 0 ? this.Middle("piece", 2) : null);
            this.Session.GoHome();
            this.Point(null);
        }

        var many = new Look { Title = "Many", Pieces = [.. Enumerable.Range(0, 14).Select(number => new LookPiece { Name = $"Piece {number}" })] };
        this.Configuration.Looks.Add(many);
        this.Session.Open = many;
        this.Point(null);
        this.Press("pieces");
        var saves = this.Saves();
        ImGui.GetIO().KeyCtrl = true;
        this.Point(new Vector2(500, 150));
        Same("a click with Ctrl would remove it", true, this.Places.Has("piece"));
        this.Click(new Vector2(500, 150), true, 0);
        Expect("the first one", "0");
        this.Click(new Vector2(500, 150), true, 0);
        Expect("the one that moved up", "0 1");
        this.Click(new Vector2(500, 640), true, -30);
        Expect("one of the last, reached with the wheel", "0 1 12");
        Same("each time it was saved", 3, this.Saves() - saves);
        this.Press("removed");
        this.Shot("g-pieces-removed", -2, null);
        this.Press("Put back", 1);
        Expect("put back", "0 12");
        this.Configuration.Looks.Remove(many);

        var look0 = this.Looks[0];
        this.Session.Open = look0;
        this.Point(null);
        this.Press("pieces");
        ImGui.GetIO().KeyCtrl = true;
        this.Shot("g-pieces-ctrl", -2, this.Middle("piece", 1));
        ImGui.GetIO().KeyCtrl = false;
        look0.Pieces.ForEach(piece => piece.Removed = true);
        this.Shot("g-pieces-none", -2, null);
        look0.Pieces.ForEach(piece => piece.Removed = false);
        this.Know(null, null, 90, Much);
        this.Shot("g-pieces-logged-out", -2, null);
        this.Know(this.Having, null, 90, Much);

        // To the page about a piece and back, to another look, and the character.
        this.Press("piece", 2);
        Same("how to get it", true, this.Session.Trail.IsOpen(look0));
        this.Press("back");
        Same("and back", false, this.Session.Trail.IsOpen(look0));
        this.Press("face", 1);
        Same("another look", this.Looks[1], this.Session.Open);
        var before = this.Camera.Now;
        this.Click(this.Middle("character"), false, 3);
        Same("the wheel zooms", true, before != this.Camera.Now);
        this.Camera.Reset();
        this.Wear(null);
        this.Shot("g-pieces-dressing", -2, null);
        this.Hinder("Your character shows up here outside of duties, cutscenes and group pose.");
        this.Shot("g-pieces-no-character", -2, null);
        this.Hinder(null);

        void Expect(string what, string places)
            => Same(what, places, string.Join(" ", many.Pieces.Index().Where(piece => piece.Item.Removed).Select(piece => piece.Index)));
    }

    private void Ways()
    {
        this.Wear(this.Looks[0]);
        uint[] some = [13775, 11784, 33953, 22762, 26461, 29387, 20507, 41586, 33069, 32649, 43288, 38224, 45048, 41582, 47926, 41579, 52413, 40108, 40347, 4245, 30176];
        var many = new Look { Title = "Some of each", Pieces = [.. some.Select(this.Gear)] };
        many.Pieces.ForEach(piece => piece.Dyes = [1, 0]);
        many.Pieces.Add(this.Looks.SelectMany(look => look.Pieces).First(piece => piece.Kind == PieceKind.Facewear));
        this.Configuration.Looks.Add(many);
        this.Session.Open = many;
        this.Point(null);
        this.Press("pieces");
        this.Shot("g-ways-list", -2, null);
        foreach (var piece in many.Pieces)
        {
            this.Session.Trail.Open(many, piece);
            this.Shot($"g-ways-{piece.Id}", -2, null);
        }

        // To the coffer and back again step by step, and another piece that looks the same.
        many.Pieces.RemoveAll(piece => piece.Id != 33069);
        this.Session.Trail.Open(many, many.Pieces[0]);
        this.Point(null);
        var coffer = this.Book.Of(33069)[0].Way.Container;
        this.Shot("g-ways-coffer-hover", -2, this.Middle($"to {coffer}"));
        this.Press($"to {coffer}");
        this.Shot("g-ways-coffer", -2, null);
        Same("the coffer", coffer, this.Session.Trail.Item);
        this.Press("back");
        Same("one step back", true, this.Session.Trail.IsOpen(many));
        var saves = this.Saves();
        this.Press("Use it");
        Same("the one that looks the same", 25359u, many.Pieces[0].Id);
        Same("it is saved", 1, this.Saves() - saves);

        // What the player has can be better than any way.
        var finder = this.Book.Finder!;
        var now = new Belongings();
        now.Sources.AddRange(this.Having.Sources);
        now.Add(finder.LikeIt(26461).First(), new Place(Storage.GlamourDresser));
        now.Add(coffer, new Place(Storage.Inventory));
        this.Know(now, null, 90, Much);
        var gone = this.Data.GetExcelSheet<Item>().First(item => WayFinder.IsPiece(item) && finder.IsGone(item.RowId)).RowId;
        many.Pieces = [.. new uint[] { 26461, 33069, gone }.Select(this.Gear)];
        foreach (var piece in many.Pieces)
        {
            this.Session.Trail.Open(many, piece);
            this.Shot($"g-ways-instead-{piece.Id}", -2, null);
        }

        this.Configuration.Looks.Remove(many);
        this.Session.Trail.Back();
    }

    private void RunErrands()
    {
        var nothing = this.Nothing();
        this.Know(nothing, Veteran, 100, Much);
        this.Wear(this.Looks[0]);
        var bought = new Look { Title = "Only for gil", Pieces = this.Traded() };
        this.Configuration.Looks.Add(bought);
        this.Session.Open = bought;
        this.Point(null);
        var (runs, runner) = (this.Session.Runs, this.Runner);
        var label = runs.OfferFor(this.Session.Plan.Errands.First(errand => errand.Way?.IsMarket == true))!.Label;
        this.Press(label);
        this.Shot("g-run-buy-ask", -2, null);
        Same("it asks first", true, runs.IsAsking && !runner.IsWorking);
        this.Traveller.IsThere = this.Board.IsNear = false;
        this.Shot("g-run-buy-obstacle", -2, null);
        this.Press("Buy", last: true);
        Same("nothing starts while something is in the way", false, runner.IsWorking);
        this.Traveller.IsThere = true;
        this.Press("Cancel");
        Same("the player does not want to", false, runs.IsAsking);
        this.Press(label);
        this.Press("choice 2");
        this.Shot("g-run-buy-chosen", -2, this.Middle("choice 1"));
        this.Press("Buy", last: true);
        Same("the errand runs", RunState.Working, runner.State);
        Same("what the player chose the last time", 25, this.Configuration.ExtraCost);
        this.Shot("g-run-buy-begins", -2, null);
        var goals = runner.Job!.Goals;
        (goals[0].Got, goals[0].Note, goals[1].IsNext) = (goals[0].Count, "Bought for 672,480 gil", true);
        this.Traveller.GoToWorld(65);
        runner.Update();
        this.Shot("g-run-buy-going", -2, null);
        this.Press("back");
        Same("no way back while it runs", true, runs.IsOpen(bought));
        (goals[1].IsNext, goals[1].Note) = (false, "It costs 48,300 gil now. You agreed to 37,425 gil.");
        this.Press("Stop");
        Same("the player stops it", RunState.Stopped, runner.State);
        this.Shot("g-run-buy-stopped", -2, null);
        this.Press("OK");
        Same("back to the errands", false, runs.IsOpen(bought));
        this.Configuration.Looks.Remove(bought);

        // Duties.
        var game = this.Data.GameData;
        var dropped = this.Data.GetExcelSheet<Item>().Where(WayFinder.IsPiece).Select(item => item.RowId)
            .Where(item => this.Book.Finder!.Of(item) is [{ Duty: not 0 and var duty, Kind: WayKind.Duty }, ..] && DutyFacts.Read(game, duty) is { HasNpcs: true }).Where((_, i) => i % 400 == 7).Take(5).ToList();
        var fought = new Look { Title = "Only for the brave", Pieces = [.. dropped.Select(this.Gear)] };
        this.Configuration.Looks.Add(fought);
        this.Session.Open = fought;
        this.Shot("g-run-duty", -2, null);
        label = runs.OfferFor(this.Session.Plan.Errands.First(errand => runs.OfferFor(errand)?.Kind == RunKind.Duty))!.Label;
        this.Press(label);
        this.Shot("g-run-duty-ask", -2, null);
        this.Press("choice 1");
        (this.Me.Level, this.Me.Party) = (75, 3);
        this.Shot("g-run-duty-party", -2, null);
        (this.Me.Level, this.Me.Party) = (100, 1);
        this.Press("Start");
        Same("the farm runs", RunState.Working, runner.State);
        this.Pass(200);
        this.Shot("g-run-duty-runs", -2, null);
        this.Helper.Loot = _ => [runner.Job!.Goals[0].Item];
        this.Pass(200);
        Same("the farm is done", RunState.Done, runner.State);
        this.Shot("g-run-duty-done", -2, null);
        this.Press("Done");
        Same("back to the errands again", false, runs.IsOpen(fought));
        this.Configuration.Looks.Remove(fought);
    }

    private void Visits()
    {
        var (runs, runner) = (this.Session.Runs, this.Runner);
        this.Know(this.Nothing(), Veteran, 100, Much);
        this.Wear(this.Looks[0]);
        var emperor = new Look { Title = "For the Emperor", Pieces = [.. Emperors(this.Data).Select(this.Gear)] };
        this.Configuration.Looks.Add(emperor);
        this.Session.Open = emperor;
        this.Point(null);
        this.Shot("g-visit", -2, null);
        this.Press("Buy");
        Same("it asks first", RunKind.Visit, runs.Question?.Kind);
        this.Shot("g-visit-ask", -2, null);

        // Choosing.
        foreach (var pick in runs.Question!.Picks)
            this.Press($"pick {pick.Item}");
        Same("nothing is chosen", false, runs.CanBegin(runs.Question!));
        this.Shot("g-visit-ask-none", -2, null);
        this.Press("Start");
        Same("nothing starts without anything", false, runner.IsWorking);
        this.Press($"pick {runs.Question!.Picks[1].Item}");
        this.Press($"pick {runs.Question!.Picks[2].Item}");
        this.Shopper.Obstacle = "Knightshopper has to allow it first: type /knightshopper, open its settings and add TailorsErrands under IPC.";
        this.Shot("g-visit-ask-obstacle", -2, null);
        Same("it is not allowed to buy", false, runs.CanBegin(runs.Question!));
        this.Press("choice 1");
        Same("but it can walk", true, runs.CanBegin(runs.Question!));
        this.Press("Cancel");
        this.Press("Buy");
        Same("walking is chosen right away", 1, runs.Chosen);
        Same("everything is chosen again", 4, runs.Question!.Picks.Count(pick => pick.IsOn));
        this.Press("Cancel");
        this.Shopper.Obstacle = string.Empty;

        // Two of them are bought.
        this.Press("Buy");
        this.Press($"pick {runs.Question!.Picks[0].Item}");
        this.Press($"pick {runs.Question!.Picks[3].Item}");
        this.Press("Start");
        Same("only what is chosen", 2, runner.Job!.Goals.Count);
        this.Pass(2);
        this.Shot("g-visit-runs", -2, null);
        this.Pass(200);
        Same("bought", $"{RunState.Done} ", $"{runner.State} {runner.Problem}");
        Same("what was ordered", 2, this.Shopper.Clicks.Count);
        this.Shot("g-visit-done", -2, null);
        this.Press("Done");

        // From the page about a single piece.
        this.Press("pieces");
        this.Press("piece", 0);
        this.Shot("g-visit-piece", -2, null);
        this.Press("run", 0);
        Same("one thing needs no choice", 0, runs.Question!.Picks.Count);
        this.Shot("g-visit-piece-ask", -2, null);
        this.Press("choice 1");
        this.Press("Start");
        this.Pass(40);
        Same("the player's turn", true, runner.Job is VendorTrip { HasArrived: true });
        this.Shot("g-visit-there", -2, null);
        this.Press("Stop");
        this.Press("OK");
        Same("back to the page it was on", true, this.Session.Trail.IsOpen(emperor));
        this.Press("run", 1);
        Same("the market board", RunKind.Market, runs.Question?.Kind);
        this.Shot("g-visit-piece-market", -2, null);
        this.Press("Cancel");

        // With too little money, and where the character has not been.
        this.Know(this.Nothing(), Veteran, 100, 10);
        this.Shot("g-visit-poor", -2, this.Middle("run"));
        this.Press("run", 0);
        Same("too little money", false, runs.IsAsking);
        this.Know(this.Nothing(), need => need.Kind != NeedKind.Zone && Veteran(need) == true, 100, Much);
        this.Shot("g-visit-far", -2, null);
        this.Shopper.IsThere = false;
        this.Know(this.Nothing(), Veteran, 100, Much);
        this.Shot("g-visit-walk", -2, this.Middle("run"));
        this.Traveller.IsThere = false;
        this.Shot("g-visit-alone", -2, null);
        this.Shopper.IsThere = this.Traveller.IsThere = true;
        this.Press("back");
        Same("back to the look", false, this.Session.Trail.IsOpen(emperor));
        this.Configuration.Looks.Remove(emperor);

        // Something that is paid for with things, which only the player can hand over.
        var finder = this.Book.Finder!;
        var traded = this.Data.GetExcelSheet<Item>().Where(WayFinder.IsPiece).Select(item => item.RowId).First(item => finder.Of(item) is [{ Kind: WayKind.Exchange, Prices: [_, _, ..], Places.Count: > 0, Needs.Count: 0 }]);
        var swap = new Look { Title = "Something for something", Pieces = [this.Gear(traded)] };
        var rich = this.Nothing();
        foreach (var price in finder.Of(traded)[0].Prices)
            rich.Add(price.Item, new Place(Storage.Inventory));
        this.Know(rich, Veteran, 100, Much);
        this.Configuration.Looks.Add(swap);
        this.Session.Trail.Open(swap, swap.Pieces[0]);
        this.Session.Open = swap;
        this.Shot("g-visit-trade", -2, null);
        this.Configuration.Looks.Remove(swap);

        // The way back from something that an errand named: to the look, and never around in circles.
        var coffer = this.Book.Of(33069)[0].Way.Container;
        var look = new Look { Title = "There and back", Pieces = [this.Gear(33069)] };
        this.Know(this.Nothing(), Veteran, 100, Much);
        this.Configuration.Looks.Add(look);
        this.Session.Open = look;
        var trail = this.Session.Trail;
        trail.Open(look, look.Pieces[0], coffer);
        Same("it shows the coffer", $"{coffer} True False", $"{trail.Item} {trail.IsStart} {trail.IsPiece}");
        this.Point(null);
        this.Shot("g-visit-back", -2, null);
        this.Press("back");
        Same("straight back to the look", false, trail.IsOpen(look));
        trail.Open(look, look.Pieces[0]);
        trail.GoOn(coffer);
        trail.GoOn(33069);
        Same("the piece again", "33069 True True", $"{trail.Item} {trail.IsStart} {trail.IsPiece}");
        trail.GoOn(coffer);
        trail.GoOn(28063);
        trail.GoOn(coffer);
        Same("not twice in the trail", $"{coffer} False", $"{trail.Item} {trail.IsStart}");
        trail.Back();
        trail.Back();
        Same("two steps lead out", false, trail.IsOpen(look));
        trail.Open(look, look.Pieces[0], coffer);
        trail.GoOn(33069);
        trail.Back();
        Same("one step back from the piece", $"{coffer} True", $"{trail.Item} {trail.IsStart}");
        trail.Back();
        this.Configuration.Looks.Remove(look);
    }

    private void DoQuests()
    {
        var (runs, runner) = (this.Session.Runs, this.Runner);
        Func<Need, bool?> lazy = need => need.Kind != NeedKind.Quest && Veteran(need) == true;
        this.Know(this.Nothing(), lazy, 100, Much);
        this.Wear(this.Looks[0]);
        var emperor = new Look { Title = "For the Emperor", Pieces = [.. Emperors(this.Data).Select(this.Gear)] };
        this.Configuration.Looks.Add(emperor);
        this.Session.Open = emperor;
        this.Session.Trail.Open(emperor, emperor.Pieces[0]);
        this.Point(null);
        this.Shot("g-quests-button", -2, null);
        this.Press("run", 0);
        Same("it asks first", RunKind.Quests, runs.Question?.Kind);
        this.Shot("g-quests-ask", -2, null);
        this.Press("Start");
        this.Pass(3);
        Same("the quests begin", true, runner is { IsWorking: true, Job: QuestRun });
        this.Shot("g-quests-runs", -2, null);
        this.Quests.NeedsPlayer = true;
        this.Pass(1);
        this.Shot("g-quests-turn", -2, null);
        this.Quests.NeedsPlayer = false;
        this.Know(this.Nothing(), Veteran, 100, Much);
        this.Point(null);
        this.Pass(200);
        Same("the way is free", $"{RunState.Done} ", $"{runner.State} {runner.Problem}");
        this.Shot("g-quests-done", -2, null);
        this.Press("Done");
        this.Configuration.Looks.Remove(emperor);

        // A quest that gives the piece itself.
        var given = this.Data.GetExcelSheet<Item>().Where(WayFinder.IsPiece).Select(item => item.RowId).Where(item => this.Book.Finder!.Of(item) is [{ Kind: WayKind.Quest }, ..]).ElementAt(200);
        var gift = new Look { Title = "A gift", Pieces = [this.Gear(given)] };
        this.Know(this.Nothing(), lazy, 100, Much);
        this.Configuration.Looks.Add(gift);
        this.Session.Open = gift;
        this.Session.Trail.Open(gift, gift.Pieces[0]);
        this.Shot("g-quests-gift", -2, null);
        this.Press("run", 0);
        this.Shot("g-quests-gift-ask", -2, null);
        this.Press("Cancel");
        this.Quests.Unknown.UnionWith(Enumerable.Range(0, 200_000).Select(quest => (uint)quest));
        runs.Forget();
        this.Shot("g-quests-unknown", -2, this.Middle("run"));
        this.Quests.Unknown.Clear();
        this.Quests.IsThere = false;
        this.Shot("g-quests-none", -2, null);
        this.Quests.IsThere = true;
        this.Press("back");
        this.Configuration.Looks.Remove(gift);
    }

    /// <summary>Accessories that a vendor has after a quest. They are on the market board, too.</summary>
    internal static IEnumerable<uint> Emperors(IDataManager data)
        => new[] { "Earrings", "Necklace", "Bracelet", "Ring" }.Select(kind => data.GetExcelSheet<Item>().First(item => item.Name.ToString() == $"The Emperor's New {kind}").RowId);

    private void PlatePages()
    {
        var (look, pretend, plates) = (this.Looks[0], this.Plates, this.Session.Plates);
        var all = new Belongings();
        all.Sources.AddRange(this.Having.Sources);
        look.Pieces.ForEach(piece => all.Add(piece.Id, new Place(Storage.GlamourDresser)));
        var stored = look.Pieces.Select((piece, at) => new StoredPiece(Storage.GlamourDresser, (uint)at, piece.Id, default)).ToList();
        for (var plate = 0; plate < 12; plate++)
        {
            foreach (var piece in this.Looks[plate % this.Looks.Count].Pieces.Where(piece => piece.Kind == PieceKind.Gear).Skip(plate < 8 ? 0 : 3))
                pretend.SetSaved(plate, (int)piece.Slot, new PlateSlot(piece.Id, new Colours((byte)piece.Dyes.ElementAtOrDefault(0), (byte)piece.Dyes.ElementAtOrDefault(1))));
        }

        this.Wear(look);
        this.Session.Open = look;
        this.Point(null);
        this.Press("pieces");
        this.Shot("g-plate-button-missing", -2, this.Middle(PlateDesk.Label));
        this.Know(all, null, 90, Much);
        this.Shot("g-plate-button", -2, this.Middle(PlateDesk.Label));
        pretend.InDresser.AddRange(stored);
        pretend.State = PlateWindowState.Closed;
        this.Press(PlateDesk.Label);
        Same("the page for plates", true, plates.IsOpen(look));
        Page("g-plate-closed", PlateWindowState.Closed, null);
        pretend.InDresser.Clear();
        this.Know(this.Having, null, 90, Much);
        Page("g-plate-store", PlateWindowState.Closed, null);
        pretend.InDresser.AddRange(stored.Where((_, at) => at % 5 == 0));
        Page("g-plate-store-open", PlateWindowState.Dresser, null);
        this.Know(all, null, 90, Much);
        pretend.InDresser.Clear();
        pretend.InDresser.AddRange(stored);
        Page("g-plate-dresser", PlateWindowState.Dresser, null);
        Page("g-plate-choose", PlateWindowState.Plates, null);
        this.Press("plate 15");
        Same("the chosen plate", 14, plates.Chosen);
        Page("g-plate-done", PlateWindowState.Plates, 0);
        Page("g-plate-empty", PlateWindowState.Plates, 14);
        this.Shot("g-plate-hover", -2, this.Middle("plate 3"));
        pretend.InDresser.RemoveRange(1, 2);
        Page("g-plate-used", PlateWindowState.Plates, 3);
        this.Maker.Craft(look, 14);
        Page("g-plate-working", PlateWindowState.Plates, 14, true);
        Finish(false);
        Page("g-plate-unsaved", PlateWindowState.Plates, 14, true);
        this.Press("Choose a plate");
        Same("back to choosing", PlateStep.Idle, plates.Step);
        this.Maker.Craft(look, 13);
        Finish(false);
        Page("g-plate-closed-unsaved", PlateWindowState.Dresser, 13, true);
        pretend.State = PlateWindowState.Plates;
        this.Maker.Craft(look, 12);
        Finish(true);
        this.Maker.OnSaved(12);
        Finish(true);
        Page("g-plate-saved", PlateWindowState.Plates, 12, true);
        this.Press("Done");
        Same("back to the look", false, plates.IsOpen(look));

        void Page(string name, PlateWindowState state, int? chosen, bool result = false)
        {
            pretend.State = state;
            if (!result)
            {
                plates.Open(look);
                plates.Choose(chosen);
            }

            plates.ReadAgain();
            this.Shot(name, -2, null);
        }

        void Finish(bool answer)
        {
            for (var i = 0; i < 40 && this.Maker.Step is PlateStep.Working or PlateStep.Asking; i++)
            {
                this.Maker.Update();
                if (this.Maker.Step == PlateStep.Asking && pretend.Asks)
                    pretend.Answer(answer);
                pretend.Tick();
            }
        }
    }

    private void Atelier()
    {
        var atelier = this.Session.Atelier.Atelier;
        var before = this.Configuration.Looks.Count;
        this.Wear(null);
        this.Press("Atelier");
        for (var i = 0; i < 400 && atelier.Wardrobe == null; i++, Thread.Sleep(10))
            this.Draw();
        this.Shot("g-atelier-empty", -2, null);
        this.Wear(this.Looks[0]);
        this.Press(this.Garment(0));
        Same("the first piece", 1, atelier.Look.Pieces.Count);
        Same("it is in the gallery", 1, this.Configuration.Looks.Count - before);
        this.Press("##garment");
        this.Type("brioso gil", 0);
        this.Point(null);
        this.Press(this.Garment(0));
        Same("one from the search", "Brioso Gilet", atelier.Look.Pieces[0].Name);
        this.Shot("g-atelier-search", -2, this.Middle(this.Garment(0)));
        this.Press("Body dye 1");
        this.Press("dye 5");
        Same("the second dye", 5u, atelier.Look.Pieces[0].Dyes[1]);
        this.Press("dye 0");
        this.Press("dye 36");
        Same("the first dye", 36u, atelier.Look.Pieces[0].Dyes[0]);
        this.Shot("g-atelier-dyes", -2, null);
        this.Shot("g-atelier-dyes-hover", -2, this.Middle("dye 110"));
        this.Press("No dye");
        Same("no dye", 0u, atelier.Look.Pieces[0].Dyes[0]);
        this.Press("Undo");
        Same("a step back", 36u, atelier.Look.Pieces[0].Dyes[0]);
        this.Press("Head");
        this.Press("##garment");
        this.Type("zzz", 0);
        this.Shot("g-atelier-nothing", -2, null);
        this.Press("##garment clear");
        this.Press(this.Garment(3));
        this.Shot("g-atelier-two", -2, this.Middle("Head"));
        this.Press("Head", ctrl: true);
        Same("taken off with Ctrl", 1, atelier.Look.Kept().Count());
        this.Press("MainHand");
        this.Press("job");
        this.Shot("g-atelier-jobs", -2, null);
        this.Press("SAM");
        Same("only for a samurai", 34u, this.Session.Atelier.Search.Job);
        this.Press(this.Garment(0));
        this.Press("job");
        this.Press("Any job");
        this.Press("LeftRing");
        this.Press(this.Garment(1));
        this.Press("Facewear");
        this.Press(this.Garment(5));
        this.Shot("g-atelier-facewear", -2, null);
        this.Press("FashionAccessory");
        this.Press(this.Garment(4));
        this.Press("Body");
        this.Press("Only mine");
        this.Shot("g-atelier-mine", -2, null);
        this.Press("Only mine");
        this.Click(new Vector2(800, 500), false, -20);
        this.Shot("g-atelier-scrolled", -2, null);
        this.Press("##title");
        this.Type("Sunday Best", 0);
        this.Press("Body");
        Same("its name", "Sunday Best", atelier.Look.Title);
        this.Shot("g-atelier", -2, null);
        this.Press("Belongings");
        this.Press("Atelier");
        Same("still the same look", "Sunday Best", atelier.Look.Title);
        this.Press("Export");
        this.Shot("g-atelier-export", -2, null);
        this.Press("Copy as text");
        this.Press("title");
        this.Shot("g-atelier-export-copied", -2, null);
        Same("copied", "Sunday Best", ImGui.GetClipboardText());
        this.Press("back");
        this.Press("pieces");
        this.Shot("g-atelier-made", -2, null);

        // A copy of what somebody else made, and everything the character wears.
        this.Session.Open = this.Looks[1];
        this.Point(null);
        this.Press("Edit");
        Same("a copy is open", this.Looks[1], atelier.CopyOf);
        this.Shot("g-atelier-copy", -2, null);
        this.Press("Done");
        Same("back to the look", this.Looks[1], this.Session.Open);
        this.Press("Atelier");
        this.Press("New look");
        this.Worn.Add(new WornPiece(Spot.Body, PieceKind.Gear, 13775, 3, 4));
        this.Press("Start with what I wear");
        Same("what the character wears", 13775u, atelier.Look.Pieces[0].Id);
        this.BeSomebody(new Wearer(1, 0));
        this.Shot("g-atelier-worn", -2, null);
        this.BeSomebody(new Wearer(8, 1));
        this.Know(null, null, 90, Much);
        this.Shot("g-atelier-logged-out", -2, null);
        this.Know(this.Having, null, 90, Much);
        this.Press("Looks");
        Same("all looks", false, this.Session.InAtelier);
        this.Configuration.Looks.RemoveAll(look => !this.Looks.Contains(look));
    }

    // Belongings, notices, and the window without any look.
    private void Else()
    {
        this.Press("Belongings");
        this.Shot("g-else-stores", -2, null);
        this.Sources([(Storage.GlamourDresser, "", Freshness.Current), (Storage.Armoire, "", Freshness.Earlier), (Storage.Saddlebag, "", Freshness.Never), (Storage.Retainer, "Seamstress", Freshness.Earlier)]);
        this.Shot("g-else-stores-old", -2, null);
        this.Press("face", 2);
        Same("from the strip to a look", this.Looks[2], this.Session.Open);
        Same("and not to where things are", false, this.Session.ShowStores);
        this.Press("Show all");
        Same("to all of them", null, this.Session.Open);
        this.Press("sync");
        Same("Sync shows what is missing", true, this.Session.ShowStores);
        this.Session.GoHome();

        this.Importer.Take("something else");
        this.Shot("g-else-message", -1, null);
        this.Press("look", 2);
        Same("the page behind it does not react", true, this.Importer.Message.Length > 0);
        this.Press("OK");
        Same("the note goes away", string.Empty, this.Importer.Message);
        typeof(LookImporter).GetProperty("WaitsForPage")!.SetValue(this.Importer, EorzeaCollection.ReadLink("https://ffxiv.eorzeacollection.com/glamour/1/a-look"));
        typeof(LookImporter).GetProperty("Message")!.SetValue(this.Importer, "Eorzea Collection only lets browsers read this page.");
        ImGui.SetClipboardText(string.Empty);
        this.Shot("g-else-page", -1, null);
        this.Press("Cancel");
        Same("no more waiting", null, this.Importer.WaitsForPage);

        this.Configuration.Looks.Clear();
        this.Shot("g-else-start", -1, null);
        this.Press("Make my own");
        Same("to the atelier", true, this.Session.InAtelier);
    }

    // How long the game would wait for the window in each frame, without the drawing itself.
    private void Speed()
    {
        this.Wear(this.Looks[0]);
        Measure("home");
        this.Know(this.Nothing(), Veteran, 100, Much);
        this.Session.Open = this.Looks[0];
        Measure("errands");
        this.Press("pieces");
        Measure("pieces");
        this.Press("piece", 2);
        Measure("ways");
        this.Press("Atelier");
        for (var i = 0; i < 400 && this.Session.Atelier.Atelier.Wardrobe == null; i++, Thread.Sleep(10))
            this.Draw();
        Measure("atelier");
        this.Press("Belongings");
        Measure("belongings");

        void Measure(string page)
        {
            const int Frames = 400;
            this.Point(null);
            var times = new List<double>();
            var bytes = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < Frames; i++)
            {
                var start = System.Diagnostics.Stopwatch.GetTimestamp();
                this.Draw();
                times.Add(System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            }

            times.Sort();
            Console.WriteLine($"{page}: {times[Frames / 2]:0.00} ms in most frames, {times[^5]:0.00} ms in the slow ones, {(GC.GetAllocatedBytesForCurrentThread() - bytes) / Frames / 1024} KB each");
        }
    }

    private string Garment(int number)
    {
        var found = this.Session.Atelier.Search.Found[number];
        return $"{found.Kind} {found.Id}";
    }

    private Belongings Nothing()
    {
        var nothing = new Belongings();
        nothing.Sources.AddRange(this.Having.Sources);
        return nothing;
    }

    private LookPiece Gear(uint item) => new() { Kind = PieceKind.Gear, Id = item, Name = this.Names.Of(PieceKind.Gear, item) };

    private List<LookPiece> Traded() => [.. this.Data.GetExcelSheet<Item>().Where(WayFinder.IsPiece).Select(item => item.RowId)
        .Where(item => this.Book.Finder!.Of(item) is [{ Kind: WayKind.MarketBoard }] && !this.Book.Finder.LikeIt(item).Any()).Where((_, i) => i % 9 == 4).Take(8).Select(this.Gear)];

    // In pixels of the design.
    private Vector2 Middle(string name, int number = 0)
    {
        var (from, to) = this.Places.Find(name, number);
        return (from + to) / 2 / this.Frame.Scale;
    }

    private void Press(string name, int number = 0, bool ctrl = false, bool last = false)
    {
        this.Point(null);
        this.Click(this.Middle(name, last ? this.Places.Count(name) - 1 : number), ctrl, 0);
        this.Draw();
    }

    private static void Same(string what, object? wanted, object? actual)
    {
        if (!Equals(wanted, actual))
            throw new InvalidOperationException($"{what}: {actual ?? "nothing"}, expected {wanted ?? "nothing"}");
    }

    /// <summary>An errand that goes on until it is stopped.</summary>
    private sealed class EndlessJob : IJob
    {
        public string Title => "Endless";

        public string Doing => "Waiting";

        public IReadOnlyList<Goal> Goals => [];

        public IEnumerable<Wait> Work()
        {
            while (true)
                yield return Wait.For(Wait.Minute);
        }

        public void Watch()
        {
        }

        public void Hear(uint message)
        {
        }

        public void End()
        {
        }
    }
}
