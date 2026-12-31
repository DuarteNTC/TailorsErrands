using System;
using System.Collections.Generic;
using System.Linq;
using TailorsErrands.Looks;
using TailorsErrands.Owned;

namespace TailorsErrands.Plates;

public enum PlateStep
{
    /// <summary>Nothing is going on. What the player can do depends on <see cref="PlateMaker.Game"/>.</summary>
    Idle,
    Working,

    /// <summary>The game shows a question, and the player has to answer it.</summary>
    Asking,
    Saved,

    /// <summary>The plate was not saved. <see cref="PlateMaker.Problem"/> says why.</summary>
    Stopped,
}

/// <summary>
/// Puts a look on a glamour plate the way a player does it in the game's window: choose the plate, then each piece, then the dyes, then save.
/// Until the plate is saved all of this only happens in that window. The game asks before it saves, and that question is left to the player.
/// </summary>
/// <param name="channels">How many dyes an item takes.</param>
/// <param name="makers">The dyes that make a colour, the ones to use up first in front.</param>
/// <param name="clock">Milliseconds.</param>
/// <param name="report">Gets a line for the log about each step.</param>
public sealed class PlateMaker(IPlateWindow window, Func<uint, int> channels, Func<byte, IReadOnlyList<uint>> makers, Func<long> clock, Action<string> report)
{
    public const int Plates = 20;
    private const int Patience = 5000;

    private bool wantsPlates;
    private IEnumerator<Wait>? work;
    private Wait? waiting;
    private long waitingSince;
    private bool answeredYes;
    private bool confirmed;
    private Filled? filled;

    public PlateStep Step { get; private set; }

    public PlateWindowState Game => window.State;

    /// <summary>The plate this is about, counted from 0.</summary>
    public int Plate { get; private set; }

    /// <summary>What goes on it. Null until that is known.</summary>
    public PlatePlan? Plan { get; private set; }

    /// <summary>Why the plate was not saved.</summary>
    public string Problem { get; private set; } = string.Empty;

    /// <summary>What is on a plate. Only while <see cref="Game"/> shows the plates.</summary>
    public IReadOnlyList<PlateSlot> ContentOf(int plate) => window.Saved(plate);

    /// <param name="plate">Null while none is chosen.</param>
    /// <returns>Null while the game does not have the glamour dresser at hand.</returns>
    public PlatePlan? PlanFor(Look look, int? plate) => this.PlansFor(look, [plate]).FirstOrDefault();

    /// <summary>The same for several plates, but reads the glamour dresser only once.</summary>
    /// <returns>Nothing while the game does not have the glamour dresser at hand.</returns>
    public IReadOnlyList<PlatePlan> PlansFor(Look look, IEnumerable<int?> plates)
    {
        if (window.Stored() is not { } stored)
            return [];
        var (copies, inventory, open) = (stored.ToLookup(piece => piece.Item), window.Inventory(), window.State == PlateWindowState.Plates);
        return [.. plates.Select(plate => PlatePlan.Of(look, copies, open && plate is { } chosen ? window.Saved(chosen) : [], channels, makers, inventory))];
    }

    /// <summary>Has the glamour dresser show the plates, with the next <see cref="Update"/>.</summary>
    public void OpenPlates() => this.wantsPlates = true;

    /// <summary>Starts to work with the next <see cref="Update"/>.</summary>
    public void Craft(Look look, int plate)
    {
        if (this.work != null || window.State != PlateWindowState.Plates || plate is < 0 or >= Plates)
            return;
        this.Plate = plate;
        this.Plan = null;
        this.Problem = string.Empty;
        this.answeredYes = this.confirmed = false;
        this.waiting = null;
        this.Step = PlateStep.Working;
        this.work = this.Fill(look, plate);
    }

    /// <summary>Back to choosing a plate.</summary>
    public void Reset()
    {
        if (this.work == null)
            this.Step = PlateStep.Idle;
    }

    /// <summary>The game says that it saved a plate.</summary>
    /// <param name="plate">Counted from 0.</param>
    public void OnSaved(int plate)
    {
        // While the game still asks, this is about what was saved before.
        if (plate != this.Plate || window.Asks)
            return;
        this.confirmed = true;
        if (this.Step == PlateStep.Stopped)
            this.Finish(); // the player took a second look and then saved it in the game's window
    }

    /// <summary>Call it a few times a second, on the main thread.</summary>
    public void Update()
    {
        if (this.work == null)
        {
            if (!this.wantsPlates)
                return;
            this.wantsPlates = false;
            report($"Opening the glamour plates, the game shows: {window.State}");
            if (window.State == PlateWindowState.Dresser)
                window.OpenPlates();
            return;
        }

        try
        {
            if (this.answeredYes && this.confirmed)
            {
                this.Finish();
            }
            else if (window.State is PlateWindowState.Closed or PlateWindowState.Dresser)
            {
                this.Stop(this.answeredYes ? "The game closed the glamour plates and did not say that it saved this one. Open them again to see what is on it."
                    : "The glamour plates were closed before it was saved.");
            }
            else if (this.waiting is { } wait && !wait.Until())
            {
                if (wait.Otherwise.Length > 0 && clock() - this.waitingSince > Patience)
                    this.Stop(wait.Otherwise);
            }
            else if (this.work.MoveNext())
            {
                this.waiting = this.work.Current;
                this.waitingSince = clock();
            }
        }
        catch (Exception ex)
        {
            report(ex.ToString());
            this.Stop("Something went wrong. The game may have been updated.");
        }
    }

    // Goes on from each yield when what it waits for has happened. After Stop it is not called again.
    private IEnumerator<Wait> Fill(Look look, int plate)
    {
        var number = plate + 1;
        if (this.filled is { } left && left.Look == look && left.Plate == plate && window.Selected == plate && window.Current.SequenceEqual(left.Content))
        {
            this.Plan = left.Plan; // the player said no to the game's question and tries again
        }
        else
        {
            this.filled = null;
            if (this.PlanFor(look, plate) is not { } expected)
            {
                this.Stop("The glamour dresser was closed.");
                yield break;
            }

            // What the plugin remembers of the armoire may be old.
            if (!window.ArmoireLoaded && expected.Pieces.Any(piece => piece.From is { Storage: Storage.Armoire }))
            {
                report("Opening the armoire");
                window.OpenArmoire();
                yield return new Wait(() => window.ArmoireLoaded && window.State == PlateWindowState.Plates, "The game did not open the armoire.");
            }

            // Also when this plate is in the window already, so that changes which are not saved do not end up in the look.
            if (window.Selected != plate || window.Unsaved)
            {
                report($"Changing from plate {window.Selected + 1} to {number}, unsaved changes: {window.Unsaved}");
                var asks = window.Unsaved;
                window.Select(plate);
                if (asks)
                {
                    yield return new Wait(() => window.Asks, "The game did not change to this plate.");
                    this.Step = PlateStep.Asking;
                    yield return new Wait(() => !window.Asks);
                    this.Step = PlateStep.Working;
                    if (window.Unsaved)
                    {
                        this.Stop($"Plate {window.Selected + 1} still has changes in the game's window that are not saved.");
                        yield break;
                    }
                }

                yield return new Wait(() => window.Selected == plate && !window.Changing, "The game did not change to this plate.");
            }

            var plan = this.PlanFor(look, plate);
            if (plan == null || plan.Pieces.Count == 0 || plan.NotStored.Any(piece => !expected.NotStored.Contains(piece)))
            {
                this.Stop("Some of the pieces are no longer in the glamour dresser or the armoire.");
                yield break;
            }

            this.Plan = plan;
            report($"Plate {number}: pieces [{string.Join(", ", plan.Pieces.Select(Describe))}], clearing [{string.Join(", ", plan.ToClear)}], "
                + $"left off {plan.NotStored.Count}, dyes missing [{string.Join(", ", plan.MissingDyes.Select(missing => $"{missing.Dye} for {missing.Piece.Id}"))}]");
            foreach (var piece in plan.Pieces)
            {
                if (piece.From is { } from)
                    window.Put(piece.Slot, from);
            }

            plan.ToClear.ForEach(window.Clear);
            yield return new Wait(() => !window.Changing, "The game did not take the pieces.");
            if (plan.Pieces.FirstOrDefault(piece => window.Current[piece.Slot].Item != piece.Piece.Id) is { } refused)
            {
                this.Stop($"The game does not let your character use this piece: {refused.Piece.Name}. The others are in the game's window.");
                yield break;
            }

            // The second colour can only be set once the game knows that the piece has one.
            foreach (var piece in plan.Pieces)
            {
                if (piece.Dyeings.All(dyeing => window.Dye(piece.Slot, dyeing)))
                    continue;
                this.Stop($"The game does not let you dye this piece: {piece.Piece.Name}. The pieces are in the game's window.");
                yield break;
            }

            yield return new Wait(() => !window.Changing, "The game did not take the dyes.");
            if (plan.Pieces.FirstOrDefault(piece => piece.Dyeings.Any(dyeing => window.Current[piece.Slot].Dyes[dyeing.Channel] != dyeing.Dye)) is { } plain)
            {
                this.Stop($"The game did not take the dye for this piece: {plain.Piece.Name}. The pieces are in the game's window.");
                yield break;
            }

            this.filled = new Filled(look, plate, plan, [.. window.Current]);
        }

        report($"Saving plate {number}");
        this.confirmed = false; // that may have been about an earlier one
        window.Save();
        yield return new Wait(() => window.Asks, "The game did not ask whether to save it. The pieces are in the game's window.");
        this.Step = PlateStep.Asking;
        yield return new Wait(() => !window.Asks);
        this.Step = PlateStep.Working;
        if (window.Unsaved)
        {
            // The answer was no. After a yes there is nothing left to save.
            this.Stop("The pieces are still in the game's window. You can change and save them there, or try again.");
            yield break;
        }

        this.answeredYes = true;
        this.filled = null;
        yield return new Wait(() => this.confirmed, "The game did not say that it saved it. Look at the plate in the game's window.");
    }

    private static string Describe(PlatePiece piece)
        => $"{piece.Slot}={piece.Piece.Id} {(piece.From is { } from ? $"{from.Storage} {from.Place}" : "stays")}{string.Concat(piece.Dyeings.Select(dyeing => $" dye {dyeing.Channel}:{dyeing.Dye} with {dyeing.Item}"))}";

    private void Finish()
    {
        report($"Plate {this.Plate + 1} is saved");
        this.work = null;
        this.filled = null;
        this.Step = PlateStep.Saved;
    }

    private void Stop(string problem)
    {
        report($"Plate {this.Plate + 1} is not saved. {problem}");
        this.work = null;
        this.Problem = problem;
        this.Step = PlateStep.Stopped;
    }

    /// <summary>What was put in the game's window, but not saved.</summary>
    private sealed record Filled(Look Look, int Plate, PlatePlan Plan, List<PlateSlot> Content);

    /// <param name="Otherwise">What to tell the player if it does not happen. Empty waits as long as it takes.</param>
    private sealed record Wait(Func<bool> Until, string Otherwise = "");
}
