using System;
using System.Collections.Generic;
using System.Linq;
using TailorsErrands.Looks;
using TailorsErrands.Owned;
using TailorsErrands.Plates;

namespace TailorsErrands.Pages;

/// <summary>Puts a look on one of the player's glamour plates: what has to be done before, and what is on the plates.</summary>
/// <param name="armoireTakes">Whether the armoire has a place for an item.</param>
public sealed class PlateDesk(PieceFacts pieces, PlateMaker maker, Func<uint, bool> armoireTakes)
{
    public const string Label = "Craft glamour plate";

    private Look? open;
    private bool greeted; // since the glamour dresser was opened
    private long nextReading;

    /// <summary>The plate the player chose, from 0 on.</summary>
    public int? Chosen { get; private set; }

    public bool Failed { get; private set; }

    public PlateWindowState Game { get; private set; }

    /// <summary>What goes on the chosen plate. Null while that is not known.</summary>
    public PlatePlan? Plan { get; private set; }

    public IReadOnlyList<(IReadOnlyList<PlateSlot> Content, PlatePlan Plan)> Plates { get; private set; } = [];

    public PlateStep Step => maker.Step;

    /// <summary>The number of the plate that is being made, or was the last one.</summary>
    public int Number => maker.Plate + 1;

    public string Problem => maker.Problem;

    /// <summary>What was put on the last one.</summary>
    public PlatePlan? Made => maker.Plan;

    /// <summary>The game shows a question, which our window must not cover.</summary>
    public bool IsAsked => maker.Step == PlateStep.Asking;

    public bool IsBusy => maker.Step is PlateStep.Working or PlateStep.Asking;

    public bool IsOpen(Look look) => this.open == look;

    /// <param name="anyway">The player wants the plate without what is missing.</param>
    /// <returns>Whether a look can have a plate at all, whether it can now, and what to say about that.</returns>
    public (bool Exists, bool Works, string Explanation) ButtonFor(Look look, bool anyway)
    {
        var gear = look.Kept().Where(PlatePlan.Takes).ToList();
        var missing = gear.Where(piece => pieces.Find(piece) is not { Having: > Having.Missing }).ToList();
        return (gear.Count > 0, missing.Count == 0 || (missing.Count < gear.Count && anyway), pieces.Belongings == null ? "Log in to put this look on a glamour plate."
            : missing.Count == 0 ? "Puts this look on one of your 20 glamour plates."
            : $"You do not have every piece yet. Missing:\n{string.Join("\n", missing.Select(piece => pieces.Shown(piece).Name))}"
                + (missing.Count < gear.Count ? "\nHold Ctrl and click to make the plate without them." : string.Empty));
    }

    public void Open(Look look)
    {
        maker.Reset();
        this.open = look;
        this.Chosen = null;
        this.greeted = this.Failed = false;
        this.nextReading = 0;
    }

    public void Close()
    {
        this.open = null;
        maker.Reset();
    }

    public void Choose(int plate) => (this.Chosen, this.Plan) = (plate, plate < this.Plates.Count ? this.Plates[plate].Plan : this.Plan);

    public void ShowPlates() => maker.OpenPlates();

    /// <summary>Has the chosen plate made.</summary>
    public void Craft(Look look) => maker.Craft(look, this.Chosen!.Value);

    public void TryAgain(Look look) => maker.Craft(look, maker.Plate);

    /// <summary>Back to choosing one.</summary>
    public void Reset() => maker.Reset();

    public bool InUse(int plate) => plate < this.Plates.Count && this.Plates[plate].Content.Any(slot => slot.Item != 0);

    public bool HasLook(int plate) => this.Plates[plate].Plan is { IsDone: true, Pieces.Count: > 0 };

    /// <summary>The body says the most about an outfit. 0 for an empty plate.</summary>
    public uint FaceOf(int plate)
    {
        var content = this.Plates[plate].Content;
        return content[(int)Slot.Body].Item != 0 ? content[(int)Slot.Body].Item : content.FirstOrDefault(slot => slot.Item != 0).Item;
    }

    public string DescriptionOf(int plate) => !this.InUse(plate) ? $"Plate {plate + 1} is empty"
        : $"Plate {plate + 1}{(this.HasLook(plate) ? " has this look" : string.Empty)}\n{string.Join("\n", this.Plates[plate].Content.Where(slot => slot.Item != 0).Select(slot => this.NameOf(slot.Item)))}";

    /// <summary>Looks at the windows of the game. Call it in every frame while the page is open.</summary>
    public void Read(Look look)
    {
        if (this.Failed || Environment.TickCount64 < this.nextReading)
            return;
        this.nextReading = Environment.TickCount64 + 400;
        try
        {
            var before = this.Game;
            this.Game = maker.Game;
            if (this.Game != before)
                Plugin.Log.Information("Glamour dresser and plates: {State}", this.Game);
            this.Plates = this.Game != PlateWindowState.Plates ? []
                : [.. maker.PlansFor(look, Enumerable.Range(0, PlateMaker.Plates).Select(plate => (int?)plate)).Select((plan, plate) => (maker.ContentOf(plate), plan))];
            this.Plan = this.Chosen < this.Plates.Count ? this.Plates[this.Chosen.Value].Plan : maker.PlanFor(look, null);
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "Could not read the glamour plates");
            this.Failed = true;
            return;
        }

        // The plates open by themselves when the player comes to the dresser with everything ready, but not again after closing them.
        if (this.Game == PlateWindowState.Closed)
            this.greeted = false;
        if (this.Game != PlateWindowState.Dresser || this.greeted)
            return;
        this.greeted = true;
        if (this.Sort(look).ToStore.Count == 0)
            maker.OpenPlates();
    }

    /// <summary>What can go on a plate, what the player still has to put in the glamour dresser for it, and what they do not have.</summary>
    public (List<LookPiece> Ready, List<LookPiece> ToStore, List<LookPiece> Missing) Sort(Look look)
    {
        List<LookPiece> ready = [], toStore = [], missing = [];
        foreach (var piece in look.Kept().Where(PlatePlan.Takes))
        {
            var having = pieces.Find(piece)?.Having ?? Having.Missing;
            var isReady = this.Plan != null ? !this.Plan.NotStored.Contains(piece) : having == Having.Ready;
            (isReady ? ready : having > Having.Missing ? toStore : missing).Add(piece);
        }

        return (ready, toStore, missing);
    }

    /// <summary>Where a piece is that has to go into the glamour dresser.</summary>
    public (string Where, bool ArmoireTakesIt) WhereIs(LookPiece piece) => (pieces.Find(piece)?.Where ?? string.Empty, piece.Kind == PieceKind.Gear && armoireTakes(piece.Id));

    /// <summary>What the player should know about the plate.</summary>
    public List<(string Words, Tone Tone)> RemarksOn(Look look, PlatePlan about)
    {
        var remarks = new List<(string, Tone)>();
        if (maker.Step == PlateStep.Idle)
            Dyes("Uses up", about.UsedDyes, Tone.Plain);
        Dyes("Missing dyes:", about.LackingDyes, Tone.Warning);
        if (about.MissingDyes.Count > 0)
            remarks.Add(($"Not dyed like the look: {this.NamesOf(about.MissingDyes.Select(missing => missing.Piece).Distinct())}.", Tone.Warning));
        if (about.NotStored.Count > 0)
            remarks.Add(($"Not on the plate: {this.NamesOf(about.NotStored)}.", Tone.Warning));
        var others = look.Kept().Where(piece => !PlatePlan.Takes(piece)).ToList();
        if (others.Count > 0)
            remarks.Add(($"Plates have no place for {this.NamesOf(others)}. Put {(others.Count == 1 ? "it" : "them")} on yourself.", Tone.Soft));
        return remarks;

        void Dyes(string start, IEnumerable<(uint Item, int Count)> dyes, Tone tone)
        {
            var list = string.Join(", ", dyes.Select(dye => $"{dye.Count}\u00A0×\u00A0{this.NameOf(dye.Item)}")); // no new line after the number
            if (list.Length > 0)
                remarks.Add(($"{start} {list}.", tone));
        }
    }

    public string NamesOf(IEnumerable<LookPiece> some) => string.Join(", ", some.Select(piece => pieces.Shown(piece).Name));

    internal void ReadAgain() => this.nextReading = 0;

    internal void Choose(int? plate) => this.Chosen = plate;

    private string NameOf(uint item) => pieces.Shown(PieceKind.Gear, item).Name;
}
