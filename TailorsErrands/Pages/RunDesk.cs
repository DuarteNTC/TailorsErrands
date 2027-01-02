using System;
using System.Collections.Generic;
using System.Linq;
using TailorsErrands.Automation;
using TailorsErrands.Errands;
using TailorsErrands.Looks;
using TailorsErrands.Ways;

namespace TailorsErrands.Pages;

/// <summary>What only the player can decide about an errand before the plugin runs it.</summary>
/// <param name="Obstacle">Why nothing of it works at the moment. Empty if it does.</param>
/// <param name="Start">The words on the button.</param>
public sealed record Question(bool IsMarket, string Title, string About, string Obstacle, IReadOnlyList<Choice> Choices, string Start);

public sealed record Choice(string Title, string Detail, bool Works);

/// <summary>Has the plugin run an errand: what it asks before, and how it goes.</summary>
public sealed class RunDesk(PieceFacts pieces, Runner runner, Crew crew, Configuration configuration)
{
    public const string Busy = "One errand at a time. The plugin is still busy with another one.";

    /// <summary>What the page says while an errand runs.</summary>
    public const string GoesOn = "It goes on while this window is closed. /errands stop ends it, too.";

    private const long Fresh = 5_000; // milliseconds
    private static readonly int[] Extras = [0, 10, 25]; // percent

    private readonly Dictionary<uint, (DutyFacts? Facts, bool CanRun)> duties = [];
    private long dutiesUntil;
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
                RunState.Done => "You have everything.",
                RunState.Stopped => runner.Problem,
                _ => $"{runner.Job?.Doing}{(way.Length > 0 ? $": {way.ToLowerInvariant()}" : string.Empty)}...",
            };
        }
    }

    /// <summary>The character is there right now. A row in the World sheet.</summary>
    public uint World => crew.Me.World;

    public string NameOf(uint world) => crew.WorldName(world);

    /// <summary>The words on the button of an errand. Empty if the plugin can not run it.</summary>
    public string LabelFor(Errand errand) => errand switch
    {
        { Turn: Turn.Now, Way.IsMarket: true } when errand.Gains.Any(gain => gain.World != 0) => "Buy",
        { Turn: Turn.Now, Way.Duty: not 0 and var duty } when this.Find(duty).CanRun => "Run it",
        _ => string.Empty,
    };

    public string ExplanationOf(Errand errand) => runner.IsWorking ? Busy
        : errand.Way!.IsMarket ? "Goes to a market board and buys it for you.\nYou choose how much it may cost first."
        : "AutoDuty plays this duty for you until you have everything from it.\nYou choose who you play with first.";

    public void Ask(Look look, Errand errand)
    {
        this.asked = (look, errand);
        if (errand.Way!.IsMarket)
        {
            this.Chosen = Math.Max(0, Array.IndexOf(Extras, configuration.ExtraCost));
            return;
        }

        // What the player took the last time, if that works here.
        var open = Enum.GetValues<Company>().Where(with => this.Find(errand.Way.Duty).Facts!.Obstacle(with, crew.Me).Length == 0).ToList();
        this.Chosen = (int)(open.Contains(configuration.Company) || open.Count == 0 ? configuration.Company : open[0]);
    }

    public void Cancel() => this.asked = null;

    /// <summary>What to ask at this moment, or null.</summary>
    public Question? Question
    {
        get
        {
            if (this.asked is not var (_, errand))
                return null;
            var question = errand.Way!.IsMarket ? this.AboutPrice(errand) : this.AboutCompany(errand);
            if (question == null)
                this.asked = null;
            return question;
        }
    }

    /// <summary>The player agreed to what they chose.</summary>
    public void Begin()
    {
        if (this.asked is not var (look, errand))
            return;
        IJob job;
        if (errand.Way!.IsMarket)
        {
            configuration.ExtraCost = Extras[this.Chosen];
            job = crew.Shopping([.. Known(errand).Select(gain => new Purchase(gain.Item, gain.Count, gain.World, MostFor(gain, configuration.ExtraCost)))]);
        }
        else if (this.Find(errand.Way.Duty).Facts is { } duty)
        {
            configuration.Company = (Company)this.Chosen;
            job = crew.Farm(duty, errand.Title, configuration.Company, [.. errand.Gains.Select(gain => (gain.Item, gain.Count))]);
        }
        else
        {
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

    internal void ForgetDuties() => this.dutiesUntil = 0;

    private static List<Gain> Known(Errand errand) => [.. errand.Gains.Where(gain => gain.World != 0)];

    // Of several together, the tax can be a little more than for each alone.
    private static long MostFor(Gain gain, int extra) => (gain.Prices.Sum(price => (long)price.Count) * (100 + extra) / 100) + (gain.Count > 1 ? gain.Count : 0);

    private (DutyFacts? Facts, bool CanRun) Find(uint duty)
    {
        if (Environment.TickCount64 > this.dutiesUntil)
        {
            this.duties.Clear(); // AutoDuty comes and goes
            this.dutiesUntil = Environment.TickCount64 + Fresh;
        }

        if (!this.duties.TryGetValue(duty, out var found))
            this.duties[duty] = found = crew.FactsOf(duty) is { } facts ? (facts, crew.Duties.KnowsWay(facts.Territory)) : default;
        return found;
    }

    private Question AboutPrice(Errand errand)
    {
        var gains = Known(errand);
        var price = (uint)Math.Min(uint.MaxValue, gains.SelectMany(gain => gain.Prices).Sum(one => (long)one.Count));
        var away = gains.Select(gain => gain.World).Distinct().Where(world => world != crew.Me.World).Select(crew.WorldName).ToList();
        var about = $"{(gains is [{ Count: 1 } only] ? pieces.Shown(PieceKind.Gear, only.Item).Name : $"{gains.Sum(gain => gain.Count)} things")} for {Words.Gil(price)}, as Universalis says."
            + (away.Count == 0 ? string.Empty : $" It visits {(away.Count == 1 ? away[0] : $"{string.Join(", ", away.SkipLast(1))} and {away[^1]}")}, then comes back.")
            + (gains.Count < errand.Gains.Count ? " It leaves out what has no known price." : string.Empty);
        return new Question(true, "How much may it cost?", about, crew.ObstacleToShopping([.. gains.Select(gain => gain.World)]), [.. Extras.Select(extra => extra == 0
            ? new Choice("Not more than that", $"At most {Words.Gil(Total(extra))}. It leaves out what costs more now.", true)
            : new Choice($"Up to {extra}% more", $"At most {Words.Gil(Total(extra))}, if the prices went up.", true))], "Buy");

        uint Total(int extra) => (uint)Math.Min(uint.MaxValue, gains.Sum(gain => MostFor(gain, extra)));
    }

    private Question? AboutCompany(Errand errand)
    {
        if (this.Find(errand.Way!.Duty).Facts is not { } duty)
            return null;
        var what = errand.Gains.Count == 1 ? pieces.Shown(PieceKind.Gear, errand.Gains[0].Item).Name : $"all {errand.Gains.Count} things";
        var level = duty.Level + 10 > crew.Me.Level ? $"Level {crew.Me.Level} may be too low for it." : $"You are level {crew.Me.Level}, and it is for {duty.Level}.";
        return new Question(false, "Who do you play with?", $"{errand.Title}, again and again until you have {what}.", crew.Duties.Obstacle,
        [
            For(Company.Npcs, "With the game's characters", $"Duty Support.{(duty.ItemLevel > 0 ? $" Needs item level {duty.ItemLevel}." : string.Empty)} Takes the longest."),
            For(Company.Alone, crew.Me.Party > 1 ? "Your party, without limits" : "Alone", $"Unrestricted party. {level}"),
            For(Company.Party, "With your own party", $"All {duty.Party} of you, with level sync. You have to be the leader."),
        ], "Start");

        Choice For(Company with, string title, string detail) => duty.Obstacle(with, crew.Me) is { Length: > 0 } obstacle ? new Choice(title, obstacle, false) : new Choice(title, detail, true);
    }
}
