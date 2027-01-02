using System.Linq;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Utility;
using TailorsErrands.Looks;
using TailorsErrands.Pages;
using TailorsErrands.Ways;

namespace TailorsErrands.Gallery;

/// <summary>
/// A look that is open. The character stays at the left, and next to it is the route to its pieces, the pieces themselves, or what the player or the plugin does
/// with the look.
/// </summary>
internal sealed class OneLookPage(Easel easel, Session session, WayBook book, Guidepost guidepost, Doll doll, RunPage runs)
{
    private const float Left = 14, Right = 236, Column = 250, Top = 44;

    private readonly RoutePage route = new(easel, session, book, guidepost, runs);
    private readonly PieceGrid pieces = new(easel, session);
    private readonly WaysPage ways = new(easel, session, book, guidepost);
    private readonly PlatePage plates = new(easel, session);
    private readonly ExportPage export = new(easel, session.Export);

    private (Look? Of, Tab Tab) shown;

    private enum Tab
    {
        Errands,
        Pieces,

        /// <summary>The pieces the player removed.</summary>
        Removed,
    }

    private Palette Ink => easel.Ink;

    /// <summary>What the button for it does.</summary>
    public static string AboutEdit(Look look) => look.Own ? "Goes on with this look in the atelier." : "Opens a copy in the atelier.\nThis look stays as it is.";

    /// <summary>Nothing is open any more, so the next look starts at its beginning.</summary>
    public void Forget() => this.shown = default;

    public void Draw(Look look)
    {
        // What a click changes is drawn in the next frame.
        var (isRun, isPlate, isExport, isWay) = (session.Runs.IsOpen(look), session.Plates.IsOpen(look), session.Export.IsOpen(look), session.Trail.IsOpen(look));
        easel.Box(0, Top, Column, Strip.Top - Top, 0, this.Ink.Pane);
        easel.Down(Column - 1, Top, Strip.Top - Top);
        easel.Across(Column, 90, 1240 - Column);
        if (isRun)
        {
            this.DrawBack("Look", session.Runs.Close, !session.Runs.IsWorking, "The errand goes on. Stop ends it.");
            this.DrawTitle("An errand for you");
            runs.Draw();
        }
        else if (isPlate)
        {
            this.DrawBack("Look", session.Plates.Close, !session.Plates.IsBusy);
            this.DrawTitle("Craft a glamour plate");
            this.plates.Draw(look);
        }
        else if (isExport)
        {
            this.DrawBack("Look", session.Export.Close);
            this.DrawTitle("Export this look");
            this.export.Draw(look);
        }
        else if (isWay)
        {
            this.DrawBack(session.Trail.IsPiece ? "Look" : "Back", session.Trail.Back);
            this.DrawTitle("How to get it", this.ways.CountWords);
            this.ways.Draw();
        }
        else
        {
            this.DrawBack("Looks", session.GoHome);
            this.DrawTabs(look);
            this.DrawTools(look);
        }

        this.DrawLook(look);
    }

    private void DrawBack(string words, System.Action goBack, bool works = true, string tooltip = "")
    {
        if (easel.Button(words, Role.Quiet, 6, 53, height: 26, icon: Sketch.Left, works: works, id: "back", tooltip: works ? string.Empty : tooltip))
            goBack();
    }

    private void DrawTitle(string words, string right = "")
    {
        easel.Write(words, Font.Bold18, this.Ink.Text, Column + 16, 67);
        easel.AtRight(right, Font.Text14, this.Ink.Text4, 1226, 67);
    }

    private void DrawLook(Look look)
    {
        doll.Draw(look, Left, 88, Right - Left, 370);
        var (all, have, _) = session.Pieces.Count(look);
        var knows = session.Pieces.Belongings != null && all > 0;
        var end = knows ? easel.AtRight($"{have}/{all}", Font.Bold16, this.Ink.Accent, Right, 479) - 8 : Right;
        var title = LookWords.TitleOf(look);
        easel.Write(easel.Fit(title, Font.Bold18, end - Left), Font.Bold18, this.Ink.Text, Left, 479);
        easel.Write(easel.Fit(LookWords.AuthorOf(look), Font.Italic14, Right - Left), Font.Italic14, this.Ink.Text3, Left, 499);
        easel.Progress(Left, 514, Right - Left, knows ? (float)have / all : 0);
        if (easel.Points(Left, 466, Right - Left, 54))
            easel.Tooltip(session.Words.About(look));
    }

    private void DrawTools(Look look)
    {
        const float Half = (Right - Left - 6) / 2;
        this.DrawCraft(look, Left, 586, Right - Left, 32);
        if (easel.Button("Edit", Role.Normal, Left, 624, Half, tooltip: AboutEdit(look)))
            session.Edit(look);
        if (look.Own)
        {
            if (easel.Button("Export", Role.Normal, Left + Half + 6, 624, Half, tooltip: "Gives this look to a friend, or to Eorzea Collection."))
                session.Export.Open(look);
        }
        else if (look.Link.Length > 0 && easel.Button("Open the page", Role.Normal, Left + Half + 6, 624, Half))
        {
            Util.OpenLink(look.Link);
        }

        if (easel.Button("Remove look", Role.Quiet, Left, 658, Right - Left, 24, ink: this.Ink.Text3))
            session.Removing = look;
    }

    private void DrawCraft(Look look, float x, float y, float width, float height)
    {
        var (exists, works, explanation) = session.Plates.ButtonFor(look, ImGui.GetIO().KeyCtrl);
        if (exists && easel.Button(PlateDesk.Label, works ? Role.Primary : Role.Normal, x, y, width, height, works: works, tooltip: explanation))
            session.Plates.Open(look);
    }

    private void DrawTabs(Look look)
    {
        // The errands come first, but they are not known without a character.
        if (this.shown.Of != look)
        {
            this.shown = (look, session.Pieces.Belongings == null ? Tab.Pieces : Tab.Errands);
            if (this.shown.Tab == Tab.Errands)
                session.Plan.Report(look);
        }

        var kept = look.Kept().Count();
        var removed = look.Pieces.Count - kept;
        var names = new System.Collections.Generic.List<string> { session.Plan.Count(look) is { } count ? $"Errands ({count})" : "Errands", $"Pieces ({kept})" };
        if (removed > 0 || this.shown.Tab == Tab.Removed)
            names.Add($"Removed ({removed})");
        var tab = this.shown.Tab;
        var (clicked, end) = easel.Segment(names, (int)tab, Column + 14, 52, 30, Font.Bold15, ids: ["errands", "pieces", "removed"]);
        if (clicked is { } next)
        {
            this.shown.Tab = (Tab)next;
            if (this.shown.Tab == Tab.Errands && tab != Tab.Errands)
                session.Plan.Report(look);
        }

        if (tab == Tab.Errands)
        {
            this.route.Draw(look, (x, y) =>
            {
                using var id = ImRaii.PushId("middle");
                var width = easel.WidthOfButton(PlateDesk.Label, Font.Bold15);
                this.DrawCraft(look, x - (width / 2), y, width, 34);
            });
            return;
        }

        this.pieces.Draw(look, tab == Tab.Removed);
        var words = tab == Tab.Removed ? "They wait here, in case you want them back" : this.pieces.Removes ? "Click a piece to remove it from this look" : "Ctrl + click to remove";
        if (easel.WidthOf(words, Font.Text14) < 1226 - end - 10)
            easel.AtRight(words, Font.Text14, this.pieces.Removes && tab == Tab.Pieces ? this.Ink.Bad : this.Ink.Text4, 1226, 67);
    }
}
