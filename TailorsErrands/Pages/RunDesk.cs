using System;
using System.Collections.Generic;
using System.Linq;
using TailorsErrands.Automation;
using TailorsErrands.Errands;
using TailorsErrands.Looks;
using TailorsErrands.Ways;

namespace TailorsErrands.Pages;

/// <summary>What the plugin can do for an errand.</summary>
public enum RunKind
{
    Nothing,
    Market,
    Duty,
    Quests,
    Visit,
}

/// <summary>A button that has the plugin run an errand.</summary>
/// <param name="Works">False if something is in the way. The explanation says what.</param>
public sealed record Offer(RunKind Kind, string Label, string Explanation, bool Works);

/// <summary>What only the player can decide about an errand before the plugin runs it.</summary>
/// <param name="Obstacle">Why nothing of it works at the moment. Empty if it does.</param>
/// <param name="Picks">What the errand could bring. Empty if there is nothing to choose from.</param>
/// <param name="Choices">One of them, if there are any.</param>
/// <param name="Start">The words on the button.</param>
public sealed record Question(RunKind Kind, string Title, string About, string Obstacle, IReadOnlyList<Pick> Picks, IReadOnlyList<Choice> Choices, string Start);

public sealed record Choice(string Title, string Detail, bool Works);

/// <summary>Something the player can leave out.</summary>
/// <param name="Price">Empty if it is not known or not worth a word.</param>
public sealed record Pick(uint Item, string Name, uint Icon, string Price, bool IsOn);

/// <summary>Has the plugin run an errand: what it asks before, and how it goes.</summary>
public sealed class RunDesk(PieceFacts pieces, WayBook book, Runner runner, Crew crew, Configuration configuration)
{
    public const string Busy = "One errand at a time. The plugin is still busy with another one.";

    /// <summary>What the page says while an errand runs.</summary>
    public const string GoesOn = "It goes on while this window is closed. /errands stop ends it, too.";

    private const long Fresh = 5_000; // milliseconds
    private static readonly int[] Extras = [0, 10, 25]; // percent
    private const int Buying = 0, Walking = 1; // the choices for a visit
    private const string NothingChosen = "Choose at least one thing.";

    private readonly Dictionary<uint, (DutyFacts? Facts, bool CanRun)> duties = [];
    private readonly Dictionary<uint, bool> quests = []; // whether the helper knows the way through them
    private readonly HashSet<uint> leftOut = []; // by the player, of the errand they are asked about
    private long knownUntil;
    private (Look Look, Errand Errand)? asked;
    private Look? shown; // the look with the errand that the runner works on

    public bool IsAsking => this.asked != null;

    public bool IsOpen(Look look) => this.shown == look;

    public bool IsWorking => runner.IsWorking;

    public RunState State => runner.State;

    public IJob? Job => runner.Job;

    /// <summary>The errand that the runner works on, or worked on last.</summary>
    public Errand? Errand { get; private set; }

    /// <summary>A row in the World sheet, 0 while nobody is logged in.</summary>
    public uint Home { get; private set; }

    /// <summary>Which of the choices the player took.</summary>
    public int Chosen { get; set; }

    /// <summary>A few words about what happens right now, or how it ended.</summary>
    public string Detail
    {
        get
        {
            var way = crew.Traveller.Status;
            return runner.State switch
            {
                RunState.Done => runner.Job?.Success ?? string.Empty,
                RunState.Stopped => runner.Problem,
                _ => $"{runner.Job?.Doing}{(way.Length > 0 ? $": {way.ToLowerInvariant()}" : string.Empty)}...",
            };
        }
    }

    /// <summary>The character is there right now. A row in the World sheet.</summary>
    public uint World => crew.Me.World;

    public string NameOf(uint world) => crew.WorldName(world);

    /// <summary>The button for an errand. Null if the plugin can not do anything for it.</summary>
    public Offer? OfferFor(Errand errand)
    {
        var (kind, label, explanation) = this.Describe(errand);
        if (kind == RunKind.Nothing)
            return null;
        var obstacle = runner.IsWorking ? Busy : this.ObstacleTo(errand, kind);
        return new Offer(kind, label, obstacle.Length > 0 ? obstacle : explanation, obstacle.Length == 0);
    }

    /// <summary>A single way to get something, as an errand of its own.</summary>
    /// <param name="what">The piece of the look it is for.</param>
    public Errand ErrandFor(uint item, LookPiece what, Option option, Location? place)
    {
        var way = option.Way;
        var turn = option.Reach == Reach.Closed ? Turn.Closed : way.IsPaid ? Turn.Paid : option.Reach == Reach.Open && this.LackFor(way.Prices) == null ? Turn.Now : Turn.Later;
        return new Errand(ErrandKind.Get, turn, Errand.TitleFor(way, place, way.World != 0))
        {
            Way = way,
            Place = place,
            Gains = [new Gain(item, 1, [what]) { Prices = way.Materials ? [] : way.Prices, World = way.World }],
            Needs = [.. way.Needs.Where(need => need.Missing.Length > 0 && book.Has(need) != true)],
        };
    }

    public void Ask(Look look, Errand errand)
    {
        this.leftOut.Clear();
        this.asked = (look, errand);
        switch (this.Describe(errand).Kind)
        {
            case RunKind.Market:
                this.Chosen = Math.Max(0, Array.IndexOf(Extras, configuration.ExtraCost));
                break;
            case RunKind.Duty: // what the player took the last time, if that works here
                var open = Enum.GetValues<Company>().Where(with => this.Find(errand.Way!.Duty).Facts!.Obstacle(with, crew.Me).Length == 0).ToList();
                this.Chosen = (int)(open.Contains(configuration.Company) || open.Count == 0 ? configuration.Company : open[0]);
                break;
            case RunKind.Visit:
                this.Chosen = crew.Shopper.Obstacle.Length == 0 && this.WaresOf(errand).Any(ware => ware.Purse != null) ? Buying : Walking;
                if (!this.CanBuy(errand)) // there is only one thing it can do
                    this.Begin();
                break;
        }
    }

    public void Cancel() => this.asked = null;

    /// <summary>Takes something of the errand, or leaves it out.</summary>
    public void Toggle(Pick pick)
    {
        if (!this.leftOut.Remove(pick.Item))
            this.leftOut.Add(pick.Item);
    }

    /// <summary>What to ask at this moment, or null.</summary>
    public Question? Question
    {
        get
        {
            if (this.asked is not var (_, errand))
                return null;
            var question = this.Describe(errand).Kind switch
            {
                RunKind.Market => this.AboutPrice(errand),
                RunKind.Duty => this.AboutCompany(errand),
                RunKind.Quests => this.AboutQuests(errand),
                RunKind.Visit => this.AboutVisit(errand),
                _ => null, // not any more
            };
            if (question == null)
                this.asked = null;
            return question;
        }
    }

    /// <summary>Whether the errand can begin the way the player wants it.</summary>
    public bool CanBegin(Question question) => question.Obstacle.Length == 0 && (question.Choices.Count == 0 || question.Choices[Math.Min(this.Chosen, question.Choices.Count - 1)].Works);

    /// <summary>The player agreed to what they chose.</summary>
    public void Begin()
    {
        if (this.asked is not var (look, errand))
            return;
        errand = errand with { Gains = this.Kept(errand) };
        IJob job;
        switch (this.Describe(errand).Kind)
        {
            case RunKind.Market:
                configuration.ExtraCost = Extras[this.Chosen];
                job = crew.Shopping([.. Known(errand).Select(gain => new Purchase(gain.Item, gain.Count, gain.World, MostFor(gain, configuration.ExtraCost)))]);
                break;
            case RunKind.Duty when this.Find(errand.Way!.Duty).Facts is { } duty:
                configuration.Company = (Company)this.Chosen;
                job = crew.Farm(duty, errand.Title, configuration.Company, [.. errand.Gains.Select(gain => (gain.Item, gain.Count))]);
                break;
            case RunKind.Quests when this.QuestFor(errand) is not 0 and var quest:
                job = crew.Quest(book.Finder!.AboutQuest(quest).Name, [.. errand.Gains.Select(gain => (gain.Item, gain.Count))], quest == errand.Way!.Quest, () => this.LineTo(quest), this.IsDone);
                break;
            case RunKind.Visit:
                job = crew.Visit(errand.Place!.Npc, errand.Place.Person, this.WaresOf(errand), this.Chosen == Buying);
                break;
            default:
                return;
        }

        this.asked = null;
        configuration.Save();
        if (runner.Start(job))
            (this.shown, this.Errand, this.Home) = (look, errand, crew.Me.World);
    }

    public void Stop() => runner.Stop();

    public void Close()
    {
        this.shown = null;
        runner.Reset();
    }

    public State StateOf(Goal goal)
    {
        var (mark, tone, words) = goal switch
        {
            { IsDone: true } => (Mark.Good, Tone.Good, goal.Note),
            { Note.Length: > 0 } => (Mark.Missing, Tone.Warning, goal.Note),
            { IsNext: true } => (Mark.Old, Tone.Plain, "On it"),
            _ when runner.IsWorking => (Mark.Wait, Tone.Soft, "Comes next"),
            _ => (Mark.Missing, Tone.Soft, "Not there"),
        };
        if (goal.Count > 1 && !goal.IsDone && goal.Note.Length == 0)
            words = $"{goal.Got} of {goal.Count} so far";
        return new State(new Sign(mark), words, tone);
    }

    internal void Forget() => this.knownUntil = 0;

    private static List<Gain> Known(Errand errand) => [.. errand.Gains.Where(gain => gain.World != 0)];

    // What the plugin would do, and the words for it if nothing is in the way.
    private (RunKind Kind, string Label, string Explanation) Describe(Errand errand)
    {
        if (errand.Way is not { Container: 0 } way || errand.Turn > Turn.Later || book.Judge == null)
            return default;
        if (way.IsMarket)
            return errand.Gains.Any(gain => gain.World != 0) ? (RunKind.Market, "Buy", "Goes to a market board and buys it for you.\nYou choose what, and how much it may cost.") : default;
        if (way.Duty != 0 && errand.Turn == Turn.Now)
            return this.Find(way.Duty).CanRun ? (RunKind.Duty, "Run it", "AutoDuty plays this duty for you until you have everything from it.\nYou choose who you play with first.") : default;
        if (this.QuestFor(errand) is not 0 and var quest)
            return crew.Quests.IsThere ? (RunKind.Quests, this.LineTo(quest)!.Left == 1 ? "Do the quest" : "Do the quests", "Questionable plays them for you, one after the other.") : default;
        if (errand.Place is not { Npc: not 0, Person.Length: > 0 } place || way.Kind is not (WayKind.Vendor or WayKind.GrandCompany or WayKind.Exchange or WayKind.Upgrade or WayKind.Event or WayKind.Achievement)
            || errand.Needs.Any(need => need.Kind != NeedKind.Zone && book.Has(need) == false))
            return default;
        return this.CanBuy(errand) ? (RunKind.Visit, errand.Gains.All(gain => gain.Prices.All(price => price.Item == Price.Gil)) ? "Buy" : "Trade", $"Goes to {place.Person} and gets it for you.\nYou choose first.")
            : crew.Traveller.IsThere ? (RunKind.Visit, "Go there", $"Takes you to {place.Person}.\nYou do the rest.") : default;
    }

    private string ObstacleTo(Errand errand, RunKind kind)
    {
        if (kind == RunKind.Quests)
            return this.LineTo(this.QuestFor(errand)) is { } line && !this.KnowsWay(line.Quest) ? $"Questionable does not know the way through {line.Next}." : string.Empty;
        if (kind == RunKind.Visit && book.Has(errand.Place!.Visit) == false)
            return $"{errand.Place.Visit.Missing}.";

        // With a choice of several things, some of them may be cheap enough.
        return kind is RunKind.Market or RunKind.Visit && errand.Gains.All(gain => this.LackFor(gain.Prices) != null) ? $"You do not have enough for it yet: it takes {book.Finder!.InWords(this.LackFor(errand.Gains[0].Prices)!.Value)}." : string.Empty;
    }

    // The first thing the character does not have enough of.
    private Price? LackFor(IEnumerable<Price> prices)
        => prices.GroupBy(price => price.Item).Select(same => new Price(same.Key, (uint)Math.Min(uint.MaxValue, same.Sum(price => (long)price.Count)))).Where(price => book.Judge!.CountOf(price.Item) < price.Count).Cast<Price?>().FirstOrDefault();

    // The quest that gives it, or one that has to be done before. 0 if there is nothing like that.
    private uint QuestFor(Errand errand)
    {
        if (errand.Way is not { } way)
            return 0;
        if (way.Quest != 0)
            return this.LineTo(way.Quest) != null && !errand.Needs.Any(need => need.Final && book.Has(need) == false) ? way.Quest : 0;
        return errand.Needs.Concat(way.Needs).Where(need => need is { Quest: not 0, Final: false } && book.Has(need) == false && this.LineTo(need.Quest) != null).Select(need => need.Quest).FirstOrDefault();
    }

    private QuestLine? LineTo(uint quest) => book.Judge?.QuestsTo(quest);

    private bool IsDone(uint quest) => book.Has(new Need(NeedKind.Quest, quest, string.Empty)) == true;

    private bool KnowsWay(uint quest)
    {
        this.ForgetOld();
        return this.quests.TryGetValue(quest, out var knows) ? knows : this.quests[quest] = crew.Quests.KnowsWay(quest);
    }

    private List<Gain> Kept(Errand errand) => [.. errand.Gains.Where(gain => !this.leftOut.Contains(gain.Item))];

    private List<Ware> WaresOf(Errand errand) => [.. errand.Gains.Select(gain => new Ware(gain.Item, gain.Count, errand.Way!.Kind != WayKind.Event && gain.Prices is [var price] ? crew.PurseOf(price.Item) : null))];

    private bool CanBuy(Errand errand) => crew.Shopper.IsThere && this.WaresOf(errand).Any(ware => ware.Purse != null);

    // Those the player can leave out. Without a choice there are none.
    private List<Pick> PicksOf(IReadOnlyList<Gain> gains)
        => gains.Count < 2 ? [] : [.. gains.Select(gain =>
        {
            var (name, icon) = pieces.Shown(PieceKind.Gear, gain.Item);
            return new Pick(gain.Item, gain.Count > 1 ? $"{gain.Count} × {name}" : name, icon, gain.Prices is [var price] ? Words.Number(price.Count) : string.Empty, !this.leftOut.Contains(gain.Item));
        })];

    private string NamesOf(IReadOnlyList<Gain> gains) => gains is [{ Count: 1 } only] ? pieces.Shown(PieceKind.Gear, only.Item).Name : $"{gains.Sum(gain => gain.Count)} things";

    // Of several together, the tax can be a little more than for each alone.
    private static long MostFor(Gain gain, int extra) => (gain.Prices.Sum(price => (long)price.Count) * (100 + extra) / 100) + (gain.Count > 1 ? gain.Count : 0);

    // The helpers come and go.
    private void ForgetOld()
    {
        if (Environment.TickCount64 <= this.knownUntil)
            return;
        this.duties.Clear();
        this.quests.Clear();
        this.knownUntil = Environment.TickCount64 + Fresh;
    }

    private (DutyFacts? Facts, bool CanRun) Find(uint duty)
    {
        this.ForgetOld();
        if (!this.duties.TryGetValue(duty, out var found))
            this.duties[duty] = found = crew.FactsOf(duty) is { } facts ? (facts, crew.Duties.KnowsWay(facts.Territory)) : default;
        return found;
    }

    private Question AboutPrice(Errand errand)
    {
        var all = Known(errand);
        var gains = all.FindAll(gain => !this.leftOut.Contains(gain.Item));
        var price = (uint)Math.Min(uint.MaxValue, gains.SelectMany(gain => gain.Prices).Sum(one => (long)one.Count));
        var away = gains.Select(gain => gain.World).Distinct().Where(world => world != crew.Me.World).Select(crew.WorldName).ToList();
        var about = gains.Count == 0 ? "Nothing is chosen." : $"{this.NamesOf(gains)} for {Words.Gil(price)}, as Universalis says."
            + (away.Count == 0 ? string.Empty : $" It visits {(away.Count == 1 ? away[0] : $"{string.Join(", ", away.SkipLast(1))} and {away[^1]}")}, then comes back.")
            + (all.Count < errand.Gains.Count ? " It leaves out what has no known price." : string.Empty);
        var obstacle = gains.Count == 0 ? NothingChosen : this.LackFor(gains.SelectMany(gain => gain.Prices)) is { } lack ? $"You have {Words.Gil(book.Judge!.CountOf(lack.Item))}." : crew.ObstacleToShopping([.. gains.Select(gain => gain.World)]);
        return new Question(RunKind.Market, all.Count > 1 ? "What to buy, and for how much?" : "How much may it cost?", about, obstacle, this.PicksOf(all), [.. Extras.Select(extra => extra == 0
            ? new Choice("Not more than that", $"At most {Words.Gil(Total(extra))}. It leaves out what costs more now.", true)
            : new Choice($"Up to {extra}% more", $"At most {Words.Gil(Total(extra))}, if the prices went up.", true))], "Buy");

        uint Total(int extra) => (uint)Math.Min(uint.MaxValue, gains.Sum(gain => MostFor(gain, extra)));
    }

    private Question AboutVisit(Errand errand)
    {
        var gains = this.Kept(errand);
        var chosen = errand with { Gains = gains };
        var wares = this.WaresOf(chosen).FindAll(ware => ware.Purse != null);
        var prices = gains.SelectMany(gain => gain.Prices).GroupBy(price => price.Item).Select(same => new Price(same.Key, (uint)Math.Min(uint.MaxValue, same.Sum(price => (long)price.Count)))).ToList();
        var (place, finder) = (errand.Place!, book.Finder!);
        var about = gains.Count == 0 ? "Nothing is chosen." : $"{this.NamesOf(gains)} from {place.Person} in {place.Zone}{(prices.Count > 0 ? $", for {string.Join(" and ", prices.Select(finder.InWords))}" : string.Empty)}.";
        var lack = this.LackFor(prices);
        var obstacle = gains.Count == 0 ? NothingChosen : crew.Me.IsInDuty ? "You are in a duty at the moment." : lack is { } price ? $"You have {finder.InWords(price with { Count = book.Judge!.CountOf(price.Item) })}." : string.Empty;
        var buying = crew.Shopper.Obstacle is { Length: > 0 } trouble ? trouble : wares.Count == 0 && gains.Count > 0 ? "Knightshopper does not know how to pay for this." : string.Empty;
        return new Question(RunKind.Visit, "How do you want to get it?", about, obstacle, this.PicksOf(errand.Gains),
        [
            new Choice("Get it for me", buying.Length > 0 ? buying : wares.Count < gains.Count ? $"Knightshopper buys {wares.Count} of them. For the others it takes you there." : "Knightshopper goes there and pays.", buying.Length == 0),
            new Choice("Only take me there", crew.Traveller.IsThere ? $"You do the rest at {place.Person}." : VendorTrip.NoTraveller, crew.Traveller.IsThere),
        ], "Start");
    }

    private Question? AboutQuests(Errand errand)
    {
        var quest = this.QuestFor(errand);
        if (this.LineTo(quest) is not { } line)
            return null;
        var (isReward, things) = (quest == errand.Way!.Quest, this.NamesOf(errand.Gains));
        var name = book.Finder!.AboutQuest(quest).Name;
        var about = (line.Left == 1 ? $"Questionable plays {name} for you." : $"Questionable plays {line.Left} quests for you, one after the other. It starts with {line.Next} and ends with {name}.")
            + (isReward ? $" That gives you {things}. If you can choose a reward, the plugin takes this one." : $" After that you can get {things}.")
            + " Some steps may need you, a higher level or another job.";
        return new Question(RunKind.Quests, line.Left == 1 ? "Do this quest?" : "Do these quests?", about, crew.Me.IsInDuty ? "You are in a duty at the moment." : crew.Quests.Obstacle, [], [], "Start");
    }

    private Question? AboutCompany(Errand errand)
    {
        if (this.Find(errand.Way!.Duty).Facts is not { } duty)
            return null;
        var what = errand.Gains.Count == 1 ? pieces.Shown(PieceKind.Gear, errand.Gains[0].Item).Name : $"all {errand.Gains.Count} things";
        var level = duty.Level + 10 > crew.Me.Level ? $"Level {crew.Me.Level} may be too low for it." : $"You are level {crew.Me.Level}, and it is for {duty.Level}.";
        return new Question(RunKind.Duty, "Who do you play with?", $"{errand.Title}, again and again until you have {what}.", crew.Duties.Obstacle, [],
        [
            For(Company.Npcs, "With the game's characters", $"Duty Support.{(duty.ItemLevel > 0 ? $" Needs item level {duty.ItemLevel}." : string.Empty)} Takes the longest."),
            For(Company.Alone, crew.Me.Party > 1 ? "Your party, without limits" : "Alone", $"Unrestricted party. {level}"),
            For(Company.Party, "With your own party", $"All {duty.Party} of you, with level sync. You have to be the leader."),
        ], "Start");

        Choice For(Company with, string title, string detail) => duty.Obstacle(with, crew.Me) is { Length: > 0 } obstacle ? new Choice(title, obstacle, false) : new Choice(title, detail, true);
    }
}
