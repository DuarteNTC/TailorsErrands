using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using TailorsErrands.Looks;
using TailorsErrands.Owned;

namespace TailorsErrands.Windows;

/// <summary>
/// The atelier: the character with a place for each piece around it, like in the game's window for glamour plates. Next to it is everything in the game that
/// can be worn there, or the dyes for it.
/// </summary>
/// <param name="createWardrobe">Reads everything there is to wear. It takes a moment, so it runs in the background.</param>
/// <param name="readWorn">What the character wears right now.</param>
/// <param name="save">Saves the looks, for what is not a change of the pieces.</param>
public sealed class AtelierView(Stage stage, PieceList pieces, CharacterBox box, Atelier atelier, GarmentPicker garments, DyePicker dyes, Func<Wardrobe> createWardrobe,
    Func<List<WornPiece>> readWorn, Action save)
{
    private const float Left = GarmentPicker.Left, Right = GarmentPicker.Middle - 14; // of what is in the chosen place. The search is next to it, the list below.
    private const float Side = 46, Step = 62; // of the places around the character

    // In the order of the game.
    private static readonly Spot[] AtLeft = [Spot.MainHand, Spot.Head, Spot.Body, Spot.Hands, Spot.Legs, Spot.Feet, Spot.Facewear];
    private static readonly Spot[] AtRight = [Spot.OffHand, Spot.Ears, Spot.Neck, Spot.Wrists, Spot.RightRing, Spot.LeftRing, Spot.FashionAccessory];

    private Task<Wardrobe>? work;
    private bool failed;
    private Spot chosen = Spot.Body;
    private int? channel; // the dye that is being chosen, null while it is the piece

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
        var empty = atelier.Look.Pieces.Count == 0;
        if (empty)
        {
            var known = atelier.Wardrobe != null && pieces.Belongings != null;
            if (stage.Button("Start with what I wear", false, ref x, Middle, known))
                atelier.Copy(readWorn());
            if (ImGui.IsItemHovered())
                stage.Tooltip(known ? "Puts on everything your character wears right now, with its dyes." : "Log in to start with what your character wears.");
        }
        else if (stage.Button("New look", false, ref x, Middle))
        {
            atelier.Begin();
            this.channel = null;
            return choice;
        }

        if ((!empty || atelier.CanUndo) && stage.Button("Undo", false, ref x, Middle, atelier.CanUndo))
            atelier.Undo();
        if (empty)
            return choice;
        var right = 1338 - stage.WidthOfButton("Done"); // next to the tag that is pinned on the page
        var before = right - 6 - stage.WidthOfButton("Export");
        var ownWork = atelier.CopyOf == null;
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
        this.OpenWardrobe();
        // The places are in front of the character. What comes first gets the mouse, and what comes last is on top.
        var places = AtLeft.Select((spot, i) => (Spot: spot, X: 261f, Y: 341 + (i * Step), Dyes: 261 + Side + 10))
            .Concat(AtRight.Select((spot, i) => (Spot: spot, X: 535 - Side, Y: 341 + (i * Step), Dyes: 535 - Side - 10)))
            .Select(place => (place.Spot, place.X, place.Y, place.Dyes, Over: this.React(place.Spot, place.X, place.Y, place.Dyes))).ToList();
        box.DrawPicture(atelier.Look, true, places.Any(place => place.Over != null));
        foreach (var place in places)
            this.DrawPlace(place.Spot, place.X, place.Y, place.Dyes, place.Over);
        this.DrawWords();
        this.DrawChosen();
        if (atelier.Wardrobe is not { } wardrobe)
        {
            stage.Write(this.failed ? "Could not read the pieces of the game." : "Opening the wardrobe...", Style.Field, Ink.Soft, Left + 4, 452);
            return;
        }

        var worn = atelier.At(this.chosen);
        if (this.channel is { } at && worn != null)
        {
            if (dyes.Draw(worn.Dyes.ElementAtOrDefault(at)) is { } dye)
                atelier.Dye(this.chosen, at, dye);
        }
        else if (garments.Draw(wardrobe, this.chosen, worn) is { } garment)
        {
            atelier.Wear(this.chosen, garment);
        }
    }

    private void OpenWardrobe()
    {
        if (atelier.Wardrobe != null || this.failed)
            return;
        this.work ??= Task.Run(createWardrobe);
        if (this.work.IsCompletedSuccessfully)
            atelier.Wardrobe = this.work.Result;
        this.failed = this.work.IsFaulted;
        if (this.failed)
            Plugin.Log.Error(this.work.Exception!, "Could not read what there is to wear");
    }

    private static int Channels(LookPiece? piece, Atelier atelier) => piece == null ? 0 : atelier.ChannelsOf(piece);

    /// <returns>What the mouse is over: a dye, or -1 for the piece.</returns>
    private int? React(Spot spot, float x, float y, float dots)
    {
        int? over = null;
        var channels = Channels(atelier.At(spot), atelier);
        for (var i = 0; i < channels; i++)
        {
            var dot = stage.Area($"{spot} dye {i}", dots - 9, y + (i * 19) + 4, 18, 18);
            if (dot.Clicked)
                (this.chosen, this.channel) = (spot, i);
            if (dot.Hovered)
                over = i;
        }

        var (clicked, hovered, _) = stage.Area($"{spot}", x, y, Side, Side);
        if (clicked && ImGui.GetIO().KeyCtrl)
            atelier.TakeOff(spot);
        else if (clicked)
            (this.chosen, this.channel) = (spot, null);
        return hovered ? -1 : over;
    }

    private void DrawPlace(Spot spot, float x, float y, float dots, int? over)
    {
        var piece = atelier.At(spot);
        if (piece == null)
            stage.Empty(spot, x, y, Side);
        else
            stage.Icon(pieces.Shown(piece).Icon, x, y, Side);
        if (spot == this.chosen)
            stage.Frame(x, y, Side, Side, 5);
        if (over < 0)
            stage.Glow(new Vector2(x, y), new Vector2(x + Side, y + Side), 5);
        for (var i = 0; i < Channels(piece, atelier); i++)
        {
            var dye = piece!.Dyes.ElementAtOrDefault(i);
            stage.Dot(dots, y + (i * 19) + 13, 6.5f, dye == 0 ? null : dyes.ColourOf(dye));
            if (over == i)
                stage.Tooltip($"{dyes.NameOf(dye)}\nClick for another dye");
        }

        if (over < 0)
            stage.Tooltip(piece == null ? Spots.NameOf(spot) : $"{Spots.NameOf(spot)}: {pieces.Shown(piece).Name}{(pieces.Fits(piece) ? "" : $"\n{PieceList.ForOthers}")}\nCtrl + click to take it off");
    }

    // The lines on the card: the name of the look, and who can wear it.
    private void DrawWords()
    {
        var look = atelier.Look;
        var title = look.Title;
        if (stage.Field("##title", Style.Title, "Name your look", Ink.Soft, ref title, 80, CharacterBox.Left, 844, CharacterBox.Right))
            look.Title = title;
        if (ImGui.IsItemDeactivatedAfterEdit())
            save();

        var room = box.DrawCount(look);
        var worn = atelier.Wardrobe == null ? [] : look.Kept().Select(piece => atelier.Wardrobe.Find(piece.Kind, piece.Id)).OfType<Garment>().Where(garment => garment.Kind == PieceKind.Gear).ToList();
        if (worn.Count == 0)
        {
            stage.Write("Choose a place, then a piece", Style.Author, Ink.Soft, CharacterBox.Left + 1, 873);
            return;
        }

        var jobs = atelier.Wardrobe!.JobsFor(worn);
        var level = worn.Max(garment => garment.Level);
        var who = jobs == 0 ? "No job can wear all of it" : $"{atelier.Wardrobe.NameOf(jobs)}{(level > 1 ? $", Lv. {level}" : string.Empty)}";
        stage.Write(stage.Fit(who, Style.Author, room), Style.Author, jobs == 0 ? Ink.Warning : Ink.Soft, CharacterBox.Left + 1, 873);
        if (stage.Points(CharacterBox.Left, 852, room, 28))
            stage.Tooltip(jobs == 0 ? "Some of these pieces are for different jobs.\nIn the game each job only shows the pieces it can wear." : $"Who can wear all of it:\n{who}");
    }

    // What is in the chosen place, and what can be changed about it.
    private void DrawChosen()
    {
        const float Icon = 48, Words = Left + Icon + 14, Tabs = 394;
        const string TakeOff = "Take off";
        var piece = atelier.At(this.chosen);
        var channels = Channels(piece, atelier);
        if (this.channel >= channels)
            this.channel = null;
        if (piece == null)
        {
            stage.Empty(this.chosen, Left + 4, 320, Icon);
            stage.Write(Spots.NameOf(this.chosen), Style.Status, Ink.Dark, Words, 339);
            stage.Write("Nothing here yet", Style.Detail, Ink.Soft, Words, 363);
        }
        else
        {
            var (name, icon) = pieces.Shown(piece);
            stage.Icon(icon, Left + 4, 320, Icon);
            var x = Right - stage.WidthOfSmallButton(TakeOff);
            var room = x - Words - 8;
            if (stage.SmallButton(TakeOff, false, ref x, 344))
                atelier.TakeOff(this.chosen);
            stage.Write(stage.Fit(name, Style.Status, room), Style.Status, Ink.Dark, Words, 339);
            if (!pieces.Fits(piece))
            {
                stage.Write(stage.Fit(PieceList.ForOthers, Style.Detail, room), Style.Detail, Ink.Warning, Words, 363);
            }
            else if (pieces.Find(piece) is { } known)
            {
                stage.Part(PieceList.MarkOf(known.Having), Words - 1, 344);
                stage.Write(stage.Fit(known.Where, Style.Detail, room - 30), Style.Detail, PieceList.ColourOf(known.Having), Words + 29, 363);
            }

            if (stage.Points(Left, 318, room + Icon + 16, 54) && atelier.Wardrobe?.Find(piece.Kind, piece.Id) is { } garment)
                stage.Tooltip(garments.Describe(atelier.Wardrobe, garment));
        }

        var left = Left;
        if (stage.SmallButton("Pieces", this.channel == null, ref left, Tabs))
            this.channel = null;
        const float Around = 61; // what such a button has next to its words
        var colours = Enumerable.Range(0, channels).Select(i => piece!.Dyes.ElementAtOrDefault(i)).ToList();
        var most = float.MaxValue; // for a name
        if (channels > 0)
        {
            var (widths, free) = (colours.Select(dye => stage.WidthOf(dyes.NameOf(dye), Style.Detail) + Around).ToList(), Right - left);
            if (widths.Sum() > free) // a short name leaves its room to the long one
                most = MathF.Max(free / channels, free - (channels > 1 ? widths.Min() : 0)) - Around;
        }

        foreach (var (i, dye) in colours.Index())
        {
            var name = dyes.NameOf(dye);
            var words = stage.Fit(name, Style.Detail, most);
            if (stage.SmallButton(words, this.channel == i, ref left, Tabs, $"dye {i}", dye == 0 ? Vector4.Zero : dyes.ColourOf(dye)))
                this.channel = i;
            if (words != name && ImGui.IsItemHovered())
                stage.Tooltip(name);
        }

        if (piece is { Kind: PieceKind.Gear } && channels == 0 && atelier.Wardrobe != null)
            stage.Write("Can not be dyed", Style.Detail, Ink.Soft, left + 8, Tabs + 6);
    }
}
