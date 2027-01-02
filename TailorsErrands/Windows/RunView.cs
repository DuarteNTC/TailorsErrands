using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using TailorsErrands.Automation;
using TailorsErrands.Errands;
using TailorsErrands.Looks;
using TailorsErrands.Pages;

namespace TailorsErrands.Windows;

/// <summary>
/// Has the plugin run an errand. Before it starts, a slip of paper asks what only the player can decide. Then a page shows how it goes, in place of the pieces next to the card.
/// </summary>
public sealed class RunView(Stage stage, PieceFacts pieces, RunDesk runs)
{
    private const float Left = 578, Right = 1040, Top = 318;

    /// <summary>The button of an errand, if the plugin can run it for the player.</summary>
    /// <returns>Where the words next to it have to end.</returns>
    public float DrawButton(Look look, Errand errand, float end, float middle)
    {
        if (runs.OfferFor(errand) is not { } offer)
            return end;
        var left = end - stage.WidthOfSmallButton(offer.Label);
        var x = left;
        if (stage.SmallButton(offer.Label, true, ref x, middle, "run", works: offer.Works))
            runs.Ask(look, errand);
        if (ImGui.IsItemHovered())
            stage.Tooltip(offer.Explanation);
        return left - 5;
    }

    /// <summary>The line above the page.</summary>
    public void DrawHeading(float x, float middle)
    {
        if (stage.Button("‹ Look", true, ref x, middle, !runs.IsWorking))
            runs.Close();
        stage.Write("An errand for you", Style.Title, Ink.Dark, x + 10, middle + 7);
    }

    public void Draw()
    {
        if (runs.Job is not { } job)
        {
            runs.Close();
            return;
        }

        stage.List("run", Left, Top, Right - Left, 852 - Top, (x, y, end) =>
        {
            y = stage.Row(runs.State switch { RunState.Done => Mark.Good, RunState.Stopped => Mark.Missing, _ => Mark.Wait }, job.Title, runs.Detail, x, y, end) + 4;
            foreach (var goal in job.Goals)
            {
                stage.Wide("line", x + 2, y - 4, end - x - 2, 30);
                y = this.DrawGoal(goal, x, y + 6, end);
            }

            return runs.IsWorking ? stage.Write(RunDesk.GoesOn, Style.Detail, Ink.Soft, x + 4, y + 24, end) : y;
        });
        var left = Left;
        if (runs.IsWorking)
        {
            if (stage.Button("Stop", true, ref left, 881))
                runs.Stop();
        }
        else if (stage.Button(runs.State == RunState.Done ? "Done" : "OK", true, ref left, 881))
        {
            runs.Close();
        }
    }

    /// <summary>The slip of paper, on top of everything else on the page.</summary>
    public void DrawQuestion()
    {
        if (runs.Question is not { } question)
            return;
        const float Left = 356, Width = 560, Room = 484, Middle = Left + (Width / 2), Row = 62, Line = 24, PickRow = 34;
        var said = stage.Wrap(question.About, Style.Detail, Room);
        var choices = question.Choices.Select(choice => (Is: choice, Detail: choice.Works ? [stage.Fit(choice.Detail, Style.Detail, Room - 58)] : stage.Wrap(choice.Detail, Style.Detail, Room - 58))).ToList(); // why one does not work has to be there in full
        var warning = question.Obstacle.Length == 0 ? [] : stage.Wrap(question.Obstacle, Style.Detail, Room);
        var columns = question.Picks.Count > 4 ? 2 : 1;
        float picks = 84 + (said.Count * Line), first = picks + ((question.Picks.Count + columns - 1) / columns * PickRow) + (question.Picks.Count > 0 ? 8 : 0), below = first + (choices.Count * Row) + (choices.Sum(choice => choice.Detail.Count - 1) * Line) + (warning.Count * Line), height = below + 92, top = MathF.Round(612 - (height / 2));

        // The lists on the page are windows of their own, so this has to be one to be in front of them.
        ImGui.SetCursorScreenPos(stage.At(Left, top));
        using var slip = ImRaii.Child("question", new Vector2(Width, height) * stage.Scale, false, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (!slip)
            return;
        stage.Tall("note", Left, top, height, 50);
        Centred(question.Title, Style.Title, Ink.Dark, top + 60);
        foreach (var (i, line) in said.Index())
            Centred(line, Style.Detail, Ink.Soft, top + 88 + (i * Line));
        foreach (var (i, pick) in question.Picks.Index())
        {
            const float Side = 38, Gap = 10;
            var width = (Width - (2 * Side) - ((columns - 1) * Gap)) / columns;
            float x0 = Left + Side + (i % columns * (width + Gap)), at = top + picks + (i / columns * PickRow), stop = x0 + width - 4;
            var (clicked, hovered, _) = stage.Area($"pick {pick.Item}", x0, at, width, PickRow - 2);
            if (hovered)
                stage.Glow(new Vector2(x0, at), new Vector2(x0 + width, at + PickRow - 2), 8);
            if (clicked)
                runs.Toggle(pick);
            if (pick.IsOn)
                stage.Part($"{Stage.NameOf(Mark.Good)}-small", x0 + 4, at + 4);
            else
                stage.Dot(x0 + 16, at + 16, 9, null);
            stage.Icon(pick.Icon, x0 + 34, at + 3, 26);
            if (pick.Price.Length > 0)
            {
                stop -= stage.WidthOf(pick.Price, Style.Detail);
                stage.Write(pick.Price, Style.Detail, Ink.Soft, stop, at + 22);
                stop -= 8;
            }

            stage.Write(stage.Fit(pick.Name, Style.Detail, stop - x0 - 68), Style.Detail, pick.IsOn ? Ink.Dark : Ink.Soft, x0 + 68, at + 22);
        }

        var y = top + first;
        foreach (var (i, (choice, detail)) in choices.Index())
        {
            const float Side = 38;
            var high = Row + ((detail.Count - 1) * Line);
            var (clicked, hovered, _) = stage.Area($"choice {i}", Left + Side, y, Width - (2 * Side), high - 4);
            if (hovered && choice.Works)
                stage.Glow(new Vector2(Left + Side, y), new Vector2(Left + Width - Side, y + high - 4), 8);
            else if (hovered)
                ImGui.SetMouseCursor(ImGuiMouseCursor.Arrow);
            if (clicked && choice.Works)
                runs.Chosen = i;
            stage.Dot(Left + Side + 24, y + 29, 10, runs.Chosen == i && choice.Works ? Ink.Chosen : null);
            stage.Write(choice.Title, Style.Status, choice.Works ? Ink.Dark : Ink.Soft, Left + Side + 50, y + 25);
            foreach (var (j, line) in detail.Index())
                stage.Write(line, Style.Detail, Ink.Soft, Left + Side + 50, y + 47 + (j * Line));
            y += high;
        }

        foreach (var (i, line) in warning.Index())
            Centred(line, Style.Detail, Ink.Warning, top + below - ((warning.Count - i - 1) * Line) - 4);
        const string Cancel = "Cancel";
        var x = Middle - ((stage.WidthOfButton(question.Start) + 6 + stage.WidthOfButton(Cancel)) / 2);
        var starts = stage.Button(question.Start, true, ref x, top + height - 52, runs.CanBegin(question));
        if (stage.Button(Cancel, false, ref x, top + height - 52))
            runs.Cancel();
        else if (starts)
            runs.Begin();

        void Centred(string text, Style style, Vector4 colour, float baseline) => stage.Write(text, style, colour, Middle - (stage.WidthOf(text, style) / 2), baseline);
    }

    /// <returns>Where the next one starts.</returns>
    private float DrawGoal(Goal goal, float x, float y, float end)
    {
        const float Side = 44, Indent = Side + 14;
        var (name, icon) = pieces.Shown(PieceKind.Gear, goal.Item);
        stage.Icon(icon, x + 2, y + 4, Side);
        var next = stage.Write(goal.Count > 1 ? $"{goal.Count} × {name}" : name, Style.Status, Ink.Dark, x + Indent, y + 21, end);
        next = stage.State(runs.StateOf(goal), x + Indent, next, end);
        return MathF.Max(next - 8, y + Side + 14);
    }
}
