using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using TailorsErrands.Looks;
using TailorsErrands.Pages;

namespace TailorsErrands.Windows;

/// <summary>
/// The atelier: the character with a place for each piece around it, like in the game's window for glamour plates. Next to it is everything in the game that
/// can be worn there, or the dyes for it.
/// </summary>
public sealed class AtelierView(Stage stage, AtelierDesk desk, PieceFacts pieces, CharacterBox box)
{
    private const float Left = GarmentPicker.Left, Right = GarmentPicker.Middle - 14; // of what is in the chosen place. The search is next to it, the list below.
    private const float Side = 46, Step = 62; // of the places around the character

    private readonly Atelier atelier = desk.Atelier;
    private readonly GarmentPicker garments = new(stage, pieces, desk.Search);
    private readonly DyePicker dyes = new(stage, desk.Dyes);

    public enum Choice
    {
        Stay,
        Back,
        Done,
        Export,
    }

    /// <summary>In place of the search of the catalog.</summary>
    public Choice DrawButtons()
    {
        const float Middle = 283;
        var x = 241f;
        var choice = stage.Button("‹ Catalog", true, ref x, Middle) ? Choice.Back : Choice.Stay;
        var empty = desk.IsEmpty;
        if (empty)
        {
            var known = desk.CanStartWithWorn;
            if (stage.Button("Start with what I wear", false, ref x, Middle, known))
                desk.StartWithWorn();
            if (ImGui.IsItemHovered())
                stage.Tooltip(known ? "Puts on everything your character wears right now, with its dyes." : "Log in to start with what your character wears.");
        }
        else if (stage.Button("New look", false, ref x, Middle))
        {
            desk.Begin();
            return choice;
        }

        if ((!empty || this.atelier.CanUndo) && stage.Button("Undo", false, ref x, Middle, this.atelier.CanUndo))
            this.atelier.Undo();
        if (empty)
            return choice;
        var right = 1338 - stage.WidthOfButton("Done"); // next to the tag that is pinned on the page
        var before = right - 6 - stage.WidthOfButton("Export");
        var ownWork = desk.IsOwnWork;
        if (stage.Button("Export", false, ref before, Middle, ownWork))
            choice = Choice.Export;
        if (ImGui.IsItemHovered())
            stage.Tooltip(ownWork ? "Gives this look to a friend, or to Eorzea Collection." : "This is still the look of somebody else.\nMake it your own first.");
        if (stage.Button("Done", true, ref right, Middle))
            choice = Choice.Done;
        if (ImGui.IsItemHovered())
            stage.Tooltip(ownWork ? "Shows this look with everything you need for it.\nIt is in your catalog already." : "Back to the look. You did not change anything.");
        return choice;
    }

    public void Draw()
    {
        desk.OpenWardrobe();
        // The places are in front of the character. What comes first gets the mouse, and what comes last is on top.
        var places = AtelierDesk.AtLeft.Select((spot, i) => (Spot: spot, X: 261f, Y: 341 + (i * Step), Dyes: 261 + Side + 10))
            .Concat(AtelierDesk.AtRight.Select((spot, i) => (Spot: spot, X: 535 - Side, Y: 341 + (i * Step), Dyes: 535 - Side - 10)))
            .Select(place => (place.Spot, place.X, place.Y, place.Dyes, Over: this.React(place.Spot, place.X, place.Y, place.Dyes))).ToList();
        box.DrawPicture(this.atelier.Look, true, places.Any(place => place.Over != null));
        foreach (var place in places)
            this.DrawPlace(place.Spot, place.X, place.Y, place.Dyes, place.Over);
        this.DrawWords();
        this.DrawChosen();
        if (this.atelier.Wardrobe is not { } wardrobe)
        {
            stage.Write(desk.Failed ? "Could not read the pieces of the game." : "Opening the wardrobe...", Style.Field, Ink.Soft, Left + 4, 452);
            return;
        }

        var worn = this.atelier.At(desk.Chosen);
        if (desk.Channel is { } at && worn != null)
        {
            if (this.dyes.Draw(worn.Dyes.ElementAtOrDefault(at)) is { } dye)
                this.atelier.Dye(desk.Chosen, at, dye);
        }
        else if (this.garments.Draw(wardrobe, desk.Chosen, worn) is { } garment)
        {
            this.atelier.Wear(desk.Chosen, garment);
        }
    }

    /// <returns>What the mouse is over: a dye, or -1 for the piece.</returns>
    private int? React(Spot spot, float x, float y, float dots)
    {
        int? over = null;
        var channels = desk.ChannelsAt(spot);
        for (var i = 0; i < channels; i++)
        {
            var dot = stage.Area($"{spot} dye {i}", dots - 9, y + (i * 19) + 4, 18, 18);
            if (dot.Clicked)
                desk.Choose(spot, i);
            if (dot.Hovered)
                over = i;
        }

        var (clicked, hovered, _) = stage.Area($"{spot}", x, y, Side, Side);
        if (clicked && ImGui.GetIO().KeyCtrl)
            this.atelier.TakeOff(spot);
        else if (clicked)
            desk.Choose(spot);
        return hovered ? -1 : over;
    }

    private void DrawPlace(Spot spot, float x, float y, float dots, int? over)
    {
        var piece = this.atelier.At(spot);
        if (piece == null)
            stage.Empty(spot, x, y, Side);
        else
            stage.Icon(pieces.Shown(piece).Icon, x, y, Side);
        if (spot == desk.Chosen)
            stage.Frame(x, y, Side, Side, 5);
        if (over < 0)
            stage.Glow(new Vector2(x, y), new Vector2(x + Side, y + Side), 5);
        for (var i = 0; i < desk.ChannelsAt(spot); i++)
        {
            var dye = piece!.Dyes.ElementAtOrDefault(i);
            stage.Dot(dots, y + (i * 19) + 13, 6.5f, dye == 0 ? null : desk.Dyes.ColourOf(dye));
            if (over == i)
                stage.Tooltip($"{desk.Dyes.NameOf(dye)}\nClick for another dye");
        }

        if (over < 0)
            stage.Tooltip(desk.DescriptionOf(spot));
    }

    // The lines on the card: the name of the look, and who can wear it.
    private void DrawWords()
    {
        var look = this.atelier.Look;
        var title = look.Title;
        if (stage.Field("##title", Style.Title, "Name your look", Ink.Soft, ref title, 80, CharacterBox.Left, 844, CharacterBox.Right))
            desk.Rename(title);
        if (ImGui.IsItemDeactivatedAfterEdit())
            desk.Save();

        var room = box.DrawCount(look);
        if (desk.Who is not var (who, nobody))
        {
            stage.Write("Choose a place, then a piece", Style.Author, Ink.Soft, CharacterBox.Left + 1, 873);
            return;
        }

        stage.Write(stage.Fit(who, Style.Author, room), Style.Author, nobody ? Ink.Warning : Ink.Soft, CharacterBox.Left + 1, 873);
        if (stage.Points(CharacterBox.Left, 852, room, 28))
            stage.Tooltip($"{who}\nAs a glamour, clothes and accessories fit every job and level.\nOnly weapons and tools belong to a job.");
    }

    // What is in the chosen place, and what can be changed about it.
    private void DrawChosen()
    {
        const float Icon = 48, Words = Left + Icon + 14, Tabs = 394;
        const string TakeOff = "Take off";
        var piece = this.atelier.At(desk.Chosen);
        var (channels, channel) = (desk.ChannelsAt(desk.Chosen), desk.Channel);
        if (piece == null)
        {
            stage.Empty(desk.Chosen, Left + 4, 320, Icon);
            stage.Write(Spots.NameOf(desk.Chosen), Style.Status, Ink.Dark, Words, 339);
            stage.Write("Nothing here yet", Style.Detail, Ink.Soft, Words, 363);
        }
        else
        {
            var (name, icon) = pieces.Shown(piece);
            stage.Icon(icon, Left + 4, 320, Icon);
            var x = Right - stage.WidthOfSmallButton(TakeOff);
            var room = x - Words - 8;
            if (stage.SmallButton(TakeOff, false, ref x, 344))
                this.atelier.TakeOff(desk.Chosen);
            stage.Write(stage.Fit(name, Style.Status, room), Style.Status, Ink.Dark, Words, 339);
            if (!pieces.Fits(piece))
            {
                stage.Write(stage.Fit(PieceFacts.ForOthers, Style.Detail, room), Style.Detail, Ink.Warning, Words, 363);
            }
            else if (pieces.Belongings != null)
            {
                stage.State(pieces.StateOf(piece.Kind, piece.Id, 0), Words, 363, Words + room, true);
            }

            if (stage.Points(Left, 318, room + Icon + 16, 54) && this.atelier.Wardrobe?.Find(piece.Kind, piece.Id) is { } garment)
                stage.Tooltip(string.Join("\n", desk.Search.Describe(this.atelier.Wardrobe, garment)));
        }

        var left = Left;
        if (stage.SmallButton("Pieces", channel == null, ref left, Tabs))
            desk.Choose(desk.Chosen);
        const float Around = 61; // what such a button has next to its words
        var colours = Enumerable.Range(0, channels).Select(i => piece!.Dyes.ElementAtOrDefault(i)).ToList();
        var most = float.MaxValue; // for a name
        if (channels > 0)
        {
            var (widths, free) = (colours.Select(dye => stage.WidthOf(desk.Dyes.NameOf(dye), Style.Detail) + Around).ToList(), Right - left);
            if (widths.Sum() > free) // a short name leaves its room to the long one
                most = MathF.Max(free / channels, free - (channels > 1 ? widths.Min() : 0)) - Around;
        }

        foreach (var (i, dye) in colours.Index())
        {
            var name = desk.Dyes.NameOf(dye);
            var words = stage.Fit(name, Style.Detail, most);
            if (stage.SmallButton(words, channel == i, ref left, Tabs, $"dye {i}", dye == 0 ? Vector4.Zero : desk.Dyes.ColourOf(dye)))
                desk.Choose(desk.Chosen, i);
            if (words != name && ImGui.IsItemHovered())
                stage.Tooltip(name);
        }

        if (piece is { Kind: PieceKind.Gear } && channels == 0 && this.atelier.Wardrobe != null)
            stage.Write("Can not be dyed", Style.Detail, Ink.Soft, left + 8, Tabs + 6);
    }
}
