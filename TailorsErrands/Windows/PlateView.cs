using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using TailorsErrands.Looks;
using TailorsErrands.Owned;
using TailorsErrands.Plates;

namespace TailorsErrands.Windows;

/// <summary>Puts a look on one of the player's glamour plates. Takes the place of the pieces next to the card.</summary>
/// <param name="armoireTakes">Whether the armoire has a place for an item.</param>
public sealed class PlateView(Stage stage, PieceList pieces, PlateMaker maker, Func<uint, bool> armoireTakes)
{
    private const float Left = 578, Right = 1040, Top = 318, Bottom = 910;
    private const float Indent = 50; // of the words next to a mark
    private const string Label = "Craft glamour plate";

    private Look? open;
    private int? chosen;
    private bool greeted; // since the glamour dresser was opened
    private bool failed;
    private long nextReading;
    private PlateWindowState game;
    private PlatePlan? plan;
    private List<(IReadOnlyList<PlateSlot> Content, PlatePlan Plan)> plates = [];

    /// <summary>The game shows a question, which our window must not cover.</summary>
    public bool IsAsked => maker.Step == PlateStep.Asking;

    public bool IsOpen(Look look) => this.open == look;

    /// <summary>The line above the page.</summary>
    public void DrawHeading(float x, float middle)
    {
        if (stage.Button("‹ Look", true, ref x, middle, maker.Step is not (PlateStep.Working or PlateStep.Asking)))
            this.Close();
        stage.Write("Craft a glamour plate", Style.Title, Ink.Dark, x + 10, middle + 7);
    }

    /// <summary>The button on the page of a look, at the right end of the line.</summary>
    public void DrawButton(Look look, float middle)
    {
        var gear = look.Kept().Where(PlatePlan.Takes).ToList();
        if (gear.Count == 0)
            return;
        var missing = gear.Where(piece => pieces.Find(piece) is not { Having: > Having.Missing }).ToList();
        var x = Right - stage.WidthOfButton(Label);
        var works = missing.Count == 0 || (missing.Count < gear.Count && ImGui.GetIO().KeyCtrl);
        if (stage.Button(Label, true, ref x, middle, works))
            this.Open(look);
        if (!ImGui.IsItemHovered())
            return;
        stage.Tooltip(pieces.Belongings == null ? "Log in to put this look on a glamour plate."
            : missing.Count == 0 ? "Puts this look on one of your 20 glamour plates."
            : $"You do not have every piece yet. Missing:\n{string.Join("\n", missing.Select(piece => pieces.Shown(piece).Name))}"
                + (missing.Count < gear.Count ? "\nHold Ctrl and click to make the plate without them." : string.Empty));
    }

    public void Draw(Look look)
    {
        this.Read(look);
        if (this.failed)
            this.Row("mark-none", "Could not read your glamour plates", "The game may have been updated.", Left, Top, Right);
        else if (maker.Step != PlateStep.Idle)
            this.DrawResult(look);
        else if (this.game == PlateWindowState.Plates)
            this.DrawPlates(look);
        else
            this.InList("preparations", Top, Bottom, (x, y, end) => this.DrawPreparations(look, x, y, end));
    }

    private void Open(Look look)
    {
        maker.Reset();
        this.open = look;
        this.chosen = null;
        this.greeted = this.failed = false;
        this.nextReading = 0;
    }

    private void Close()
    {
        this.open = null;
        maker.Reset();
    }

    private void Read(Look look)
    {
        if (this.failed || Environment.TickCount64 < this.nextReading)
            return;
        this.nextReading = Environment.TickCount64 + 400;
        try
        {
            var before = this.game;
            this.game = maker.Game;
            if (this.game != before)
                Plugin.Log.Information("Glamour dresser and plates: {State}", this.game);
            this.plates = this.game != PlateWindowState.Plates ? []
                : [.. maker.PlansFor(look, Enumerable.Range(0, PlateMaker.Plates).Select(plate => (int?)plate)).Select((plan, plate) => (maker.ContentOf(plate), plan))];
            this.plan = this.chosen < this.plates.Count ? this.plates[this.chosen.Value].Plan : maker.PlanFor(look, null);
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "Could not read the glamour plates");
            this.failed = true;
            return;
        }

        // The plates open by themselves when the player comes to the dresser with everything ready, but not again after closing them.
        if (this.game == PlateWindowState.Closed)
            this.greeted = false;
        if (this.game != PlateWindowState.Dresser || this.greeted)
            return;
        this.greeted = true;
        if (this.Sort(look).ToStore.Count == 0)
            maker.OpenPlates();
    }

    /// <summary>What can go on a plate, what the player still has to put in the glamour dresser for it, and what they do not have.</summary>
    private (List<LookPiece> Ready, List<LookPiece> ToStore, List<LookPiece> Missing) Sort(Look look)
    {
        List<LookPiece> ready = [], toStore = [], missing = [];
        foreach (var piece in look.Kept().Where(PlatePlan.Takes))
        {
            var having = pieces.Find(piece)?.Having ?? Having.Missing;
            var isReady = this.plan != null ? !this.plan.NotStored.Contains(piece) : having == Having.Ready;
            (isReady ? ready : having > Having.Missing ? toStore : missing).Add(piece);
        }

        return (ready, toStore, missing);
    }

    /// <summary>What there is to do before the plates are open.</summary>
    private float DrawPreparations(Look look, float x, float y, float end)
    {
        var (ready, toStore, missing) = this.Sort(look);
        if (toStore.Count > 0)
        {
            y = this.Row("mark-old", "Put these in your glamour dresser first", string.Empty, x, y, end);
            foreach (var piece in toStore)
                y = this.DrawPiece(piece, x + Indent, y, end);
            if (missing.Count > 0)
                y = this.Write($"Missing: {this.NamesOf(missing)}.", Style.Detail, Ink.Warning, x + Indent, y + 18, end) - 6;
        }
        else
        {
            var all = ready.Count + missing.Count;
            y = this.Row(ready.Count > 0 ? "mark-good" : "mark-none", missing.Count == 0 ? "Every piece is ready" : $"{ready.Count} of {all} pieces are ready",
                missing.Count == 0 ? "In your glamour dresser or armoire." : $"Missing: {this.NamesOf(missing)}.", x, y, end);
        }

        Line();
        var (mark, title, detail) = this.game switch
        {
            PlateWindowState.Closed => ("mark-old", "Open your glamour dresser", $"There is one in every inn room.{(toStore.Count == 0 ? " Your plates open by themselves." : string.Empty)}"),
            PlateWindowState.PlatesInTheWay => ("mark-old", "Close your glamour plates", "They open again next to the glamour dresser."),
            PlateWindowState.Dresser => ("mark-good", "Your glamour dresser is open", string.Empty),
            _ => ("mark-wait", "One moment...", "The game is still opening the window."),
        };
        y = this.Row(mark, title, detail, x, y, end);
        if (this.game == PlateWindowState.Dresser && ready.Count > 0)
        {
            var at = x + Indent;
            if (stage.Button(toStore.Count == 0 ? "Show my plates" : "Go on without them", toStore.Count == 0, ref at, y + 18))
                maker.OpenPlates();
            y += 56;
        }

        Line();
        return this.Row("mark-wait", "Choose one of your 20 plates", "The game asks you before it saves.", x, y, end);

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
        var where = pieces.Find(piece)?.Where ?? string.Empty;
        if (piece.Kind == PieceKind.Gear && armoireTakes(piece.Id))
            where += ". The armoire takes it too.";
        stage.Icon(icon, x, y + 2, Side);
        stage.Write(stage.Fit(name, Style.Detail, end - x - Side - 12), Style.Detail, Ink.Dark, x + Side + 12, y + 18);
        return Math.Max(this.Write(where, Style.Detail, Ink.Soft, x + Side + 12, y + 41, end) - 8, y + Side + 16);
    }

    private void DrawPlates(Look look)
    {
        const int Columns = 5;
        const float First = 350, Width = 88, Height = 53, StepX = (Right - Left - Width) / (Columns - 1), StepY = 59, Below = First + (4 * StepY);
        stage.Write("Which plate should it go on?", Style.Status, Ink.Dark, Left + 2, 337);
        for (var i = 0; i < this.plates.Count; i++)
        {
            var (content, planned) = this.plates[i];
            var hasLook = planned is { IsDone: true, Pieces.Count: > 0 };
            float x = Left + (i % Columns * StepX), y = First + (i / Columns * StepY);
            var number = $"{i + 1}";
            var (clicked, hovered, held) = stage.Area($"plate {number}", x, y, Width, Height);
            stage.Wide((this.chosen == i ? "purple" : "cream") + (hovered && !held ? "-lit" : string.Empty), x, y, Width, 26);

            // The body says the most about an outfit.
            var shown = content[(int)Slot.Body].Item != 0 ? content[(int)Slot.Body] : content.FirstOrDefault(slot => slot.Item != 0);
            var room = shown.Item == 0 ? Width : 44;
            stage.Write(number, Style.Status, this.chosen == i ? Ink.Thread : Ink.Dark, x + (shown.Item == 0 ? 0 : 3) + ((room - stage.WidthOf(number, Style.Status)) / 2), y + 33.5f);
            if (shown.Item != 0)
                stage.Icon(pieces.Shown(PieceKind.Gear, shown.Item).Icon, x + 43, y + 9, 34);
            if (hasLook)
                stage.Part("mark-good-small", x + Width - 20, y - 5);
            if (hovered)
                stage.Tooltip(shown.Item == 0 ? $"Plate {number} is empty" : $"Plate {number}{(hasLook ? " has this look" : string.Empty)}\n{string.Join("\n", content.Where(slot => slot.Item != 0).Select(slot => this.NameOf(slot.Item)))}");
            if (!clicked)
                continue;
            this.chosen = i;
            this.plan = planned;
        }

        stage.Wide("line", Left + 2, Below, Right - Left - 8, 30);
        if (this.plan is not { } ready)
            return;
        var (chosenPlate, done) = (this.chosen + 1, this.chosen != null && ready.IsDone);
        var inUse = this.chosen is { } at && at < this.plates.Count && this.plates[at].Content.Any(slot => slot.Item != 0);
        this.InList("remarks", Below + 12, 852, (x, y, end) =>
        {
            y += 20;
            if (chosenPlate != null)
                y = this.Write(done ? $"This look is already on plate {chosenPlate}." : inUse ? $"Plate {chosenPlate} is in use. This look replaces it." : $"Plate {chosenPlate} is empty.", Style.Status, Ink.Dark, x + 2, y, end);
            return this.DrawRemarks(look, ready, x + 2, y, end);
        });
        if (this.chosen is not { } target)
            return;
        var left = Left;
        if (stage.Button(inUse && !done ? $"Replace plate {chosenPlate}" : $"Craft plate {chosenPlate}", true, ref left, 881, !done && ready.Pieces.Count > 0))
            maker.Craft(look, target);
        stage.Write("The game asks before it saves.", Style.Detail, Ink.Soft, left + 8, 887);
    }

    /// <summary>What the player should know about the plate.</summary>
    private float DrawRemarks(Look look, PlatePlan about, float x, float y, float end)
    {
        if (maker.Step == PlateStep.Idle)
            y = this.WriteDyes("Uses up", about.UsedDyes, Ink.Dark, x, y, end);
        y = this.WriteDyes("Missing dyes:", about.LackingDyes, Ink.Warning, x, y, end);
        if (about.MissingDyes.Count > 0)
            y = this.Write($"Not dyed like the look: {this.NamesOf(about.MissingDyes.Select(missing => missing.Piece).Distinct())}.", Style.Detail, Ink.Warning, x, y, end);
        if (about.NotStored.Count > 0)
            y = this.Write($"Not on the plate: {this.NamesOf(about.NotStored)}.", Style.Detail, Ink.Warning, x, y, end);
        var others = look.Kept().Where(piece => !PlatePlan.Takes(piece)).ToList();
        if (others.Count > 0)
            y = this.Write($"Plates have no place for {this.NamesOf(others)}. Put {(others.Count == 1 ? "it" : "them")} on yourself.", Style.Detail, Ink.Soft, x, y, end);
        return y;
    }

    private float WriteDyes(string start, IEnumerable<(uint Item, int Count)> dyes, Vector4 colour, float x, float y, float end)
    {
        var list = string.Join(", ", dyes.Select(dye => $"{dye.Count}\u00A0×\u00A0{this.NameOf(dye.Item)}")); // no new line after the number
        return list.Length == 0 ? y : this.Write($"{start} {list}.", Style.Detail, colour, x, y, end);
    }

    private void DrawResult(Look look)
    {
        var plate = maker.Plate + 1;
        if (maker.Step is PlateStep.Working or PlateStep.Asking)
        {
            this.Row("mark-wait", $"Working on plate {plate}...", string.Empty, Left, Top, Right);
            return;
        }

        var saved = maker.Step == PlateStep.Saved;
        this.InList("result", Top, 852, (x, y, end) =>
        {
            y = this.Row(saved ? "mark-good" : "mark-none", saved ? $"Plate {plate} is saved" : $"Plate {plate} is not saved", saved ? string.Empty : maker.Problem, x, y, end);
            return saved && maker.Plan is { } made ? this.DrawRemarks(look, made, x + Indent, y + 18, end) : y;
        });
        var left = Left;
        if (saved)
        {
            if (stage.Button("Done", true, ref left, 881))
                this.Close();
        }
        else if (this.game != PlateWindowState.Plates)
        {
            if (stage.Button("OK", true, ref left, 881))
                maker.Reset();
        }
        else
        {
            if (stage.Button("Try again", true, ref left, 881))
                maker.Craft(look, maker.Plate);
            if (stage.Button("Choose a plate", false, ref left, 881))
                maker.Reset();
        }
    }

    /// <summary>A mark with words next to it.</summary>
    /// <returns>Where the next one starts.</returns>
    private float Row(string mark, string title, string detail, float x, float y, float end)
    {
        stage.Part(mark, x + 2, y + 6);
        var next = this.Write(title, Style.Title, Ink.Dark, x + Indent, y + (detail.Length > 0 ? 22 : 31), end);
        if (detail.Length > 0)
            next = this.Write(detail, Style.Detail, Ink.Soft, x + Indent, next - 2, end);
        return Math.Max(next - 6, y + 52);
    }

    /// <summary>Writes as many lines as it takes.</summary>
    /// <returns>The next line.</returns>
    private float Write(string text, Style style, Vector4 colour, float x, float baseline, float end)
    {
        if (text.Length == 0)
            return baseline;
        foreach (var line in stage.Wrap(text, style, end - x))
        {
            stage.Write(line, style, colour, x, baseline);
            baseline += style == Style.Detail ? 24 : 27;
        }

        return baseline;
    }

    /// <summary>Draws something that may need more room than there is.</summary>
    /// <param name="draw">Gets the place to start and the right end, and returns where it stopped.</param>
    private void InList(string id, float top, float bottom, Func<float, float, float, float> draw)
    {
        ImGui.SetCursorScreenPos(stage.At(Left, top));
        using var list = ImRaii.Child(id, new Vector2(Right - Left, bottom - top) * stage.Scale);
        if (!list)
            return;
        var start = stage.From(ImGui.GetCursorScreenPos());
        var y = draw(start.X, start.Y, start.X + Right - Left - (ImGui.GetScrollMaxY() > 0 ? 18 : 6));
        ImGui.SetCursorScreenPos(stage.At(start.X, start.Y));
        ImGui.Dummy(new Vector2(1, (y - start.Y) * stage.Scale));
    }

    private string NameOf(uint item) => pieces.Shown(PieceKind.Gear, item).Name;

    private string NamesOf(IEnumerable<LookPiece> some) => string.Join(", ", some.Select(piece => pieces.Shown(piece).Name));
}
