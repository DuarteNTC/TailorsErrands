using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TailorsErrands.Looks;
using TailorsErrands.Owned;

namespace TailorsErrands.Pages;

/// <summary>Everything in the game for one place on the character, with a search and filters.</summary>
public sealed class GarmentSearch(PieceFacts pieces)
{
    /// <summary>What the player searches for.</summary>
    public string Text = string.Empty;

    private uint job;
    private bool dyeable;
    private bool mine;
    private (Wish Wish, Wearer? Wearer, bool Mine) foundFor;
    private Belongings? foundWith;
    private bool toTop;

    /// <summary>Only the gear of this job. A row in the ClassJob sheet, 0 for every job.</summary>
    public uint Job
    {
        get => this.job;
        set => (this.job, this.toTop) = (value, true);
    }

    public bool Dyeable
    {
        get => this.dyeable;
        set => (this.dyeable, this.toTop) = (value, true);
    }

    /// <summary>Only what the player has.</summary>
    public bool Mine
    {
        get => this.mine;
        set => (this.mine, this.toTop) = (value, true);
    }

    public Sorting Sorting { get; private set; }

    public IReadOnlyList<Garment> Found { get; private set; } = [];

    /// <summary>How many more there are for other characters.</summary>
    public int Hidden { get; private set; }

    public bool KnowsMine => pieces.Belongings != null;

    /// <summary>One of the filters could hide what the player looks for.</summary>
    public bool IsFiltered => this.job != 0 || this.mine || this.dyeable;

    public string OrderName => this.Sorting switch { Sorting.Newest => "Newest", Sorting.ItemLevel => "Item level", _ => "By name" };

    public string CountWords => $"{this.Found.Count.ToString("N0", CultureInfo.InvariantCulture)} {(this.Found.Count == 1 ? "piece" : "pieces")}";

    /// <summary>Empty if the character could wear all of them.</summary>
    public string HiddenWords => this.Hidden switch { 0 => string.Empty, 1 => "1 more is for another race or sex.", _ => $"{this.Hidden} more are for other races or the other sex." };

    /// <summary>Facewear and accessories are for every job, and have no level.</summary>
    public static bool IsPlain(Slot slot) => slot is Slot.Facewear or Slot.FashionAccessory;

    public void NextOrder(Slot slot)
    {
        this.Sorting = (Sorting)(((int)this.Sorting + 1) % 3);
        if (this.Sorting == Sorting.ItemLevel && IsPlain(slot))
            this.Sorting = Sorting.Name;
        this.toTop = true;
    }

    /// <summary>Searches again if something changed since the last time.</summary>
    /// <returns>Whether the list should start at its top again.</returns>
    public bool Run(Wardrobe wardrobe, Slot slot)
    {
        var wish = new Wish(slot, this.Text, IsPlain(slot) ? 0 : this.job, this.dyeable && slot < Slot.Ears, this.Sorting);
        var wanted = (wish, pieces.Wearer, this.mine && pieces.Belongings != null);
        this.toTop |= wish.Slot != this.foundFor.Wish.Slot || wish.Text != this.foundFor.Wish.Text;
        if (wanted != this.foundFor || (wanted.Item3 && pieces.Belongings != this.foundWith))
        {
            (this.foundFor, this.foundWith) = (wanted, pieces.Belongings);
            var all = wardrobe.Find(wish);
            if (wanted.Item3)
                all = all.FindAll(garment => pieces.Find(garment.Kind, garment.Id) is { Having: > Having.Missing });
            this.Found = wanted.Item2 is { } wearer ? all.FindAll(garment => wardrobe.Fits(garment, wearer)) : all;
            this.Hidden = all.Count - this.Found.Count;
        }

        var start = this.toTop;
        this.toTop = false;
        return start;
    }

    /// <summary>Everything about a piece, a line each. The first one is its name.</summary>
    public List<string> Describe(Wardrobe wardrobe, Garment garment)
    {
        var lines = new List<string> { garment.Name };
        if (garment.Kind == PieceKind.Gear)
        {
            lines.Add($"Level {garment.Level}, item level {garment.ItemLevel}");
            lines.Add(wardrobe.NameOf(wardrobe.JobsFor([garment])));
            if (wardrobe.JobsFor([garment]) != wardrobe.JobsForGlamour([garment]))
                lines.Add("As a glamour it fits every job and level");
            lines.Add(garment.Channels switch { 0 => "Can not be dyed", 1 => "Takes one dye", _ => "Takes two dyes" });
        }

        var (onlineStore, name, seasonal) = pieces.TagsOf(garment.Kind, garment.Id);
        if (onlineStore)
            lines.Add("Sold on the Online Store");
        if (name != null)
            lines.Add(name.Length > 0 ? $"From an event: {name}" : seasonal ? "From a seasonal event" : "From an event");
        if (pieces.Find(garment.Kind, garment.Id) is not { } known)
            return lines;
        lines.Add(known.Having == Having.Missing ? "You do not have it" : known.Where);
        if (known.Having == Having.Missing && pieces.HowToGet(garment.Kind, garment.Id) is { Length: > 0 } way)
            lines.Add(way);
        return lines;
    }
}
