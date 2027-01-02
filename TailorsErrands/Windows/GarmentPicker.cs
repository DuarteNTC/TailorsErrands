using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using TailorsErrands.Looks;
using TailorsErrands.Owned;
using TailorsErrands.Pages;

namespace TailorsErrands.Windows;

/// <summary>Everything in the game for one place on the character, as icons, with a search and filters.</summary>
public sealed class GarmentPicker(Stage stage, PieceFacts pieces, GarmentSearch search)
{
    public const float Left = 578, Right = 1402, Top = 424;

    /// <summary>Where the search and the filters begin, next to what is in the chosen place.</summary>
    public const float Middle = 988;

    private const float Bottom = 846, Raccoon = 1300; // it sits below the right end of the list
    private const uint JobIcons = 62100; // and the number of the job

    /// <returns>What the player clicked, or null.</returns>
    public Garment? Draw(Wardrobe wardrobe, Spot spot, LookPiece? worn)
    {
        var slot = Spots.SlotOf(spot);
        this.DrawSearch(slot);
        this.DrawFilters(wardrobe, slot);
        var clicked = this.DrawGrid(wardrobe, worn, search.Run(wardrobe, slot));
        stage.Write(stage.Fit($"{search.CountWords}.{(search.Hidden > 0 ? "  " : string.Empty)}{search.HiddenWords}", Style.Detail, Raccoon - Left), Style.Detail, Ink.Soft, Left + 4, 884);
        return clicked;
    }

    private void DrawSearch(Slot slot)
    {
        stage.Wide("search", Middle - 7, 316, Right - Middle + 14, 60);
        stage.Field("##garment", Style.Field, GarmentSearch.IsPlain(slot) ? "Search by name" : "Search every piece in the game", Ink.Search, ref search.Text, 60, Middle + 48.5f, 352.5f, Right - 42,
            ImGuiInputTextFlags.AutoSelectAll);
        if (search.Text.Length > 0)
        {
            var (clicked, hovered, _) = stage.Area("clear", Right - 38, 331, 32, 32);
            stage.Part("close-lit-small", Right - 37, 332, ImGui.GetColorU32(hovered ? Ink.Dark : Ink.Search));
            if (hovered)
                stage.Tooltip("Clear the search");
            if (clicked)
                search.Text = string.Empty;
        }
    }

    private void DrawFilters(Wardrobe wardrobe, Slot slot)
    {
        const float Row = 394;
        const string Popup = "jobs";
        var x = Middle;
        if (!GarmentSearch.IsPlain(slot))
        {
            var name = search.Job == 0 ? "Any job" : wardrobe.Jobs.First(job => job.Id == search.Job).Name;
            if (stage.SmallButton(name, search.Job != 0, ref x, Row, "job"))
                ImGui.OpenPopup(Popup);
            if (ImGui.IsItemHovered())
                stage.Tooltip("Shows only the gear of one job.\nAs a glamour, every job can use it, except for weapons and tools.");
            this.DrawJobs(wardrobe, Popup);
        }

        if (stage.SmallButton(search.OrderName, false, ref x, Row, "sorting"))
            search.NextOrder(slot);
        if (ImGui.IsItemHovered())
            stage.Tooltip("What comes first. Click for another order.");
        if (search.KnowsMine && stage.SmallButton("Only mine", search.Mine, ref x, Row))
            search.Mine = !search.Mine;
        if (slot < Slot.Ears && stage.SmallButton("Dyeable", search.Dyeable, ref x, Row))
            search.Dyeable = !search.Dyeable;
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
        if (stage.SmallButton(Any, search.Job == 0, ref x, Below + Edge + 18))
            chosen = 0;
        var y = Below + Edge + 42;
        foreach (var group in groups)
        {
            x = Middle + Edge;
            foreach (var (id, name, _) in group)
            {
                var (clicked, hovered, _) = stage.Area(name, x, y, Icon, Icon);
                stage.Bare(JobIcons + id, x, y, Icon);
                if (id == search.Job)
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
        search.Job = next;
        ImGui.CloseCurrentPopup();
    }

    private Garment? DrawGrid(Wardrobe wardrobe, LookPiece? worn, bool fromTop)
    {
        const int Columns = 11;
        const float Side = 66, Step = 73;
        ImGui.SetCursorScreenPos(stage.At(Left, Top));
        using var list = ImRaii.Child("garments", new Vector2(Right - Left, Bottom - Top) * stage.Scale);
        if (!list)
            return null;
        if (fromTop)
            ImGui.SetScrollY(0);
        var start = stage.From(ImGui.GetCursorScreenPos());
        if (search.Found.Count == 0)
        {
            var words = search.Text.Trim();
            stage.Write(words.Length > 0 ? stage.Fit($"Nothing matches \"{words}\".", Style.Field, Right - Left - 12) : "Nothing here.", Style.Field, Ink.Soft, start.X + 4, start.Y + 30);
            if (search.IsFiltered)
                stage.Write("One of the purple filters may hide it.", Style.Detail, Ink.Soft, start.X + 4, start.Y + 56);
        }

        // Only what can be seen, because there are thousands.
        Garment? clicked = null;
        var first = Math.Max(0, (int)((Top - start.Y) / Step)) * Columns;
        var last = Math.Min(search.Found.Count, first + (((int)((Bottom - Top) / Step) + 2) * Columns));
        for (var i = first; i < last; i++)
        {
            var garment = search.Found[i];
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
                stage.Tooltip(string.Join("\n", search.Describe(wardrobe, garment)));
            }

            if (here)
                clicked = garment;
        }

        ImGui.SetCursorScreenPos(stage.At(start.X, start.Y));
        ImGui.Dummy(new Vector2(1, ((search.Found.Count + Columns - 1) / Columns * Step) + 6) * stage.Scale);
        return clicked;
    }
}
