using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Lumina.Excel.Sheets;
using TailorsErrands.Looks;
using TailorsErrands.Owned;
using TailorsErrands.Pages;

namespace TailorsErrands.Gallery;

/// <summary>The atelier: the character with a place for each piece at its sides, and next to it everything in the game that can be worn there, or the dyes for it.</summary>
internal sealed class AtelierPage(Easel easel, Session session, Doll doll)
{
    private const float Top = 44, Bottom = 760, Column = 400, Left = 416, Right = 1224;
    private const float Cell = 44, Step = 55, First = 127, Dot = 5.5f; // the places around the character, and the dots for their dyes

    private static readonly string[] Groups = ["Tank", "Healer", "Melee", "Ranged", "Caster", "Crafter", "Gatherer"];
    private static readonly string[] Shades = ["White to black", "Red and pink", "Orange and brown", "Yellow", "Green", "Blue", "Purple", "Special"];

    private readonly AtelierDesk desk = session.Atelier;
    private readonly Atelier atelier = session.Atelier.Atelier;
    private readonly GarmentSearch search = session.Atelier.Search;
    private readonly PieceFacts pieces = session.Pieces;

    private Palette Ink => easel.Ink;

    public void Draw()
    {
        this.desk.OpenWardrobe();
        easel.Box(0, Top, Column, Bottom - Top, 6, this.Ink.Pane, ImDrawFlags.RoundCornersBottomLeft);
        easel.Down(Column - 1, Top, Bottom - Top);
        this.DrawTools();
        doll.Draw(this.atelier.Look, 89, 94, 222, 440, true, 21 / 264f);
        foreach (var (i, spot) in AtelierDesk.AtLeft.Index())
            this.DrawPlace(spot, 37, First + (i * Step), 25.5f);
        foreach (var (i, spot) in AtelierDesk.AtRight.Index())
            this.DrawPlace(spot, 319, First + (i * Step), 374.5f);
        this.DrawWords();

        this.DrawChosen();
        easel.Across(Column, 118, 1240 - Column);
        if (this.atelier.Wardrobe is not { } wardrobe)
        {
            if (!this.desk.Failed)
                easel.Spinner(820, 380, 40);
            easel.Centred(this.desk.Failed ? "Could not read the pieces of the game." : "Opening the wardrobe...", Font.Text16, this.Ink.Text2, 820, 428);
            return;
        }

        var worn = this.atelier.At(this.desk.Chosen);
        if (this.desk.Channel is { } channel && worn != null)
        {
            if (this.DrawDyes(worn.Dyes.ElementAtOrDefault(channel)) is { } dye)
                this.atelier.Dye(this.desk.Chosen, channel, dye);
        }
        else if (this.DrawGarments(wardrobe, worn) is { } garment)
        {
            this.atelier.Wear(this.desk.Chosen, garment);
        }
    }

    public static Sketch SketchOf(Spot spot) => spot switch
    {
        Spot.MainHand => Sketch.PlaceMainHand,
        Spot.OffHand => Sketch.PlaceOffHand,
        Spot.Head => Sketch.PlaceHead,
        Spot.Body => Sketch.Shirt,
        Spot.Hands => Sketch.PlaceHands,
        Spot.Legs => Sketch.PlaceLegs,
        Spot.Feet => Sketch.PlaceFeet,
        Spot.Ears => Sketch.PlaceEars,
        Spot.Neck => Sketch.PlaceNeck,
        Spot.Wrists => Sketch.PlaceWrists,
        Spot.Facewear => Sketch.PlaceFace,
        Spot.FashionAccessory => Sketch.PlaceParasol,
        _ => Sketch.PlaceRing,
    };

    // ---- At the left

    private void DrawTools()
    {
        const float End = 386;
        if (easel.Button("Looks", Role.Quiet, 6, 54, icon: Sketch.Left, id: "back"))
            session.GoHome();
        var isEmpty = this.desk.IsEmpty;
        var right = End;
        if (!isEmpty || this.atelier.CanUndo)
        {
            right -= easel.WidthOfButton("Undo");
            if (easel.Button("Undo", Role.Normal, right, 54, works: this.atelier.CanUndo))
                this.atelier.Undo();
            right -= 6;
        }

        const string StartWithWorn = "Start with what I wear", Begin = "New look";
        if (isEmpty)
        {
            var known = this.desk.CanStartWithWorn;
            if (easel.Button(StartWithWorn, Role.Normal, right - easel.WidthOfButton(StartWithWorn), 54, works: known,
                tooltip: known ? "Puts on everything your character wears right now, with its dyes." : "Log in to start with what your character wears."))
                this.desk.StartWithWorn();
            return;
        }

        if (easel.Button(Begin, Role.Normal, right - easel.WidthOfButton(Begin), 54))
        {
            this.desk.Begin();
            return;
        }

        const float Half = (End - 14 - 8) / 2;
        var ownWork = this.desk.IsOwnWork;
        if (easel.Button("Export", Role.Normal, 14, 712, Half, 34, works: ownWork, tooltip: ownWork ? "Gives this look to a friend, or to Eorzea Collection." : "This is still the look of somebody else.\nMake it your own first."))
            session.LeaveAtelier(true);
        if (easel.Button("Done", Role.Primary, 14 + Half + 8, 712, Half, 34, tooltip: ownWork ? "Shows this look with everything you need for it.\nIt is in your gallery already." : "Back to the look. You did not change anything."))
            session.LeaveAtelier();
    }

    private void DrawPlace(Spot spot, float x, float y, float dots)
    {
        var channels = this.desk.ChannelsAt(spot);
        var piece = this.atelier.At(spot);
        var (clicked, hovered, _) = easel.Area($"{spot}", x, y, Cell, Cell);
        var isChosen = spot == this.desk.Chosen;
        if (piece == null)
        {
            easel.Box(x, y, Cell, Cell, 5, hovered ? this.Ink.Lit : this.Ink.Field);
            easel.Icon(SketchOf(spot), x + (Cell / 2), y + (Cell / 2), 24, hovered || isChosen ? this.Ink.Text2 : this.Ink.Text4, 1.8f);
        }
        else
        {
            easel.Item(this.pieces.Shown(piece).Icon, x, y, Cell);
        }

        if (isChosen)
            easel.Frame(x - 2, y - 2, Cell + 4, Cell + 4, 7, this.Ink.Accent, 2);
        else if (hovered)
            easel.Frame(x - 1, y - 1, Cell + 2, Cell + 2, 6, this.Ink.Text3, 1);
        if (hovered)
            easel.Tooltip(this.desk.DescriptionOf(spot));
        for (var i = 0; i < channels; i++)
        {
            var middle = y + (Cell / 2) + ((i - ((channels - 1) / 2f)) * 16);
            var dye = piece!.Dyes.ElementAtOrDefault(i);
            var dot = easel.Area($"{spot} dye {i}", dots - 9, middle - 8, 18, 16);
            if (dye != 0)
                easel.Circle(dots, middle, Dot, this.desk.Dyes.ColourOf(dye));
            easel.Ring(dots, middle, Dot + (dot.Hovered ? 1.5f : 0), dot.Hovered ? this.Ink.Text : dye != 0 ? this.Ink.Edge : this.Ink.Text4, 1.5f);
            if (dot.Hovered)
                easel.Tooltip($"{this.desk.Dyes.NameOf(dye)}\nClick for another dye");
            if (dot.Clicked)
                this.desk.Choose(spot, i);
        }

        if (clicked && ImGui.GetIO().KeyCtrl)
            this.atelier.TakeOff(spot);
        else if (clicked)
            this.desk.Choose(spot);
    }

    // The name of the look, and who can wear it.
    private void DrawWords()
    {
        const float X = 14, End = 386;
        var title = this.atelier.Look.Title;
        if (easel.Field("##title", Sketch.Edit, "Name your look", ref title, 80, X, 546, End - X, 36, Font.Bold16))
            this.desk.Rename(title);
        if (ImGui.IsItemDeactivatedAfterEdit())
            this.desk.Save();

        var (all, have, _) = this.pieces.Count(this.atelier.Look);
        var knows = this.pieces.Belongings != null && all > 0;
        var right = knows ? easel.AtRight($"{have}/{all}", Font.Bold16, this.Ink.Accent, End, 601) - 12 : End;
        easel.Progress(X, 620, End - X, knows ? (float)have / all : 0);
        if (this.desk.IsEmpty)
            easel.Paragraph("Everything you put on is saved by itself. Your look is in the gallery right away.", Font.Text14, this.Ink.Text3, X, 702, End);
        if (this.desk.Who is not var (who, nobody))
        {
            easel.Write("Choose a place, then a piece", Font.Italic15, this.Ink.Text3, X, 601);
            return;
        }

        if (this.desk.Atelier.Wardrobe?.Jobs.FirstOrDefault(job => job.Name == who) is { Id: not 0 } only)
            who = NameOf(only.Id); // there is room for the whole name of a single job
        easel.Write(easel.Fit(who, Font.Italic15, right - X), Font.Italic15, nobody ? this.Ink.Bad : this.Ink.Text3, X, 601);
        if (easel.Points(X, 590, right - X, 22))
            easel.Tooltip($"{who}\nAs a glamour, clothes and accessories fit every job and level.\nOnly weapons and tools belong to a job.");
    }

    // ---- At the right

    // What is in the chosen place, and what can be changed about it.
    private void DrawChosen()
    {
        const float Icon = 50, Words = Left + Icon + 10, Y = 67, Around = 42; // what the button for a dye has next to its name
        var (spot, piece) = (this.desk.Chosen, this.atelier.At(this.desk.Chosen));
        var channels = this.desk.ChannelsAt(spot);
        var x = Right;

        // From right to left, because the name of the piece gets what is left. A short name of a dye leaves its room to the long one.
        var dyes = Enumerable.Range(0, channels).Select(i => piece!.Dyes.ElementAtOrDefault(i)).ToList();
        var widths = dyes.Select(dye => easel.WidthOf(this.desk.Dyes.NameOf(dye), Font.Bold14) + Around).ToList();
        const float Most = 320;
        if (widths.Sum() > Most)
            widths = [.. widths.Select(width => MathF.Min(width, MathF.Max(Most / channels, Most - widths.Min())))];
        for (var i = channels - 1; i >= 0; i--)
        {
            x -= widths[i];
            this.DrawDyeButton(i, dyes[i], x, Y, widths[i]);
            x -= 10;
        }

        if (piece is { Kind: PieceKind.Gear } && channels == 0 && this.atelier.Wardrobe != null)
            x = easel.AtRight("Can not be dyed", Font.Text14, this.Ink.Text4, x, Y + 14) - 12;
        x -= easel.WidthOfButton("Pieces");
        if (easel.Button("Pieces", this.desk.Channel == null ? Role.Primary : Role.Normal, x, Y))
            this.desk.Choose(spot);
        x -= 22;
        if (piece == null)
        {
            easel.Box(Left, 56, Icon, Icon, 6, this.Ink.Field);
            easel.Icon(SketchOf(spot), Left + (Icon / 2), 56 + (Icon / 2), 28, this.Ink.Text4, 1.8f);
            easel.Write(Spots.NameOf(spot), Font.Bold18, this.Ink.Text, Words, 70);
            easel.Write("Nothing here yet", Font.Text14, this.Ink.Text3, Words, 93);
            return;
        }

        x -= easel.WidthOfButton("Take off");
        if (easel.Button("Take off", Role.Normal, x, Y))
            this.atelier.TakeOff(spot);
        x -= 12;
        var (name, icon) = this.pieces.Shown(piece);
        easel.Item(icon, Left, 56, Icon);
        easel.Write(easel.Fit(name, Font.Bold18, x - Words), Font.Bold18, this.Ink.Text, Words, 70);
        if (!this.pieces.Fits(piece))
            easel.Write(easel.Fit(PieceFacts.ForOthers, Font.Text14, x - Words), Font.Text14, this.Ink.Bad, Words, 93);
        else if (this.pieces.Belongings != null)
            easel.Said(this.pieces.StateOf(piece.Kind, piece.Id, 0), Words, 83, x);
        if (easel.Points(Left, 54, x - Left, 54) && this.atelier.Wardrobe?.Find(piece.Kind, piece.Id) is { } garment)
            easel.Tooltip(string.Join("\n", this.search.Describe(this.atelier.Wardrobe, garment)));
    }

    private void DrawDyeButton(int channel, uint dye, float x, float y, float width)
    {
        var isOn = this.desk.Channel == channel;
        var (clicked, hovered, _) = easel.Area($"dye {channel}", x, y, width, 28);
        easel.Box(x, y, width, 28, 4, isOn ? this.Ink.Accent : hovered ? this.Ink.Lit : this.Ink.Field);
        if (dye != 0)
            easel.Box(x + 11, y + 8, 12, 12, 3, this.desk.Dyes.ColourOf(dye));
        easel.Frame(x + 10, y + 7, 14, 14, 4, isOn ? this.Ink.OnAccent : this.Ink.Text4);
        var name = this.desk.Dyes.NameOf(dye);
        var words = easel.Fit(name, Font.Bold14, width - Around());
        easel.Write(words, Font.Bold14, isOn ? this.Ink.OnAccent : this.Ink.Text, x + 31, y + 14);
        if (words != name && hovered)
            easel.Tooltip(name);
        if (clicked)
            this.desk.Choose(this.desk.Chosen, channel);

        static float Around() => 41;
    }

    private Garment? DrawGarments(Wardrobe wardrobe, LookPiece? worn)
    {
        var slot = Spots.SlotOf(this.desk.Chosen);
        this.DrawFilters(wardrobe, slot);
        var clicked = this.DrawGrid(wardrobe, worn, this.search.Run(wardrobe, slot));

        const float Line = 738;
        const string InDresser = "In the glamour dresser", Elsewhere = "You have it elsewhere";
        easel.Across(Column, 716, 1240 - Column);
        easel.Write(this.search.CountWords, Font.Bold15, this.Ink.Text2, Left, Line);
        var start = Left + easel.WidthOf(this.search.CountWords, Font.Bold15) + 12;
        var end = Right;
        if (this.pieces.Belongings != null)
        {
            end = easel.AtRight(Elsewhere, Font.Text14, this.Ink.Text3, Right, Line) - 11;
            easel.Circle(end, Line, 5, this.Ink.Warning);
            end = easel.AtRight(InDresser, Font.Text14, this.Ink.Text3, end - 17, Line) - 11;
            easel.Circle(end, Line, 5, this.Ink.Good);
            end -= 20;
        }

        easel.Line(this.search.HiddenWords, Font.Text14, this.Ink.Text4, start, Line, end);
        return clicked;
    }

    private void DrawFilters(Wardrobe wardrobe, Slot slot)
    {
        const float Y = 130, Height = 32, Gap = 7;
        const string Popup = "jobs";
        var x = Right;
        if (slot < Slot.Ears && Filter("Dyeable", this.search.Dyeable))
            this.search.Dyeable = !this.search.Dyeable;
        if (this.search.KnowsMine && Filter("Only mine", this.search.Mine))
            this.search.Mine = !this.search.Mine;
        if (Filter(this.search.OrderName, false, "sorting", "What comes first. Click for another order."))
            this.search.NextOrder(slot);
        if (!GarmentSearch.IsPlain(slot))
        {
            var name = this.search.Job == 0 ? "Any job" : NameOf(this.search.Job);
            if (Filter(name, this.search.Job != 0, "job", "Shows only the gear of one job.\nAs a glamour, every job can use it, except for weapons and tools."))
                ImGui.OpenPopup(Popup);
            easel.Pop(Popup, 724, Y + Height + 6, 500, 0, this.Ink.Bar, () => this.DrawJobs(wardrobe, 740, Y + Height + 20));
        }

        easel.Field("##garment", Sketch.Search, GarmentSearch.IsPlain(slot) ? "Search by name" : "Search every piece in the game", ref this.search.Text, 60, Left, Y, x - Left, Height,
            flags: ImGuiInputTextFlags.AutoSelectAll, clears: true);

        bool Filter(string words, bool isOn, string? id = null, string tooltip = "")
        {
            x -= easel.WidthOfButton(words);
            var clicked = easel.Button(words, isOn ? Role.Primary : Role.Normal, x, Y, height: Height, id: id, tooltip: tooltip);
            x -= Gap;
            return clicked;
        }
    }

    private static string NameOf(uint job)
    {
        var name = Plugin.DataManager.GetExcelSheet<ClassJob>().GetRow(job).Name.ToString();
        return string.Join(' ', name.Split(' ').Select(word => word.Length > 2 ? char.ToUpperInvariant(word[0]) + word[1..] : word)); // the sheet has them in small letters
    }

    private float DrawJobs(Wardrobe wardrobe, float left, float y)
    {
        const float Width = 44, Height = 28, Gap = 6, Words = 72;
        const string Any = "Any job";
        uint? chosen = null;
        if (easel.Button(Any, this.search.Job == 0 ? Role.Primary : Role.Normal, left, y))
            chosen = 0;
        easel.Line("As a glamour, every job can use it, except for weapons and tools.", Font.Text13, this.Ink.Text3, left + easel.WidthOfButton(Any) + 12, y + 14, 1208);
        y += Height + 11;
        foreach (var (row, group) in wardrobe.Jobs.GroupBy(job => job.Group).Index())
        {
            easel.Write(row < Groups.Length ? Groups[row] : string.Empty, Font.Text14, this.Ink.Text3, left, y + (Height / 2));
            var x = left + Words;
            foreach (var (id, name, _) in group)
            {
                if (x + Width > 1212)
                {
                    x = left + Words;
                    y += Height + Gap;
                }

                if (easel.Button(name, this.search.Job == id ? Role.Primary : Role.Normal, x, y, Width, Height, tooltip: NameOf(id)))
                    chosen = id;
                x += Width + Gap;
            }

            y += Height + 7;
        }

        if (chosen is { } next)
        {
            this.search.Job = next;
            ImGui.CloseCurrentPopup();
        }

        return y + 7;
    }

    private Garment? DrawGrid(Wardrobe wardrobe, LookPiece? worn, bool fromTop)
    {
        const int Columns = 9;
        const float Side = 80, Across = 91, Down = 89, Top = 170, Height = 546;
        Garment? clicked = null;
        easel.List("garments", Column, Top, 1240 - Column, Height, (left, top, _) =>
        {
            var found = this.search.Found;
            if (found.Count == 0)
            {
                var words = this.search.Text.Trim();
                easel.Thing(Thing.Hanger, left + 420, top + 170, 92, this.Ink.Window);
                easel.Centred(words.Length > 0 ? easel.Fit($"Nothing matches \"{words}\".", Font.Bold18, 700) : "Nothing here.", Font.Bold18, this.Ink.Text, left + 420, top + 244);
                if (this.search.IsFiltered)
                    easel.Centred("One of the filters may hide it.", Font.Text15, this.Ink.Text3, left + 420, top + 270);
                return top + 290;
            }

            // Only what can be seen, because there are thousands.
            var first = Math.Max(0, (int)((Top - top) / Down)) * Columns;
            var last = Math.Min(found.Count, first + (((int)(Height / Down) + 2) * Columns));
            for (var i = first; i < last; i++)
            {
                var garment = found[i];
                float x = left + 16 + (i % Columns * Across), y = top + 7 + (i / Columns * Down);
                var (here, hovered, _) = easel.Area($"{garment.Kind} {garment.Id}", x, y, Side, Side);
                easel.Item(garment.Icon, x, y, Side);
                if (worn?.Kind == garment.Kind && worn.Id == garment.Id)
                    easel.Frame(x - 3, y - 3, Side + 6, Side + 6, 11, this.Ink.Accent, 3);
                else if (hovered)
                    easel.Frame(x - 2, y - 2, Side + 4, Side + 4, 10, this.Ink.Text, 2);
                if (this.pieces.Find(garment.Kind, garment.Id) is { Having: > Having.Missing and var having })
                {
                    easel.Circle(x + Side - 9.5f, y + 9.5f, 7.5f, this.Ink.Page);
                    easel.Circle(x + Side - 9.5f, y + 9.5f, 5.5f, having == Having.Ready ? this.Ink.Good : this.Ink.Warning);
                }

                if (hovered)
                    easel.Tooltip(string.Join("\n", this.search.Describe(wardrobe, garment)));
                if (here)
                    clicked = garment;
            }

            return top + 7 + ((found.Count + Columns - 1) / Columns * Down) + 2;
        }, fromTop: fromTop);
        return clicked;
    }

    private uint? DrawDyes(uint current)
    {
        const int Columns = 21;
        const float Side = 27, Step = 33, Swatches = Left + 120;
        uint? clicked = null;
        if (easel.Button("No dye", current == 0 ? Role.Primary : Role.Normal, Right - easel.WidthOfButton("No dye"), 140, height: 32))
            clicked = 0;
        Dye? pointed = null;
        var y = 214f;
        foreach (var (row, shade) in this.desk.Dyes.Shades.Index())
        {
            if (row < Shades.Length)
                easel.Write(Shades[row], Font.Text14, this.Ink.Text3, Left, y + 12);
            foreach (var (i, dye) in shade.Index())
            {
                float x = Swatches + (i % Columns * Step), top = y + (i / Columns * Step);
                var (here, hovered, _) = easel.Area($"dye {dye.Id}", x - 3, top - 3, Step, Step);
                easel.Box(x, top, Side, Side, 6, dye.Colour);
                if (dye.Metallic)
                    easel.Gloss(x, top, Side);
                easel.Frame(x, top, Side, Side, 6, this.Ink.Edge);
                if (dye.Id == current)
                    easel.Frame(x - 4, top - 4, Side + 8, Side + 8, 9, this.Ink.Accent, 2);
                else if (hovered)
                    easel.Frame(x - 3, top - 3, Side + 6, Side + 6, 8, this.Ink.Text, 1.5f);
                if (hovered)
                    pointed = dye;
                if (here)
                    clicked = dye.Id;
            }

            y += ((shade.Count - 1) / Columns * Step) + Side + 20;
        }

        // The one under the mouse, or the one that is on the piece.
        var shown = pointed ?? (current == 0 ? null : this.desk.Dyes.Find(current));
        easel.Patch(Left, 133, 46, 8, shown?.Colour);
        if (shown?.Metallic == true)
            easel.Gloss(Left, 133, 46);
        var end = Right - easel.WidthOfButton("No dye") - 12;
        easel.Line(shown?.Name ?? "Undyed", Font.Bold18, this.Ink.Text, Left + 58, 146, end);
        easel.Line(shown?.Items ?? "Choose a colour", Font.Text14, this.Ink.Text3, Left + 58, 168, end);
        easel.Across(Left, 191, Right - Left);
        easel.Across(Column, 716, 1240 - Column);
        easel.Write("The character wears a dye as soon as you click it.", Font.Text14, this.Ink.Text3, Left, 738);
        return clicked;
    }
}
