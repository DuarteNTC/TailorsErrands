using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using TailorsErrands.Automation;
using TailorsErrands.Errands;
using TailorsErrands.Looks;
using TailorsErrands.Pages;

namespace TailorsErrands.Gallery;

/// <summary>Has the plugin run an errand. Before it starts, a slip asks what only the player can decide. Then a map shows how far it is.</summary>
internal sealed class RunPage(Easel easel, Session session)
{
    private const float Left = 250, Top = 90, Width = 560, Bottom = 696, Side = 824, End = 1226;

    private readonly RunDesk runs = session.Runs;

    private Palette Ink => easel.Ink;

    public void Draw()
    {
        if (this.runs.Job is not { } job || this.runs.Errand is not { } errand)
        {
            this.runs.Close();
            return;
        }

        easel.Box(Left, Top, Width, Bottom - Top, 0, this.Ink.Page);
        var map = new Cloth(easel, Left, Top + 26, Width, 540);
        if (job is DutyFarm farm)
            this.DrawRing(map, farm);
        else
            this.DrawWorlds(map, errand, session.Pieces, job);
        easel.Down(Left + Width, Top, Bottom - Top);

        // How it stands, what it is for, and the button that ends it.
        const float Button = Bottom - 48;
        var (working, y) = (this.runs.IsWorking, Top + 30f);
        if (working)
            easel.Spinner(Side + 17, y, 34);
        else
            easel.Sign(new Sign(this.runs.State == RunState.Done ? Mark.Good : Mark.Missing), Side + 17, y, 30);
        easel.Line(job.Title, Font.Bold18, this.Ink.Text, Side + 44, y - 9, End);
        y = MathF.Max(easel.Paragraph(this.runs.Detail, Font.Text15, working ? this.Ink.Text2 : this.Ink.Text3, Side + 44, y + 3, End), y + 24) + 12;
        easel.List("goals", Side, y, 1240 - Side, Button - (working ? 52 : 8) - y, (x, at, end) =>
        {
            foreach (var goal in job.Goals)
                at = this.DrawGoal(goal, x, at, end) + 8;
            return at;
        });
        if (working)
        {
            easel.Paragraph(RunDesk.GoesOn, Font.Text14, this.Ink.Text3, Side, Button - 46, End);
            if (easel.Button("Stop", Role.Danger, Side, Button, End - Side, 34))
                this.runs.Stop();
        }
        else if (easel.Button(this.runs.State == RunState.Done ? "Done" : "OK", Role.Primary, Side, Button, End - Side, 34))
        {
            this.runs.Close();
        }
    }

    /// <summary>What to answer before an errand starts, in front of the page.</summary>
    public void DrawQuestion()
    {
        if (this.runs.Question is not { } question)
            return;
        easel.Slip("question", 44, 470, (x, y, end) =>
        {
            y = DrawHeading(easel, question.IsMarket ? Thing.Board : Thing.Gate, question.Title, question.About, x, y, end) + 14;
            foreach (var (i, choice) in question.Choices.Index())
                y = this.DrawChoice(i, choice, x, y, end) + 7;
            if (question.Obstacle.Length > 0)
                y = easel.Paragraph(question.Obstacle, Font.Text14, this.Ink.Bad, x, y, end) + 4;
            y += 7;
            var works = question.Obstacle.Length == 0 && question.Choices[this.runs.Chosen].Works;
            var (starts, cancels) = DrawAnswers(easel, question.Start, "Cancel", y, end, works);
            if (cancels)
                this.runs.Cancel();
            else if (starts)
                this.runs.Begin();
            return y + 32;
        });
    }

    /// <summary>A picture, a title and a few sentences at the top of a slip.</summary>
    /// <param name="face">Shown instead of the thing, if there is one.</param>
    /// <returns>Where it ends.</returns>
    public static float DrawHeading(Easel easel, Thing thing, string title, string about, float x, float y, float end, ImTextureID? face = null)
    {
        const float Picture = 62, Gap = 14;
        var words = x + Picture + Gap;
        var height = (title.Length > 0 ? 29 : 0) + (easel.Wrap(about, Font.Text15, end - words).Count * Easel.HeightOf(Font.Text15));
        var all = MathF.Max(Picture, height);
        if (face is { } texture)
            easel.Picture(texture, x, y + ((all - Picture) / 2), Picture, Picture, 4);
        else
            easel.Thing(thing, x + (Picture / 2), y + (all / 2), Picture, easel.Ink.Pane);
        var at = y + ((all - height) / 2);
        if (title.Length > 0)
        {
            easel.Write(title, Font.Bold20, easel.Ink.Text, words, at + 12);
            at += 29;
        }

        easel.Paragraph(about, Font.Text15, easel.Ink.Text2, words, at, end);
        return y + all;
    }

    /// <summary>The two buttons at the end of a slip.</summary>
    public static (bool First, bool Second) DrawAnswers(Easel easel, string first, string second, float y, float end, bool works = true, Role role = Role.Primary)
    {
        const float Height = 32;
        var x = end - easel.WidthOfButton(first);
        var accepts = easel.Button(first, role, x, y, height: Height, works: works);
        return (accepts, second.Length > 0 && easel.Button(second, Role.Normal, x - 8 - easel.WidthOfButton(second), y, height: Height));
    }

    private float DrawChoice(int number, Choice choice, float x, float y, float end)
    {
        const float Words = 42;
        var detail = easel.Wrap(choice.Detail, Font.Text14, end - x - Words - 12);
        var height = 42 + (detail.Count * 20);
        var (clicked, hovered, _) = easel.Area($"choice {number}", x, y, end - x, height);
        if (hovered && !choice.Works)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Arrow);
        if (clicked && choice.Works)
            this.runs.Chosen = number;
        var (isChosen, share) = (this.runs.Chosen == number && choice.Works, choice.Works ? 1 : 0.5f);
        easel.Card(x, y, end - x, height, isChosen ? this.Ink.Accent : hovered && choice.Works ? this.Ink.Text4 : this.Ink.Line, isChosen ? this.Ink.Field : this.Ink.Window, 5);
        easel.Ring(x + 21, y + (height / 2), 8, (isChosen ? this.Ink.Accent : this.Ink.Text4) with { W = share }, isChosen ? 5 : 2);
        easel.Write(choice.Title, Font.Bold16, this.Ink.Text with { W = share }, x + Words, y + 20);
        foreach (var (i, line) in detail.Index())
            easel.Write(line, Font.Text14, this.Ink.Text3 with { W = choice.Works ? 1 : 0.8f }, x + Words, y + 40 + (i * 20));
        return y + height;
    }

    private float DrawGoal(Goal goal, float x, float y, float end)
    {
        const float Picture = 46, Words = 12 + Picture + 12;
        var (name, icon) = session.Pieces.Shown(PieceKind.Gear, goal.Item);
        var bottom = y;
        easel.Behind(
            () =>
            {
                easel.Item(icon, x + 12, y + 10, Picture);
                easel.Line(goal.Count > 1 ? $"{goal.Count} × {name}" : name, Font.Bold16, this.Ink.Text, x + Words, y + 22, end - 12);
                bottom = MathF.Max(easel.Said(this.runs.StateOf(goal), x + Words, y + 36, end - 12, wraps: true) + 8, y + Picture + 20);
                return goal.IsNext && this.runs.IsWorking;
            },
            isNext => easel.Card(x, y, end - x, bottom - y, isNext ? this.Ink.Accent : this.Ink.Line));
        return bottom;
    }

    // ---- The maps

    /// <summary>The worlds of a shopping trip: from home to each of them, and back.</summary>
    /// <param name="job">Null before it started.</param>
    public void DrawWorlds(Cloth map, Errand errand, PieceFacts pieces, IJob? job = null)
    {
        var home = job != null ? this.runs.Home : this.runs.World;
        var stops = errand.Gains.Where(gain => gain.World != 0).GroupBy(gain => gain.World).OrderByDescending(stop => stop.Key == home).Select(stop => (World: stop.Key, Gains: stop.ToList())).ToList();
        if (stops.Count == 0 || stops[0].World != home)
            stops.Insert(0, (home, []));
        var isles = RoutePage.PlacesFor(stops.Count);
        stops = [.. stops.Take(isles.Count)];
        var states = stops.Select((stop, i) => StateOf(stop.Gains, i)).ToList();
        foreach (var (i, stop) in stops.Index())
            map.Isle(isles[i], (int)stop.World + 7, states[i] == Progress.Off ? Progress.Off : Progress.On);

        // Without its own things to buy, home is only where it starts.
        var reached = states.FindLastIndex(state => state is Progress.Done or Progress.Now or Progress.Bad);
        var knots = isles.Take(stops.Count).Select((isle, i) => isle.Edge(AngleFor(i))).ToList();
        var labels = stops.Select((stop, i) => (Title: home == 0 && i == 0 ? "Your world" : this.runs.NameOf(stop.World), About: AboutStop(stop.Gains, i))).ToList();
        var words = labels.Select((label, i) => map.RoomFor(isles[i].X, isles[i].Y + isles[i].Down + 12, label.Title, label.About, 200)).Concat(isles.Take(stops.Count).Select(RoutePage.RoomOfThing)).ToList();
        for (var i = 1; i <= stops.Count && stops.Count > 1; i++)
        {
            var curve = RoutePage.Between(map, knots[i - 1], knots[i % stops.Count], words);
            map.Thread(curve, job == null ? i == 1 : i <= reached);
            if (job == null ? i == 1 : i == reached && this.runs.IsWorking)
                map.Put(Thing.Needle, curve.On(0.5f).X, curve.On(0.5f).Y, 0.95f, turn: curve.TurnAt(0.5f));
        }

        foreach (var (i, stop) in stops.Index())
        {
            map.Put(stop.Gains.Count == 0 ? Thing.House : Thing.Board, isles[i], states[i] == Progress.Off ? Progress.Off : Progress.On, 0.78f * MathF.Min(1.4f, isles[i].Down / 84), new Vector2(0, -6));
            map.Knot(knots[i], $"{i + 1}", states[i]);
            map.Label(isles[i].X, isles[i].Y + isles[i].Down + 12, labels[i].Title, labels[i].About, 200);
        }

        string AboutStop(List<Gain> gains, int number)
        {
            var things = gains.Count == 0 ? string.Empty : Name(gains[0]) + (gains.Count > 1 ? $" and {gains.Count - 1} more" : string.Empty);
            return number > 0 ? things : things.Length > 0 ? $"Where you are: {things}" : job == null ? "Where you are" : "You come back here";
        }

        string Name(Gain gain) => $"{(gain.Count > 1 ? $"{gain.Count} × " : string.Empty)}{pieces.Shown(PieceKind.Gear, gain.Item).Name}";

        Progress StateOf(List<Gain> gains, int number)
        {
            if (job == null)
                return number == 0 ? Progress.Now : Progress.On;
            var goals = job.Goals.Where(goal => gains.Any(gain => gain.Item == goal.Item)).ToList();
            return goals.TrueForAll(goal => goal.IsDone) ? Progress.Done
                : goals.Exists(goal => goal.IsNext) && this.runs.IsWorking ? Progress.Now
                : goals.Exists(goal => goal is { IsDone: false, Note.Length: > 0 }) ? Progress.Bad : Progress.Off;
        }

        // Towards the middle of the map, but not below the cloth, where the name is.
        float AngleFor(int number)
        {
            if (stops.Count == 1)
                return -0.6f;
            var way = new Vector2(280, 250) - isles[number].Middle;
            var angle = MathF.Atan2(way.Y, way.X);
            const float Below = MathF.PI / 2, Words = 0.95f;
            return MathF.Abs(angle - Below) >= Words ? angle : angle > Below ? Below + Words : Below - Words;
        }
    }

    // One stitch for each run.
    private void DrawRing(Cloth map, DutyFarm farm)
    {
        const int Stitches = 12;
        const float Radius = 218, Step = MathF.Tau / Stitches;
        var middle = new Vector2(280, 262);
        map.Isle(new Isle(middle.X, middle.Y, 142, 128), 83, Progress.On);
        map.Put(Thing.Gate, middle.X, middle.Y - 4, 1.5f);
        var runs = Math.Max(1, farm.Runs);
        var now = (runs - 1) % Stitches;
        for (var i = 0; i < Stitches; i++)
        {
            if (i == now)
                continue;
            var points = new List<Vector2>();
            for (var part = 0; part <= 6; part++)
                points.Add(On((i * Step) + 0.12f + (part * (Step - 0.24f) / 6)));
            map.Stitch(points, 12, i < now ? map.ColourAt(points[3].X) : this.Ink.Field);
        }

        var angle = (now + 0.5f) * Step;
        var at = On(angle);
        if (this.runs.State == RunState.Done)
            map.Knot(at, string.Empty, Progress.Done);
        else if (this.runs.State == RunState.Stopped)
            map.Knot(at, string.Empty, Progress.Bad);
        else
            map.Put(Thing.Needle, at.X, at.Y, 0.95f, this.Ink.Text, turn: angle * 180 / MathF.PI);
        map.Label(middle.X, 404, $"Run {runs}", "One stitch for each run");

        Vector2 On(float turn) => middle + (Radius * new Vector2(MathF.Sin(turn), -MathF.Cos(turn)));
    }
}
