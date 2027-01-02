using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using TailorsErrands.Errands;
using TailorsErrands.Looks;
using TailorsErrands.Pages;

namespace TailorsErrands.Gallery;

/// <summary>All looks as large pictures. Below them is the thread of the chosen one: its errands, in their order.</summary>
internal sealed class HomePage(Easel easel, Session session, Portraits portraits)
{
    private const float Top = 88, Foot = 668, Left = 14, High = 250, Gap = 12, Below = 23; // the line with the name takes what is below a picture
    private const int Columns = 7;
    private const float Wide = (1240 - (2 * Left) - ((Columns - 1) * Gap)) / Columns;

    private Look? chosen;
    private Show show;
    private string searchedFor = string.Empty;
    private bool removes; // Ctrl is held over the looks, so a click would remove one

    private enum Show
    {
        All,
        Unfinished,
        Ready,
    }

    private Palette Ink => easel.Ink;

    /// <summary>Has the pictures of the first looks made, which happens in the background.</summary>
    public void Prepare(float scale)
    {
        foreach (var look in session.Looks.Take(2 * Columns))
            portraits.Find(look, scale);
    }

    public void Draw()
    {
        var knows = session.Pieces.Belongings != null;
        if (!knows)
            this.show = Show.All;
        var found = session.Words.Find(session.Looks).ToList();
        var shown = this.show == Show.All ? found : found.FindAll(look => session.Pieces.Count(look) is var (all, have, _) && have >= all == (this.show == Show.Ready));
        this.DrawTools(found.Count, shown.Count, knows);
        if (this.chosen == null || !shown.Contains(this.chosen))
            this.chosen = shown.FirstOrDefault();

        var search = session.Words.Search.Trim();
        easel.List("looks", 0, Top, 1240, Foot - Top, (x, y, _) => this.DrawLooks(shown, search, x + Left, y + 2), fromTop: search != this.searchedFor);
        this.searchedFor = search;
        this.DrawFoot(knows);
    }

    /// <summary>The next time it is opened, this is the chosen one.</summary>
    public void Choose(Look? look) => this.chosen = look ?? this.chosen;

    private void DrawTools(int found, int shown, bool knows)
    {
        easel.Field("##search", Sketch.Search, LookWords.Hint(session.Looks.Count), ref session.Words.Search, 100, Left, 52, 400, 28, clears: true);
        var (clicked, end) = easel.Segment([$"All {found}", "Unfinished", "Ready"], (int)this.show, 424, 53, ids: ["all", "unfinished", "ready"], ground: this.Ink.Page, dead: knows ? int.MaxValue : 1);
        if (!knows && easel.Points(470, 53, end - 470, 26))
            easel.Tooltip("Log in to see what you already own.");
        if (clicked is { } next)
            this.show = (Show)next;
        if (this.removes)
            easel.AtRight("Click a look to remove it", Font.Text14, this.Ink.Bad, 1226, 66);
        else if (session.Words.Search.Trim().Length > 0 || this.show != Show.All)
            easel.AtRight(shown == 1 ? "1 look" : $"{shown} looks", Font.Text14, this.Ink.Text4, 1226, 66);
        else
            easel.AtRight("Ctrl + click to remove a look", Font.Text14, this.Ink.Text4, 1226, 66);
    }

    private float DrawLooks(List<Look> looks, string search, float x, float y)
    {
        var io = ImGui.GetIO();
        this.removes = io.KeyCtrl && ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem); // the look under a click is active
        if (this.removes && io.MouseWheel != 0)
            ImGui.SetScrollY(ImGui.GetScrollY() - (io.MouseWheel * 5 * ImGui.GetTextLineHeight())); // ImGui does not do it while Ctrl is held

        var place = 0;
        foreach (var look in looks)
        {
            var at = PlaceOf(place);
            using var id = ImRaii.PushId(place++);
            if (ImGui.IsRectVisible(easel.At(at.X, at.Y), easel.At(at.X + Wide, at.Y + High + Below)))
                this.DrawLook(look, at.X, at.Y);
        }

        if (search.Length > 0 || this.show != Show.All)
        {
            var at = PlaceOf(place % Columns == Columns - 1 ? ++place : place); // it needs the room of two
            easel.Thing(Thing.Raccoon, at.X + 62, at.Y + 76, 84, this.Ink.Window);
            easel.Paragraph(looks.Count > 0 && search.Length > 0 ? $"{looks.Count} of {session.Looks.Count} {(looks.Count == 1 ? "looks has" : "looks have")} it. The search also looks at the names of the pieces."
                : search.Length > 0 ? "No look matches. Search by name, author or piece."
                : looks.Count > 0 ? string.Empty
                : this.show == Show.Ready ? "You do not have every piece of a look yet." : "You have every piece of all your looks.", Font.Text14, this.Ink.Text3, at.X + 20, at.Y + 128, at.X + 230);
        }
        else
        {
            var at = PlaceOf(place);
            this.DrawNew(at.X, at.Y);
        }

        return y + ((place / Columns) * (High + Below + Gap)) + High + Below + Gap;

        Vector2 PlaceOf(int number) => new(x + (number % Columns * (Wide + Gap)), y + (number / Columns * (High + Below + Gap)));
    }

    private void DrawLook(Look look, float x, float y)
    {
        var isChosen = look == this.chosen;
        var (all, have, _) = session.Pieces.Count(look);
        var (clicked, hovered, _) = easel.Area("look", x, y, Wide, High + Below);
        if (portraits.Find(look, easel.Scale) is { } portrait)
            easel.Picture(portrait.Tile, x, y, Wide, High, 4);
        else
            this.DrawIcons(look, x, y);
        var knows = session.Pieces.Belongings != null && all > 0;
        if (knows)
        {
            easel.Box(x, y + High - 4, Wide, 4, 4, new Vector4(0, 0, 0, 0.45f), ImDrawFlags.RoundCornersBottom);
            if (have > 0)
                easel.Box(x, y + High - 4, Wide * have / all, 4, 4, this.Ink.Accent, have == all ? ImDrawFlags.RoundCornersBottom : ImDrawFlags.RoundCornersBottomLeft);
        }

        if (this.removes)
        {
            easel.Box(x + Wide - 36, y + 8, 28, 28, 4, this.Ink.Window with { W = 0.85f });
            easel.Box(x + Wide - 36, y + 8, 28, 28, 4, this.Ink.Bad with { W = hovered ? 0.34f : 0.17f });
            easel.Icon(Sketch.Cross, x + Wide - 22, y + 22, 15, this.Ink.Bad);
        }

        if (this.removes && hovered)
            easel.Frame(x - 2, y - 2, Wide + 4, High + 4, 6, this.Ink.Bad, 2);
        else if (isChosen)
            easel.Frame(x - 2, y - 2, Wide + 4, High + 4, 6, this.Ink.Accent, 2);
        else if (hovered)
            easel.Frame(x - 1, y - 1, Wide + 2, High + 2, 5, this.Ink.Text3, 1.5f);
        var right = x + Wide;
        if (knows)
            right = easel.AtRight($"{have}/{all}", Font.Text14, isChosen ? this.Ink.Accent : this.Ink.Text4, right, y + High + 14) - 6;
        var title = LookWords.TitleOf(look);
        easel.Write(easel.Fit(title, isChosen ? Font.Bold14 : Font.Text14, right - x), isChosen ? Font.Bold14 : Font.Text14, isChosen ? this.Ink.Text : this.Ink.Text2, x, y + High + 14);
        if (hovered)
            easel.Tooltip($"{session.Words.About(look)}{(this.removes ? "\nClick to remove it" : isChosen ? "\nClick to open it" : string.Empty)}");
        if (!clicked)
            return;
        if (this.removes)
            session.Removing = look;
        else if (isChosen)
            session.Open = look;
        else
            this.chosen = look;
    }

    // Until the look was opened once there is no picture of it, so this shows what it is made of.
    private void DrawIcons(Look look, float x, float y)
    {
        const int InRow = 3, Most = 12;
        const float Side = 40, Air = 8;
        easel.Box(x, y, Wide, High, 4, this.Ink.Pane);
        var icons = look.Kept().Select(piece => session.Pieces.Shown(piece).Icon).Where(icon => icon != 0).Take(Most).ToList();
        var rows = (icons.Count + InRow - 1) / InRow;
        for (var i = 0; i < icons.Count; i++)
        {
            var many = Math.Min(InRow, icons.Count - (i / InRow * InRow));
            easel.Item(icons[i], x + ((Wide + Air - (many * (Side + Air))) / 2) + (i % InRow * (Side + Air)), y + ((High + Air - (rows * (Side + Air))) / 2) + (i / InRow * (Side + Air)), Side);
        }
    }

    private void DrawNew(float x, float y)
    {
        var (clicked, hovered, _) = easel.Area("new", x, y, Wide, High);
        if (hovered)
            easel.Box(x, y, Wide, High, 4, this.Ink.Pane);
        easel.Dashed(x, y, Wide, High, 4, hovered ? this.Ink.Accent : this.Ink.Edge);
        easel.Thing(Thing.Spool, x + (Wide / 2), y + 112, 92, hovered ? this.Ink.Pane : this.Ink.Window);
        easel.Centred("Make my own", Font.Bold15, this.Ink.Text2, x + (Wide / 2), y + 174);
        easel.Centred("or paste a link", Font.Text14, this.Ink.Text4, x + (Wide / 2), y + High + 14);
        if (!clicked)
            return;
        session.Atelier.Begin();
        session.GoToAtelier();
    }

    private void DrawFoot(bool knows)
    {
        const float Words = 200, Start = Left + Words + 29;
        easel.Box(0, Foot, 1240, 92, 6, this.Ink.Bar, ImDrawFlags.RoundCornersBottom);
        easel.Across(0, Foot, 1240);
        if (this.chosen is not { } look)
            return;
        var count = session.Plan.Count(look);
        var gil = session.Plan.Gil;
        easel.Line(LookWords.TitleOf(look), Font.Bold18, this.Ink.Text, Left, 695, Left + Words);
        easel.Line(LookWords.AuthorOf(look), Font.Italic14, this.Ink.Text3, Left, 716, Left + Words);
        easel.Line(!knows ? "Log in to see its errands" : count == null ? session.Plan.Trouble : count == 0 ? "Nothing is left to get"
            : $"{count} {(count == 1 ? "errand" : "errands")}{(gil > 0 ? $", {gil:N0} gil in all" : string.Empty)}", Font.Text14, this.Ink.Text3, Left, 735, Left + Words);
        easel.Down(Left + Words + 14, 686, 56, this.Ink.Edge);

        const string Open = "Open the look", Edit = "Edit";
        var right = 1226 - easel.WidthOfButton(Open);
        if (easel.Button(Open, Role.Primary, right, 697, height: 34))
            session.Open = look;
        right -= easel.WidthOfButton(Edit) + 6;
        if (easel.Button(Edit, Role.Normal, right, 697, height: 34, tooltip: OneLookPage.AboutEdit(look)))
            session.Edit(look);

        var errands = session.Plan.Errands.Where(errand => errand.Turn <= Turn.Later).ToList();
        if (count > 0 && errands.Count > 0)
        {
            this.DrawThread(look, errands, Start, right - 14);
            return;
        }

        var x = Start;
        foreach (var piece in look.Kept())
        {
            if (x + 36 > right - 14)
                break;
            easel.Item(session.Pieces.Shown(piece).Icon, x, 696, 36);
            x += 42;
        }
    }

    private void DrawThread(Look look, List<Errand> errands, float left, float end)
    {
        const float First = 24, Most = 190, Least = 104;
        var room = end - left;
        var many = Math.Min(errands.Count, (int)(room / Least));
        if (many < errands.Count)
            room -= 64; // for the words about the rest
        var step = MathF.Min(Most, room / many);
        var at = Enumerable.Range(0, many).Select(i => new Vector2(First + (i * step), i % 2 == 0 ? 32 : 24)).ToList();
        var curves = new List<Curve> { new(new(0, 40), new(10, 40), new(12, at[0].Y), at[0]) };
        for (var i = 1; i < many; i++)
            curves.Add(new Curve(at[i - 1], new(at[i - 1].X + (0.45f * step), at[i - 1].Y), new(at[i - 1].X + (0.55f * step), at[i].Y), at[i]));
        if (many < errands.Count)
            curves.Add(new Curve(at[^1], at[^1] + new Vector2(0.45f * step, 0), new(at[^1].X + (0.55f * step), 32), new(at[^1].X + step - 8, 32)));
        var long_ = at[^1].X;
        easel.Shaded(() => easel.Thread(curves, new Vector2(left, 674), 6, Vector4.One), place => this.Ink.Thread((place.X - left) / MathF.Max(1, long_)));

        foreach (var (i, errand) in errands.Take(many).Index())
        {
            using var id = ImRaii.PushId(i);
            var (x, y, later) = (left + at[i].X, 674 + at[i].Y, errand.Turn == Turn.Later);
            easel.Circle(x, y, 17, this.Ink.Bar);
            easel.Circle(x, y, 13, later ? this.Ink.Field : this.Ink.Thread((float)i / Math.Max(1, many - 1)));
            easel.Centred($"{i + 1}", Font.Bold15, later ? this.Ink.Bad : this.Ink.Bar, x, y);
            easel.Box(x + 15, y - 20, 40, 40, 5, this.Ink.Bar);
            var (name, icon) = errand.Gains.Count > 0 ? session.Plan.Shown(errand.Gains[0]) : (errand.Title, 0u);
            easel.Item(icon, x + 19, y - 16, 32);
            easel.Write(easel.Fit(ShortName(errand), Font.Text13, step - 10), Font.Text13, this.Ink.Text3, x - 14, 740);
            var (clicked, hovered, _) = easel.Area("stop", x - 17, 676, step - 4, 74);
            if (hovered)
                easel.Tooltip($"{errand.Title}\n{name}{(errand.Gains.Count > 1 ? $" and {errand.Gains.Count - 1} more" : string.Empty)}{(errand.Place == null ? string.Empty : $"\n{ErrandPlan.PlaceOf(errand)}")}");
            if (clicked)
                session.Open = look;
        }

        if (many < errands.Count)
            easel.Write($"and {errands.Count - many} more", Font.Text13, this.Ink.Text3, left + (many * step) + 20, 706);
    }

    /// <summary>Where an errand leads, in as few words as possible.</summary>
    internal static string ShortName(Errand errand) => errand switch
    {
        { Way.IsMarket: true } => "Market board",
        { Kind: ErrandKind.Fetch } => "Your retainer",
        { Kind: ErrandKind.Swap } => "You have one like it",
        { Place.Person: { Length: > 0 } person } when errand.Way?.Kind != Ways.WayKind.Quest => person,
        _ => errand.Title.StartsWith("Quest: ", StringComparison.Ordinal) ? errand.Title["Quest: ".Length..] : errand.Title,
    };
}
