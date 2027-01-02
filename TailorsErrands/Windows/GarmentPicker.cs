using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using TailorsErrands.Looks;
using TailorsErrands.Owned;

namespace TailorsErrands.Windows;

/// <summary>Everything in the game for one place on the character, as icons, with a search and filters.</summary>
public sealed class GarmentPicker(Stage stage, PieceList pieces)
{
    public const float Left = 578, Right = 1402, Top = 424;

    /// <summary>Where the search and the filters begin, next to what is in the chosen place.</summary>
    public const float Middle = 988;

    private const float Bottom = 846, Raccoon = 1300; // it sits below the right end of the list
    private const uint JobIcons = 62100; // and the number of the job

    private string text = string.Empty;
    private uint job;
    private bool dyeable;
    private bool mine;
    private Sorting sorting;
    private List<Garment> found = [];
    private int hidden; // pieces for other characters
    private (Wish Wish, Wearer? Wearer, bool Mine) foundFor;
    private Belongings? foundWith;
    private bool toTop;

    /// <returns>What the player clicked, or null.</returns>
    public Garment? Draw(Wardrobe wardrobe, Spot spot, LookPiece? worn)
    {
        var slot = Spots.SlotOf(spot);
        this.DrawSearch(slot);
        this.DrawFilters(wardrobe, slot);
        this.Search(wardrobe, slot);
        var clicked = this.DrawGrid(wardrobe, worn);
        var count = this.found.Count.ToString("N0", CultureInfo.InvariantCulture);
        var others = this.hidden switch { 0 => string.Empty, 1 => "  1 more is for another race or sex.", _ => $"  {this.hidden} more are for other races or the other sex." };
        stage.Write(stage.Fit($"{count} {(this.found.Count == 1 ? "piece" : "pieces")}.{others}", Style.Detail, Raccoon - Left), Style.Detail, Ink.Soft, Left + 4, 884);
        return clicked;
    }

    /// <summary>Everything about a piece, for a tooltip.</summary>
    public string Describe(Wardrobe wardrobe, Garment garment)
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
        if (pieces.Find(garment.Kind, garment.Id) is { } known)
            lines.Add(known.Having == Having.Missing ? $"You do not have it\n{pieces.HowToGet(garment.Kind, garment.Id)}".TrimEnd() : known.Where);
        return string.Join("\n", lines);
    }

    private void DrawSearch(Slot slot)
    {
        stage.Wide("search", Middle - 7, 316, Right - Middle + 14, 60);
        var before = this.text;
        stage.Field("##garment", Style.Field, slot is Slot.Facewear or Slot.FashionAccessory ? "Search by name" : "Search every piece in the game", Ink.Search, ref this.text, 60, Middle + 48.5f, 352.5f, Right - 42,
            ImGuiInputTextFlags.AutoSelectAll);
        if (this.text.Length > 0)
        {
            var (clicked, hovered, _) = stage.Area("clear", Right - 38, 331, 32, 32);
            stage.Part("close-lit-small", Right - 37, 332, ImGui.GetColorU32(hovered ? Ink.Dark : Ink.Search));
            if (hovered)
                stage.Tooltip("Clear the search");
            if (clicked)
                this.text = string.Empty;
        }

        this.toTop |= before != this.text;
    }

    private void DrawFilters(Wardrobe wardrobe, Slot slot)
    {
        const float Row = 394;
        const string Popup = "jobs";
        var x = Middle;
        if (slot is not (Slot.Facewear or Slot.FashionAccessory))
        {
            var name = this.job == 0 ? "Any job" : wardrobe.Jobs.First(job => job.Id == this.job).Name;
            if (stage.SmallButton(name, this.job != 0, ref x, Row, "job"))
                ImGui.OpenPopup(Popup);
            if (ImGui.IsItemHovered())
                stage.Tooltip("Shows only the gear of one job.\nAs a glamour, every job can use it, except for weapons and tools.");
            this.DrawJobs(wardrobe, Popup);
        }

        var order = this.sorting switch { Sorting.Newest => "Newest", Sorting.ItemLevel => "Item level", _ => "By name" };
        if (stage.SmallButton(order, false, ref x, Row, "sorting"))
        {
            this.sorting = (Sorting)(((int)this.sorting + 1) % 3);
            if (this.sorting == Sorting.ItemLevel && slot is Slot.Facewear or Slot.FashionAccessory)
                this.sorting = Sorting.Name;
            this.toTop = true;
        }

        if (ImGui.IsItemHovered())
            stage.Tooltip("What comes first. Click for another order.");
        if (pieces.Belongings != null && stage.SmallButton("Only mine", this.mine, ref x, Row))
            (this.mine, this.toTop) = (!this.mine, true);
        if (slot < Slot.Ears && stage.SmallButton("Dyeable", this.dyeable, ref x, Row))
            (this.dyeable, this.toTop) = (!this.dyeable, true);
    }

    private void DrawJobs(Wardrobe wardrobe, string popup)
    {
        const float Icon = 36, Step = 41, Edge = 12, Below = 415;
        const string Any = "Any job";
        var groups = wardrobe.Jobs.GroupBy(job => job.Group).ToList();
        var size = new Vector2((groups.Max(group => group.Count()) * Step) - Step + Icon + (2 * Edge), (groups.Count * Step) + 40 + (2 * Edge));
        ImGui.SetNextWindowPos(stage.At(Middle, Below));
        ImGui.SetNextWindowSize(size * stage.Scale);
        using var window = ImRaii.Popup(popup, ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (!window)
            return;
        var x = Middle + Edge - 2;
        uint? chosen = null;
        if (stage.SmallButton(Any, this.job == 0, ref x, Below + Edge + 18))
            chosen = 0;
        var y = Below + Edge + 42;
        foreach (var group in groups)
        {
            x = Middle + Edge;
            foreach (var (id, name, _) in group)
            {
                var (clicked, hovered, _) = stage.Area(name, x, y, Icon, Icon);
                stage.Bare(JobIcons + id, x, y, Icon);
                if (id == this.job)
                    stage.Frame(x, y, Icon, Icon, 5);
                if (hovered)
                {
                    stage.Glow(new Vector2(x, y), new Vector2(x + Icon, y + Icon), 5);
                    stage.Tooltip(name);
                }

                if (clicked)
                    chosen = id;
                x += Step;
            }

            y += Step;
        }

        if (chosen is not { } next)
            return;
        (this.job, this.toTop) = (next, true);
        ImGui.CloseCurrentPopup();
    }

    private void Search(Wardrobe wardrobe, Slot slot)
    {
        var wish = new Wish(slot, this.text, slot is Slot.Facewear or Slot.FashionAccessory ? 0 : this.job, this.dyeable && slot < Slot.Ears, this.sorting);
        var wanted = (wish, pieces.Wearer, this.mine && pieces.Belongings != null);
        if (wanted == this.foundFor && (!wanted.Item3 || pieces.Belongings == this.foundWith))
            return;
        this.toTop |= wanted.wish.Slot != this.foundFor.Wish.Slot;
        (this.foundFor, this.foundWith) = (wanted, pieces.Belongings);
        var all = wardrobe.Find(wish);
        if (wanted.Item3)
            all = all.FindAll(garment => pieces.Find(garment.Kind, garment.Id) is { Having: > Having.Missing });
        this.found = wanted.Item2 is { } wearer ? all.FindAll(garment => wardrobe.Fits(garment, wearer)) : all;
        this.hidden = all.Count - this.found.Count;
    }

    private Garment? DrawGrid(Wardrobe wardrobe, LookPiece? worn)
    {
        const int Columns = 11;
        const float Side = 66, Step = 73;
        ImGui.SetCursorScreenPos(stage.At(Left, Top));
        using var list = ImRaii.Child("garments", new Vector2(Right - Left, Bottom - Top) * stage.Scale);
        if (!list)
            return null;
        if (this.toTop)
            ImGui.SetScrollY(0);
        this.toTop = false;
        var start = stage.From(ImGui.GetCursorScreenPos());
        if (this.found.Count == 0)
        {
            var words = this.text.Trim();
            stage.Write(words.Length > 0 ? stage.Fit($"Nothing matches \"{words}\".", Style.Field, Right - Left - 12) : "Nothing here.", Style.Field, Ink.Soft, start.X + 4, start.Y + 30);
            if (this.job != 0 || this.mine || this.dyeable)
                stage.Write("One of the purple filters may hide it.", Style.Detail, Ink.Soft, start.X + 4, start.Y + 56);
        }

        // Only what can be seen, because there are thousands.
        Garment? clicked = null;
        var first = Math.Max(0, (int)((Top - start.Y) / Step)) * Columns;
        var last = Math.Min(this.found.Count, first + (((int)((Bottom - Top) / Step) + 2) * Columns));
        for (var i = first; i < last; i++)
        {
            var garment = this.found[i];
            float x = start.X + 2 + (i % Columns * Step), y = start.Y + 3 + (i / Columns * Step);
            var (here, hovered, _) = stage.Area($"{garment.Kind} {garment.Id}", x, y, Side, Side);
            stage.Icon(garment.Icon, x, y, Side);
            if (pieces.Find(garment.Kind, garment.Id) is { Having: > Having.Missing and var having })
                stage.Dot(x + Side - 7, y + 7, 6.5f, having == Having.Ready ? Ink.Ready : Ink.Elsewhere);
            if (worn?.Kind == garment.Kind && worn.Id == garment.Id)
                stage.Frame(x, y, Side, Side, 5);
            if (hovered)
            {
                stage.Glow(new Vector2(x, y), new Vector2(x + Side, y + Side), 5);
                stage.Tooltip(this.Describe(wardrobe, garment));
            }

            if (here)
                clicked = garment;
        }

        ImGui.SetCursorScreenPos(stage.At(start.X, start.Y));
        ImGui.Dummy(new Vector2(1, ((this.found.Count + Columns - 1) / Columns * Step) + 6) * stage.Scale);
        return clicked;
    }
}
