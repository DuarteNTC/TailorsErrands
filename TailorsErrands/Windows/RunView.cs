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
        var label = runs.LabelFor(errand);
        if (label.Length == 0)
            return end;
        var left = end - stage.WidthOfSmallButton(label);
        var x = left;
        if (stage.SmallButton(label, true, ref x, middle, "run", works: !runs.IsWorking))
            runs.Ask(look, errand);
        if (ImGui.IsItemHovered())
            stage.Tooltip(runs.ExplanationOf(errand));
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
        const float Left = 356, Width = 560, Room = 484, Middle = Left + (Width / 2), Row = 62, Line = 24;
        var said = stage.Wrap(question.About, Style.Detail, Room);
        var warning = question.Obstacle.Length == 0 ? [] : stage.Wrap(question.Obstacle, Style.Detail, Room);
        float first = 84 + (said.Count * Line), below = first + (question.Choices.Count * Row) + (warning.Count * Line), height = below + 92, top = MathF.Round(612 - (height / 2));

        // The lists on the page are windows of their own, so this has to be one to be in front of them.
        ImGui.SetCursorScreenPos(stage.At(Left, top));
        using var slip = ImRaii.Child("question", new Vector2(Width, height) * stage.Scale, false, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (!slip)
            return;
        stage.Tall("note", Left, top, height, 50);
        Centred(question.Title, Style.Title, Ink.Dark, top + 60);
        foreach (var (i, line) in said.Index())
            Centred(line, Style.Detail, Ink.Soft, top + 88 + (i * Line));
        foreach (var (i, choice) in question.Choices.Index())
        {
            const float Side = 38;
            var y = top + first + (i * Row);
            var (clicked, hovered, _) = stage.Area($"choice {i}", Left + Side, y, Width - (2 * Side), Row - 4);
            if (hovered && choice.Works)
                stage.Glow(new Vector2(Left + Side, y), new Vector2(Left + Width - Side, y + Row - 4), 8);
            else if (hovered)
                ImGui.SetMouseCursor(ImGuiMouseCursor.Arrow);
            if (clicked && choice.Works)
                runs.Chosen = i;
            stage.Dot(Left + Side + 24, y + 29, 10, runs.Chosen == i && choice.Works ? Ink.Chosen : null);
            stage.Write(choice.Title, Style.Status, choice.Works ? Ink.Dark : Ink.Soft, Left + Side + 50, y + 25);
            stage.Write(stage.Fit(choice.Detail, Style.Detail, Width - (2 * Side) - 58), Style.Detail, Ink.Soft, Left + Side + 50, y + 47);
        }

        foreach (var (i, line) in warning.Index())
            Centred(line, Style.Detail, Ink.Warning, top + below - ((warning.Count - i - 1) * Line) - 4);
        const string Cancel = "Cancel";
        var x = Middle - ((stage.WidthOfButton(question.Start) + 6 + stage.WidthOfButton(Cancel)) / 2);
        var starts = stage.Button(question.Start, true, ref x, top + height - 52, question.Obstacle.Length == 0 && question.Choices[runs.Chosen].Works);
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
