using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using TailorsErrands.Looks;
using TailorsErrands.Pages;
using TailorsErrands.Plates;

namespace TailorsErrands.Windows;

/// <summary>Puts a look on one of the player's glamour plates. Takes the place of the pieces next to the card.</summary>
public sealed class PlateView(Stage stage, PieceFacts pieces, PlateDesk plates)
{
    private const float Left = 578, Right = 1040, Top = 318, Bottom = 910;
    private const float Indent = Stage.RowIndent;
    /// <summary>The line above the page.</summary>
    public void DrawHeading(float x, float middle)
    {
        if (stage.Button("‹ Look", true, ref x, middle, !plates.IsBusy))
            plates.Close();
        stage.Write("Craft a glamour plate", Style.Title, Ink.Dark, x + 10, middle + 7);
    }

    /// <summary>The button on the page of a look, at the right end of the line.</summary>
    public void DrawButton(Look look, float middle)
    {
        var (exists, works, explanation) = plates.ButtonFor(look, ImGui.GetIO().KeyCtrl);
        if (!exists)
            return;
        var x = Right - stage.WidthOfButton(PlateDesk.Label);
        if (stage.Button(PlateDesk.Label, true, ref x, middle, works))
            plates.Open(look);
        if (ImGui.IsItemHovered())
            stage.Tooltip(explanation);
    }

    public void Draw(Look look)
    {
        plates.Read(look);
        if (plates.Failed)
            stage.Row(Mark.Missing, "Could not read your glamour plates", "The game may have been updated.", Left, Top, Right);
        else if (plates.Step != PlateStep.Idle)
            this.DrawResult(look);
        else if (plates.Game == PlateWindowState.Plates)
            this.DrawPlates(look);
        else
            stage.List("preparations", Left, Top, Right - Left, Bottom - Top, (x, y, end) => this.DrawPreparations(look, x, y, end));
    }

    /// <summary>What there is to do before the plates are open.</summary>
    private float DrawPreparations(Look look, float x, float y, float end)
    {
        var (ready, toStore, missing) = plates.Sort(look);
        if (toStore.Count > 0)
        {
            y = stage.Row(Mark.Old, "Put these in your glamour dresser first", string.Empty, x, y, end);
            foreach (var piece in toStore)
                y = this.DrawPiece(piece, x + Indent, y, end);
            if (missing.Count > 0)
                y = stage.Write($"Missing: {plates.NamesOf(missing)}.", Style.Detail, Ink.Warning, x + Indent, y + 18, end) - 6;
        }
        else
        {
            var all = ready.Count + missing.Count;
            y = stage.Row(ready.Count > 0 ? Mark.Good : Mark.Missing, missing.Count == 0 ? "Every piece is ready" : $"{ready.Count} of {all} pieces are ready",
                missing.Count == 0 ? "In your glamour dresser or armoire." : $"Missing: {plates.NamesOf(missing)}.", x, y, end);
        }

        Line();
        var (mark, title, detail) = plates.Game switch
        {
            PlateWindowState.Closed => (Mark.Old, "Open your glamour dresser", $"There is one in every inn room.{(toStore.Count == 0 ? " Your plates open by themselves." : string.Empty)}"),
            PlateWindowState.PlatesInTheWay => (Mark.Old, "Close your glamour plates", "They open again next to the glamour dresser."),
            PlateWindowState.Dresser => (Mark.Good, "Your glamour dresser is open", string.Empty),
            _ => (Mark.Wait, "One moment...", "The game is still opening the window."),
        };
        y = stage.Row(mark, title, detail, x, y, end);
        if (plates.Game == PlateWindowState.Dresser && ready.Count > 0)
        {
            var at = x + Indent;
            if (stage.Button(toStore.Count == 0 ? "Show my plates" : "Go on without them", toStore.Count == 0, ref at, y + 18))
                plates.ShowPlates();
            y += 56;
        }

        Line();
        return stage.Row(Mark.Wait, "Choose one of your 20 plates", "The game asks you before it saves.", x, y, end);

        void Line()
        {
            stage.Wide("line", x + 2, y - 4, end - x - 2, 30);
            y += 6;
        }
    }

    private float DrawPiece(LookPiece piece, float x, float y, float end)
    {
        const float Side = 40;
        var (name, icon) = pieces.Shown(piece);
        var (where, armoireTakesIt) = plates.WhereIs(piece);
        if (armoireTakesIt)
            where += ". The armoire takes it too.";
        stage.Icon(icon, x, y + 2, Side);
        stage.Write(stage.Fit(name, Style.Detail, end - x - Side - 12), Style.Detail, Ink.Dark, x + Side + 12, y + 18);
        return Math.Max(stage.Write(where, Style.Detail, Ink.Soft, x + Side + 12, y + 41, end) - 8, y + Side + 16);
    }

    private void DrawPlates(Look look)
    {
        const int Columns = 5;
        const float First = 350, Width = 88, Height = 53, StepX = (Right - Left - Width) / (Columns - 1), StepY = 59, Below = First + (4 * StepY);
        stage.Write("Which plate should it go on?", Style.Status, Ink.Dark, Left + 2, 337);
        for (var i = 0; i < plates.Plates.Count; i++)
        {
            var (hasLook, chosen) = (plates.HasLook(i), plates.Chosen == i);
            float x = Left + (i % Columns * StepX), y = First + (i / Columns * StepY);
            var number = $"{i + 1}";
            var (clicked, hovered, held) = stage.Area($"plate {number}", x, y, Width, Height);
            stage.Wide((chosen ? "purple" : "cream") + (hovered && !held ? "-lit" : string.Empty), x, y, Width, 26);

            // The body says the most about an outfit.
            var shown = plates.FaceOf(i);
            var room = shown == 0 ? Width : 44;
            stage.Write(number, Style.Status, chosen ? Ink.Thread : Ink.Dark, x + (shown == 0 ? 0 : 3) + ((room - stage.WidthOf(number, Style.Status)) / 2), y + 33.5f);
            if (shown != 0)
                stage.Icon(pieces.Shown(PieceKind.Gear, shown).Icon, x + 43, y + 9, 34);
            if (hasLook)
                stage.Part("mark-good-small", x + Width - 20, y - 5);
            if (hovered)
                stage.Tooltip(plates.DescriptionOf(i));
            if (clicked)
                plates.Choose(i);
        }

        stage.Wide("line", Left + 2, Below, Right - Left - 8, 30);
        if (plates.Plan is not { } ready)
            return;
        var (chosenPlate, done, inUse) = (plates.Chosen + 1, plates.Chosen != null && ready.IsDone, plates.Chosen is { } at && plates.InUse(at));
        stage.List("remarks", Left, Below + 12, Right - Left, 840 - Below, (x, y, end) =>
        {
            y += 20;
            if (chosenPlate != null)
                y = stage.Write(done ? $"This look is already on plate {chosenPlate}." : inUse ? $"Plate {chosenPlate} is in use. This look replaces it." : $"Plate {chosenPlate} is empty.", Style.Status, Ink.Dark, x + 2, y, end);
            return this.DrawRemarks(look, ready, x + 2, y, end);
        });
        if (plates.Chosen == null)
            return;
        var left = Left;
        if (stage.Button(inUse && !done ? $"Replace plate {chosenPlate}" : $"Craft plate {chosenPlate}", true, ref left, 881, !done && ready.Pieces.Count > 0))
            plates.Craft(look);
        stage.Write("The game asks before it saves.", Style.Detail, Ink.Soft, left + 8, 887);
    }

    /// <summary>What the player should know about the plate.</summary>
    private float DrawRemarks(Look look, PlatePlan about, float x, float y, float end)
    {
        foreach (var (words, tone) in plates.RemarksOn(look, about))
            y = stage.Write(words, Style.Detail, Ink.Of(tone), x, y, end);
        return y;
    }

    private void DrawResult(Look look)
    {
        var plate = plates.Number;
        if (plates.IsBusy)
        {
            stage.Row(Mark.Wait, $"Working on plate {plate}...", string.Empty, Left, Top, Right);
            return;
        }

        var saved = plates.Step == PlateStep.Saved;
        stage.List("result", Left, Top, Right - Left, 852 - Top, (x, y, end) =>
        {
            y = stage.Row(saved ? Mark.Good : Mark.Missing, saved ? $"Plate {plate} is saved" : $"Plate {plate} is not saved", saved ? string.Empty : plates.Problem, x, y, end);
            return saved && plates.Made is { } made ? this.DrawRemarks(look, made, x + Indent, y + 18, end) : y;
        });
        var left = Left;
        if (saved)
        {
            if (stage.Button("Done", true, ref left, 881))
                plates.Close();
        }
        else if (plates.Game != PlateWindowState.Plates)
        {
            if (stage.Button("OK", true, ref left, 881))
                plates.Reset();
        }
        else
        {
            if (stage.Button("Try again", true, ref left, 881))
                plates.TryAgain(look);
            if (stage.Button("Choose a plate", false, ref left, 881))
                plates.Reset();
        }
    }
}
