using System;
using System.Collections.Generic;
using System.Linq;
using TailorsErrands.Automation;

/// <summary>A character who does what a check says.</summary>
internal sealed class PretendAdventurer : IAdventurer
{
    public ulong Character { get; set; } = 1;

    public uint World { get; set; } = 63;

    public bool IsFree { get; set; } = true;

    public bool IsInDuty { get; set; }

    public int DutiesDone { get; set; }

    public uint Level { get; set; } = 100;

    public int Party { get; set; } = 1;

    public uint Gil { get; set; } = 1_000_000;

    public uint Room { get; set; } = 30;

    public float Condition { get; set; } = 100;

    public Dictionary<uint, uint> Bags { get; } = [];

    /// <summary>What the character wanted out of a coffer.</summary>
    public HashSet<uint> Rolls { get; } = [];

    public uint CountOf(uint item) => this.Bags.GetValueOrDefault(item);

    public void RollFor(uint item) => this.Rolls.Add(item);

    /// <summary>Called when the character talks to somebody.</summary>
    public Action<uint> Talk { get; set; } = _ => { };

    public void TalkTo(uint person) => this.Talk(person);
}

/// <summary>Stands in for MappingTheRealm. Each trip takes two moments.</summary>
internal sealed class PretendTraveller(PretendAdventurer me, PretendBoard board) : ITraveller
{
    private Action? arrive;
    private int arrivesIn;

    /// <summary>By world: why there is no way to it. 0 stands for the market board.</summary>
    public Dictionary<uint, string> Blocked { get; } = [];

    /// <summary>The player takes over on the next trip.</summary>
    public bool IsInterrupted { get; set; }

    public bool IsThere { get; set; } = true;

    public bool IsOnTheWay { get; private set; }

    public bool WasStopped { get; private set; }

    public string Status => this.IsOnTheWay ? "Teleporting" : string.Empty;

    public string Problem { get; private set; } = string.Empty;

    public void GoToBoard()
    {
        board.Clicks.Add("go to board");
        this.Go(0, () => board.IsNear = true);
    }

    public void GoToWorld(uint world)
    {
        board.Clicks.Add($"go to {world}");
        this.Go(world, () => (me.World, board.IsNear) = (world, false));
    }

    public void GoToPerson(uint person)
    {
        board.Clicks.Add($"go to person {person}");
        this.Go(person, () => { });
    }

    public void Stop()
    {
        if (this.IsOnTheWay)
            board.Clicks.Add("stop walking");
        this.IsOnTheWay = false;
    }

    public void Tick()
    {
        if (!this.IsOnTheWay || this.arrivesIn-- > 0)
            return;
        this.IsOnTheWay = false;
        if (!this.WasStopped && this.Problem.Length == 0)
            this.arrive!();
    }

    private void Go(uint to, Action arrive)
    {
        (this.arrive, this.arrivesIn, this.IsOnTheWay) = (arrive, 2, true);
        (this.WasStopped, this.Problem) = (this.IsInterrupted, this.Blocked.GetValueOrDefault(to, string.Empty));
    }
}

/// <summary>Stands in for the market board and its windows. Behaves the way the game does, as far as that was read from its code.</summary>
internal sealed class PretendBoard(PretendAdventurer me) : IMarketBoard
{
    private readonly Queue<Question> questions = [];
    private uint searched, found, chosen;
    private Offer? taken;
    private int wait = -1;
    private Action? next;

    /// <summary>Everything that was asked of the game, or of another plugin.</summary>
    public List<string> Clicks { get; } = [];

    /// <summary>What is for sale, by world and item.</summary>
    public Dictionary<(uint World, uint Item), List<Offer>> Shelves { get; } = [];

    /// <summary>What the game says instead of selling an offer. A row in the LogMessage sheet.</summary>
    public Dictionary<ulong, uint> Refusals { get; } = [];

    /// <summary>Offers the game does not even ask about.</summary>
    public HashSet<ulong> Silent { get; } = [];

    /// <summary>What the game asks after the question about the price, with a box to tick.</summary>
    public Dictionary<uint, Subject> Warnings { get; } = [];

    /// <summary>What the game asks before the one about the price.</summary>
    public Dictionary<uint, Subject> EarlyWarnings { get; } = [];

    /// <summary>Another plugin says yes to every question.</summary>
    public bool IsAnswered { get; set; }

    /// <summary>What the question says on top of the price in the list.</summary>
    public long Surprise { get; set; }

    /// <summary>The box in its question does not take a tick.</summary>
    public bool IsBroken { get; set; }

    /// <summary>It does not open.</summary>
    public bool IsStuck { get; set; }

    public Action<uint> Say { get; set; } = _ => { };

    public bool IsNear { get; set; } = true;

    public bool IsOpen { get; set; }

    public bool ShowsOffers { get; private set; }

    public Question? Question => this.questions.TryPeek(out var question) ? question : null;

    public void Sell(uint world, uint item, params (ulong Id, uint Quantity, long Total)[] offers)
        => this.Shelves[(world, item)] = [.. offers.Select((offer, i) => new Offer(offer.Id, i, offer.Quantity, offer.Total))];

    public void Open()
    {
        this.Clicks.Add("open");
        if (this.IsNear && !this.IsStuck)
            this.Soon(() => this.IsOpen = true);
    }

    public void Search(uint item)
    {
        this.Clicks.Add($"search {item}");
        (this.searched, this.found) = (item, 0);
        this.Soon(() => this.found = this.searched);
    }

    public bool Found(uint item) => this.IsOpen && this.found == item;

    public void Choose(uint item)
    {
        this.Clicks.Add($"choose {item}");
        if (this.ShowsOffers || this.found != item)
            return;
        (this.ShowsOffers, this.chosen) = (true, 0);
        this.Soon(() => this.chosen = item);
    }

    public IReadOnlyList<Offer>? OffersFor(uint item) => this.ShowsOffers && this.chosen == item ? [.. this.Shelf] : null;

    public void Take(Offer offer)
    {
        this.Clicks.Add($"take {offer.Id}");
        if (!this.ShowsOffers || this.questions.Count > 0 || this.Silent.Contains(offer.Id) || !this.Shelf.Contains(offer))
            return;
        this.Soon(() =>
        {
            this.taken = offer;
            if (this.EarlyWarnings.TryGetValue(this.chosen, out var early))
                this.questions.Enqueue(new Question(early, "You know that already. Proceed?"));
            this.questions.Enqueue(new Question(Subject.Other, $"Purchase {offer.Quantity} Thing {this.chosen} for {offer.Total + this.Surprise:N0} gil ({offer.Total / 21:N0} fee included)?"));
            if (this.Warnings.TryGetValue(this.chosen, out var late))
                this.questions.Enqueue(new Question(late, "You cannot equip it. Proceed?", true));
            while (this.IsAnswered && this.questions.Count > 0)
            {
                this.Tick(log: false);
                this.Answer(true);
            }
        });
    }

    public void Answer(bool yes)
    {
        this.Clicks.Add(yes ? "yes" : "no");
        if (this.questions.Count == 0 || (yes && this.Question!.WantsTick)) // its yes does nothing until then
            return;
        this.questions.Dequeue();
        if (!yes)
            this.questions.Clear();
        else if (this.questions.Count == 0)
            this.Soon(() => this.Finish(this.taken!));
    }

    void IMarketBoard.Tick() => this.Tick(log: true);

    public void CloseOffers() => this.ShowsOffers = false;

    public void Close()
    {
        if (this.IsOpen)
            this.Clicks.Add("close");
        this.IsOpen = this.ShowsOffers = false;
    }

    public void Tick()
    {
        if (this.wait >= 0 && this.wait-- == 0)
            this.next!();
    }

    private void Tick(bool log)
    {
        if (log)
            this.Clicks.Add("tick");
        if (this.IsBroken || !this.questions.TryDequeue(out var first))
            return;
        var rest = this.questions.ToList();
        this.questions.Clear();
        this.questions.Enqueue(first with { WantsTick = false });
        rest.ForEach(this.questions.Enqueue);
    }

    private List<Offer> Shelf => this.Shelves.GetValueOrDefault((me.World, this.chosen), []);

    private void Finish(Offer offer)
    {
        if (this.Refusals.TryGetValue(offer.Id, out var refusal))
        {
            this.Say(refusal);
            return;
        }

        me.Gil -= (uint)offer.Total;
        me.Bags[this.chosen] = me.CountOf(this.chosen) + offer.Quantity;
        this.Shelves[(me.World, this.chosen)] = [.. this.Shelf.Where(other => other != offer)];
        this.Say(1687);
    }

    // The game takes a moment for everything.
    private void Soon(Action what) => (this.next, this.wait) = (what, 1);
}

/// <summary>Stands in for AutoDuty. It needs two moments to get in, and two in there.</summary>
internal sealed class PretendHelper(PretendAdventurer me) : IDutyHelper
{
    private int step;

    public List<string> Clicks { get; } = [];

    /// <summary>What comes out of each run.</summary>
    public Func<int, uint[]> Loot { get; set; } = _ => [];

    /// <summary>Called when a run is over.</summary>
    public Action<int> After { get; set; } = _ => { };

    /// <summary>It does not get this far.</summary>
    public int StopsAt { get; set; } = int.MaxValue;

    public bool IsWilling { get; set; } = true;

    public bool CanRepair { get; set; } = true;

    /// <summary>The duty has a loading screen in the middle.</summary>
    public bool HasLoading { get; set; }

    public HashSet<uint> Unknown { get; } = [];

    public int Runs { get; private set; }

    public bool IsThere { get; set; } = true;

    public bool IsIdle => this.step == 0;

    public string Obstacle { get; set; } = string.Empty;

    public bool KnowsWay(uint territory) => !this.Unknown.Contains(territory);

    public bool Start(DutyFacts duty, Company with)
    {
        this.Clicks.Add($"{duty.Duty} {with}");
        if (!this.IsWilling)
            return false;
        this.step = 1;
        this.Runs++;
        return true;
    }

    public void Repair()
    {
        this.Clicks.Add("repair");
        if (this.CanRepair)
            me.Condition = 100;
    }

    public void Stop()
    {
        this.Clicks.Add("stop");
        this.step = 0;
    }

    /// <summary>The player clicks stop in its own window.</summary>
    public void Quit() => this.step = 0;

    public void Tick()
    {
        if (this.step == 0)
            return;
        if (this.step >= 3 && !me.IsInDuty && me.IsFree)
        {
            this.step = 0; // the player left
            return;
        }

        if (++this.step >= this.StopsAt)
        {
            this.step = 0;
            return;
        }

        if (this.step == 3)
            me.IsInDuty = true;
        if (this.HasLoading && this.step is 4 or 5)
            me.IsInDuty = me.IsFree = this.step == 5;
        if (this.step == 5)
        {
            foreach (var item in this.Loot(this.Runs))
                me.Bags[item] = me.CountOf(item) + 1;
        }

        if (this.step < 7)
            return;
        me.DutiesDone++;
        me.IsInDuty = false;
        this.step = 0;
        this.After(this.Runs);
    }
}
