using System;
using System.Collections.Generic;
using System.Linq;
using TailorsErrands.Owned;
using TailorsErrands.Plates;

/// <summary>Stands in for the game's windows. Behaves the way the game does, as far as that was read from its code.</summary>
internal sealed class PretendPlates : IPlateWindow
{
    private readonly PlateSlot[][] saved = [.. Enumerable.Range(0, 20).Select(_ => new PlateSlot[12])];
    private PlateSlot[] current = new PlateSlot[12];
    private readonly bool[] changed = new bool[12];
    private readonly bool[] known = [.. Enumerable.Repeat(true, 12)]; // the game has looked up the piece since it was put there
    private readonly List<(int Slot, int Channel, uint Item)> promised = [];
    private Action? answerYes; // what a yes to the question does
    private int asksIn = -1;
    private int armoireIn = -1;

    public List<StoredPiece> InDresser { get; } = [];

    public List<StoredPiece> InArmoire { get; } = [];

    public Dictionary<uint, int> Bag { get; } = [];

    /// <summary>Pieces for another race or sex.</summary>
    public HashSet<uint> Refused { get; } = [];

    /// <summary>Everything that was asked of the game.</summary>
    public List<string> Clicks { get; } = [];

    public Action? OnArmoireLoaded { get; set; }

    public bool SilentAboutQuestions { get; set; }

    public PlateWindowState State { get; set; } = PlateWindowState.Plates;

    public bool ArmoireLoaded { get; set; } = true;

    public bool Asks { get; private set; }

    public bool Changing { get; private set; }

    public bool Unsaved => this.changed.Contains(true);

    public int Selected { get; private set; }

    public IReadOnlyList<PlateSlot> Current => [.. this.current];

    public IReadOnlyList<PlateSlot> Saved(int plate) => this.saved[plate];

    public IReadOnlyCollection<StoredPiece>? Stored() => this.State == PlateWindowState.Closed ? null : [.. this.InDresser, .. this.InArmoire];

    public IReadOnlyDictionary<uint, int> Inventory() => this.Bag;

    public void SetSaved(int plate, int slot, PlateSlot piece)
    {
        this.saved[plate][slot] = piece;
        if (plate == this.Selected)
            this.current = [.. this.saved[plate]];
    }

    public void OpenPlates()
    {
        this.Clicks.Add("open plates");
        this.State = PlateWindowState.Plates;
    }

    public void OpenArmoire()
    {
        this.Clicks.Add("open armoire");
        this.armoireIn = 3;
    }

    public void Select(int plate)
    {
        this.Clicks.Add($"plate {plate}");
        if (this.Unsaved)
            this.Ask(() => Switch());
        else
            Switch();

        void Switch()
        {
            this.Selected = plate;
            this.current = [.. this.saved[plate]];
            this.Settle();
            this.Changing = true;
        }
    }

    public void Put(int slot, StoredPiece piece)
    {
        this.Clicks.Add($"put {piece.Item} in {slot} from {piece.Storage} {piece.Place}");
        if (this.Asks || this.Refused.Contains(piece.Item))
            return;
        this.promised.RemoveAll(dye => dye.Slot == slot);
        this.current[slot] = new PlateSlot(piece.Item, piece.Dyes);
        this.changed[slot] = this.Changing = true;
        this.known[slot] = false;
    }

    public void Clear(int slot)
    {
        this.Clicks.Add($"clear {slot}");
        if (this.Asks)
            return;
        this.promised.RemoveAll(dye => dye.Slot == slot);
        this.current[slot] = default;
        this.changed[slot] = this.Changing = true;
    }

    public bool Dye(int slot, Dyeing dyeing)
    {
        this.Clicks.Add($"dye {slot} {dyeing.Channel}:{dyeing.Dye} with {dyeing.Item}");
        if (this.Asks || !this.known[slot] || this.Bag.GetValueOrDefault(dyeing.Item) <= this.promised.Count(dye => dye.Item == dyeing.Item))
            return false;
        this.promised.Add((slot, dyeing.Channel, dyeing.Item));
        var had = this.current[slot].Dyes;
        this.current[slot] = this.current[slot] with { Dyes = dyeing.Channel == 0 ? had with { First = dyeing.Dye } : had with { Second = dyeing.Dye } };
        this.changed[slot] = this.Changing = true;
        return true;
    }

    public void Save()
    {
        this.Clicks.Add("save");
        this.Ask(() =>
        {
            this.saved[this.Selected] = [.. this.current];
            this.promised.ForEach(dye => this.Bag[dye.Item]--);
            this.Settle();
        });
    }

    /// <summary>The player answers the question.</summary>
    public void Answer(bool yes)
    {
        if (!this.Asks)
            throw new InvalidOperationException("There is no question");
        this.Asks = false;
        if (yes)
            this.answerYes!();
    }

    /// <summary>The game goes on for a moment.</summary>
    public void Tick()
    {
        this.Changing = false;
        Array.Fill(this.known, true);
        if (this.asksIn >= 0 && this.asksIn-- == 0)
            this.Asks = !this.SilentAboutQuestions;
        if (this.armoireIn >= 0 && this.armoireIn-- == 0)
        {
            this.ArmoireLoaded = true;
            this.OnArmoireLoaded?.Invoke();
        }
    }

    private void Ask(Action yes)
    {
        this.answerYes = yes;
        this.asksIn = 1;
    }

    private void Settle()
    {
        Array.Clear(this.changed);
        this.promised.Clear();
    }
}
