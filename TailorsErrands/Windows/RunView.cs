using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using TailorsErrands.Automation;
using TailorsErrands.Errands;
using TailorsErrands.Looks;
using TailorsErrands.Ways;

namespace TailorsErrands.Windows;

/// <summary>
/// Has the plugin run an errand. Before it starts, a slip of paper asks what only the player can decide. Then a page shows how it goes, in place of the pieces next to the card.
/// </summary>
public sealed class RunView(Stage stage, PieceList pieces, Runner runner, Crew crew, Configuration configuration)
{
    private const float Left = 578, Right = 1040, Top = 318;
    private const long Fresh = 5_000; // milliseconds
    private static readonly int[] Extras = [0, 10, 25]; // percent

    private readonly Dictionary<uint, (DutyFacts? Facts, bool CanRun)> duties = [];
    private long dutiesUntil;
    private (Look Look, Errand Errand)? asked;
    private int chosen;
    private Look? shown; // the look with the errand that the runner works on

    /// <summary>The slip of paper is on the page.</summary>
    public bool IsAsking => this.asked != null;

    public bool IsOpen(Look look) => this.shown == look;

    /// <summary>The button of an errand, if the plugin can run it for the player.</summary>
    /// <returns>Where the words next to it have to end.</returns>
    public float DrawButton(Look look, Errand errand, float end, float middle)
    {
        var label = this.LabelFor(errand);
        if (label.Length == 0)
            return end;
        var left = end - stage.WidthOfSmallButton(label);
        var x = left;
        if (stage.SmallButton(label, true, ref x, middle, "run", works: !runner.IsWorking))
            this.Ask(look, errand);
        if (ImGui.IsItemHovered())
        {
            stage.Tooltip(runner.IsWorking ? "One errand at a time. The plugin is still busy with another one."
                : errand.Way!.IsMarket ? "Goes to a market board and buys it for you.\nYou choose how much it may cost first."
                : "AutoDuty plays this duty for you until you have everything from it.\nYou choose who you play with first.");
        }

        return left - 5;
    }

    /// <summary>The line above the page.</summary>
    public void DrawHeading(float x, float middle)
    {
        if (stage.Button("‹ Look", true, ref x, middle, !runner.IsWorking))
            this.Close();
        stage.Write("An errand for you", Style.Title, Ink.Dark, x + 10, middle + 7);
    }

    public void Draw()
    {
        if (runner.Job is not { } job)
        {
            this.Close();
            return;
        }

        stage.List("run", Left, Top, Right - Left, 852 - Top, (x, y, end) =>
        {
            var way = crew.Traveller.Status;
            var (mark, detail) = runner.State switch
            {
                RunState.Done => ("mark-good", "You have everything."),
                RunState.Stopped => ("mark-none", runner.Problem),
                _ => ("mark-wait", $"{job.Doing}{(way.Length > 0 ? $": {way.ToLowerInvariant()}" : string.Empty)}..."),
            };
            y = stage.Row(mark, job.Title, detail, x, y, end) + 4;
            foreach (var goal in job.Goals)
            {
                stage.Wide("line", x + 2, y - 4, end - x - 2, 30);
                y = this.DrawGoal(goal, x, y + 6, end);
            }

            return runner.IsWorking ? stage.Write("It goes on while this window is closed. /errands stop ends it, too.", Style.Detail, Ink.Soft, x + 4, y + 24, end) : y;
        });
        var left = Left;
        if (runner.IsWorking)
        {
            if (stage.Button("Stop", true, ref left, 881))
                runner.Stop();
        }
        else if (stage.Button(runner.State == RunState.Done ? "Done" : "OK", true, ref left, 881))
        {
            this.Close();
        }
    }

    /// <summary>The slip of paper, on top of everything else on the page.</summary>
    public void DrawQuestion()
    {
        if (this.asked is not var (look, errand))
            return;
        if (errand.Way!.IsMarket)
            this.AskPrice(look, errand);
        else
            this.AskCompany(look, errand);
    }

    private string LabelFor(Errand errand) => errand switch
    {
        { Turn: Turn.Now, Way.IsMarket: true } when errand.Gains.Any(gain => gain.World != 0) => "Buy",
        { Turn: Turn.Now, Way.Duty: not 0 and var duty } when this.Find(duty).CanRun => "Run it",
        _ => string.Empty,
    };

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

    private void Ask(Look look, Errand errand)
    {
        this.asked = (look, errand);
        if (errand.Way!.IsMarket)
        {
            this.chosen = Math.Max(0, Array.IndexOf(Extras, configuration.ExtraCost));
            return;
        }

        // What the player took the last time, if that works here.
        var open = Enum.GetValues<Company>().Where(with => this.Find(errand.Way.Duty).Facts!.Obstacle(with, crew.Me).Length == 0).ToList();
        this.chosen = (int)(open.Contains(configuration.Company) || open.Count == 0 ? configuration.Company : open[0]);
    }

    private void Begin(Look look, IJob job)
    {
        this.asked = null;
        configuration.Save();
        if (runner.Start(job))
            this.shown = look;
    }

    private void Close()
    {
        this.shown = null;
        runner.Reset();
    }

    private void AskPrice(Look look, Errand errand)
    {
        var gains = errand.Gains.Where(gain => gain.World != 0).ToList();
        var price = (uint)Math.Min(uint.MaxValue, gains.SelectMany(gain => gain.Prices).Sum(one => (long)one.Count));
        var away = gains.Select(gain => gain.World).Distinct().Where(world => world != crew.Me.World).Select(crew.WorldName).ToList();
        var about = $"{(gains is [{ Count: 1 } only] ? pieces.Shown(PieceKind.Gear, only.Item).Name : $"{gains.Sum(gain => gain.Count)} things")} for {Words.Gil(price)}, as Universalis says."
            + (away.Count == 0 ? string.Empty : $" It visits {(away.Count == 1 ? away[0] : $"{string.Join(", ", away.SkipLast(1))} and {away[^1]}")}, then comes back.")
            + (gains.Count < errand.Gains.Count ? " It leaves out what has no known price." : string.Empty);
        var choices = Extras.Select(extra => extra == 0 ? ("Not more than that", $"At most {Words.Gil(Total(extra))}. It leaves out what costs more now.", true) : ($"Up to {extra}% more", $"At most {Words.Gil(Total(extra))}, if the prices went up.", true)).ToList();
        if (!this.DrawSlip("How much may it cost?", about, crew.ObstacleToShopping([.. gains.Select(gain => gain.World)]), choices, "Buy"))
            return;
        configuration.ExtraCost = Extras[this.chosen];
        this.Begin(look, crew.Shopping([.. gains.Select(gain => new Purchase(gain.Item, gain.Count, gain.World, MostFor(gain, configuration.ExtraCost)))]));

        uint Total(int extra) => (uint)Math.Min(uint.MaxValue, gains.Sum(gain => MostFor(gain, extra)));

        // Of several together, the tax can be a little more than for each alone.
        static long MostFor(Gain gain, int extra) => (gain.Prices.Sum(price => (long)price.Count) * (100 + extra) / 100) + (gain.Count > 1 ? gain.Count : 0);
    }

    private void AskCompany(Look look, Errand errand)
    {
        var duty = this.Find(errand.Way!.Duty).Facts;
        if (duty == null)
        {
            this.asked = null;
            return;
        }

        var what = errand.Gains.Count == 1 ? pieces.Shown(PieceKind.Gear, errand.Gains[0].Item).Name : $"all {errand.Gains.Count} things";
        var level = duty.Level + 10 > crew.Me.Level ? $"Level {crew.Me.Level} may be too low for it." : $"You are level {crew.Me.Level}, and it is for {duty.Level}.";
        var choices = new[]
        {
            Choice(Company.Npcs, "With the game's characters", $"Duty Support.{(duty.ItemLevel > 0 ? $" Needs item level {duty.ItemLevel}." : string.Empty)} Takes the longest."),
            Choice(Company.Alone, crew.Me.Party > 1 ? "Your party, without limits" : "Alone", $"Unrestricted party. {level}"),
            Choice(Company.Party, "With your own party", $"All {duty.Party} of you, with level sync. You have to be the leader."),
        };
        if (!this.DrawSlip("Who do you play with?", $"{errand.Title}, again and again until you have {what}.", crew.Duties.Obstacle, choices, "Start"))
            return;
        configuration.Company = (Company)this.chosen;
        this.Begin(look, crew.Farm(duty, errand.Title, configuration.Company, [.. errand.Gains.Select(gain => (gain.Item, gain.Count))]));

        (string, string, bool) Choice(Company with, string title, string detail) => duty.Obstacle(with, crew.Me) is { Length: > 0 } obstacle ? (title, obstacle, false) : (title, detail, true);
    }

    /// <param name="obstacle">Why nothing of it works at the moment. Empty if it does.</param>
    /// <returns>Whether the player wants it to start.</returns>
    private bool DrawSlip(string title, string about, string obstacle, IReadOnlyList<(string Title, string Detail, bool Works)> choices, string start)
    {
        const float Left = 356, Width = 560, Room = 484, Middle = Left + (Width / 2), Row = 62, Line = 24;
        var said = stage.Wrap(about, Style.Detail, Room);
        var warning = obstacle.Length == 0 ? [] : stage.Wrap(obstacle, Style.Detail, Room);
        float first = 84 + (said.Count * Line), below = first + (choices.Count * Row) + (warning.Count * Line), height = below + 92, top = MathF.Round(612 - (height / 2));

        // The lists on the page are windows of their own, so this has to be one to be in front of them.
        ImGui.SetCursorScreenPos(stage.At(Left, top));
        using var slip = ImRaii.Child("question", new Vector2(Width, height) * stage.Scale, false, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (!slip)
            return false;
        stage.Tall("note", Left, top, height, 50);
        Centred(title, Style.Title, Ink.Dark, top + 60);
        foreach (var (i, line) in said.Index())
            Centred(line, Style.Detail, Ink.Soft, top + 88 + (i * Line));
        foreach (var (i, choice) in choices.Index())
        {
            const float Side = 38;
            var y = top + first + (i * Row);
            var (clicked, hovered, _) = stage.Area($"choice {i}", Left + Side, y, Width - (2 * Side), Row - 4);
            if (hovered && choice.Works)
                stage.Glow(new Vector2(Left + Side, y), new Vector2(Left + Width - Side, y + Row - 4), 8);
            else if (hovered)
                ImGui.SetMouseCursor(ImGuiMouseCursor.Arrow);
            if (clicked && choice.Works)
                this.chosen = i;
            stage.Dot(Left + Side + 24, y + 29, 10, this.chosen == i && choice.Works ? Ink.Chosen : null);
            stage.Write(choice.Title, Style.Status, choice.Works ? Ink.Dark : Ink.Soft, Left + Side + 50, y + 25);
            stage.Write(stage.Fit(choice.Detail, Style.Detail, Width - (2 * Side) - 58), Style.Detail, Ink.Soft, Left + Side + 50, y + 47);
        }

        foreach (var (i, line) in warning.Index())
            Centred(line, Style.Detail, Ink.Warning, top + below - ((warning.Count - i - 1) * Line) - 4);
        const string Cancel = "Cancel";
        var x = Middle - ((stage.WidthOfButton(start) + 6 + stage.WidthOfButton(Cancel)) / 2);
        var starts = stage.Button(start, true, ref x, top + height - 52, obstacle.Length == 0 && choices[this.chosen].Works);
        if (stage.Button(Cancel, false, ref x, top + height - 52))
            this.asked = null;
        return starts;

        void Centred(string text, Style style, Vector4 colour, float baseline) => stage.Write(text, style, colour, Middle - (stage.WidthOf(text, style) / 2), baseline);
    }

    /// <returns>Where the next one starts.</returns>
    private float DrawGoal(Goal goal, float x, float y, float end)
    {
        const float Side = 44, Indent = Side + 14;
        var (name, icon) = pieces.Shown(PieceKind.Gear, goal.Item);
        var (mark, colour, words) = goal switch
        {
            { IsDone: true } => ("mark-good", Ink.Good, goal.Note),
            { Note.Length: > 0 } => ("mark-none", Ink.Warning, goal.Note),
            { IsNext: true } => ("mark-old", Ink.Dark, "On it"),
            _ when runner.IsWorking => ("mark-wait", Ink.Soft, "Comes next"),
            _ => ("mark-none", Ink.Soft, "Not there"),
        };
        if (goal.Count > 1 && !goal.IsDone && goal.Note.Length == 0)
            words = $"{goal.Got} of {goal.Count} so far";
        stage.Icon(icon, x + 2, y + 4, Side);
        var next = stage.Write(goal.Count > 1 ? $"{goal.Count} × {name}" : name, Style.Status, Ink.Dark, x + Indent, y + 21, end);
        next = stage.Signed(new Sign(mark), words, colour, x + Indent, next, end);
        return MathF.Max(next - 8, y + Side + 14);
    }
}
