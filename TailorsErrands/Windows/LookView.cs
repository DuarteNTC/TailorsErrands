using System.Linq;
using Dalamud.Bindings.ImGui;
using Dalamud.Utility;
using TailorsErrands.Looks;
using TailorsErrands.Pages;

namespace TailorsErrands.Windows;

/// <summary>
/// One look: the player's character in it on a large card, and next to it the pieces, what is left to do for them, how to get one of them, or what the player or the
/// plugin does with the look: run an errand, craft a plate, export it.
/// </summary>
public sealed class LookView(Stage stage, Session session, CharacterBox box, PieceList pieces, PlateView plates, ExportView export, WayView ways, ErrandView errands, RunView runs)
{
    // What is shown of the look that is open. Another one starts with its pieces.
    private (Look? Of, Tab Tab) shown;

    private enum Tab
    {
        Pieces,
        Errands,

        /// <summary>The pieces the player removed.</summary>
        Removed,
    }

    public enum Choice
    {
        Stay,
        Back,
        Edit,
        Remove,
    }

    /// <summary>In place of the search while a look is open.</summary>
    public Choice DrawButtons(Look look)
    {
        const float Middle = 283;
        var x = 241f;
        if (session.Runs.IsOpen(look))
        {
            runs.DrawHeading(x, Middle);
            return Choice.Stay;
        }

        if (session.Plates.IsOpen(look))
        {
            plates.DrawHeading(x, Middle);
            return Choice.Stay;
        }

        if (session.Export.IsOpen(look))
        {
            export.DrawHeading(x, Middle);
            return Choice.Stay;
        }

        if (session.Trail.IsOpen(look))
        {
            ways.DrawHeading(x, Middle);
            return Choice.Stay;
        }

        var choice = stage.Button("‹ Catalog", true, ref x, Middle) ? Choice.Back : Choice.Stay;
        if (look.Link.Length > 0 && stage.Button("Open the page", false, ref x, Middle))
            Util.OpenLink(look.Link);
        if (stage.Button("Edit", false, ref x, Middle))
            choice = Choice.Edit;
        if (ImGui.IsItemHovered())
            stage.Tooltip(look.Own ? "Goes on with this look in the atelier." : "Opens a copy in the atelier.\nThis look stays as it is.");
        if (look.Own && stage.Button("Export", false, ref x, Middle))
            session.Export.Open(look);
        if (stage.Button(look.Own ? "Remove" : "Remove look", false, ref x, Middle) && ImGui.GetIO().KeyCtrl)
            choice = Choice.Remove;
        if (ImGui.IsItemHovered() && !ImGui.GetIO().KeyCtrl)
            stage.Tooltip("Hold Ctrl and click to remove this look.");
        plates.DrawButton(look, Middle);
        if (choice != Choice.Stay)
            this.shown = default;
        return choice;
    }

    /// <returns>Whether the player changed what the look is made of.</returns>
    public bool Draw(Look look)
    {
        box.DrawPicture(look);
        const float Room = CharacterBox.Right - CharacterBox.Left;
        var (title, author) = (LookWords.TitleOf(look), LookWords.AuthorOf(look));
        stage.Write(stage.Fit(title, Style.Title, Room), Style.Title, Ink.Dark, CharacterBox.Left, 844);
        stage.Write(stage.Fit(author, Style.Author, box.DrawCount(look)), Style.Author, Ink.Soft, CharacterBox.Left + 1, 873);
        if (stage.Points(246, 815, 306, 92))
            stage.Tooltip(session.Words.About(look));

        if (session.Runs.IsOpen(look))
        {
            runs.Draw();
            return false;
        }

        if (session.Plates.IsOpen(look))
        {
            plates.Draw(look);
            return false;
        }

        if (session.Export.IsOpen(look))
        {
            export.Draw(look);
            return false;
        }

        if (session.Trail.IsOpen(look))
            return ways.Draw();

        var tab = this.DrawTabs(look);
        if (tab == Tab.Errands)
            return errands.Draw(look);
        var changed = pieces.Draw(look, tab == Tab.Removed, out var asked);
        if (asked != null)
            session.Trail.Open(look, asked);
        return changed;
    }

    /// <returns>The one that is open.</returns>
    private Tab DrawTabs(Look look)
    {
        const float Middle = 338;
        const string Hint = "Ctrl + click to remove";
        var tab = this.shown.Of == look ? this.shown.Tab : Tab.Pieces;
        var kept = look.Kept().Count();
        var removed = look.Pieces.Count - kept;
        var x = 578f;
        if (stage.SmallButton($"Pieces ({kept})", tab == Tab.Pieces, ref x, Middle, "pieces"))
            this.shown = (look, Tab.Pieces);
        if (stage.SmallButton(session.Plan.Count(look) is { } count ? $"Errands ({count})" : "Errands", tab == Tab.Errands, ref x, Middle, "errands"))
        {
            this.shown = (look, Tab.Errands);
            session.Plan.Report(look);
        }

        if ((removed > 0 || tab == Tab.Removed) && stage.SmallButton($"Removed ({removed})", tab == Tab.Removed, ref x, Middle, "removed"))
            this.shown = (look, Tab.Removed);
        var start = 1034 - stage.WidthOf(Hint, Style.Detail);
        if (kept > 0 && tab == Tab.Pieces && start > x + 5)
            stage.Write(Hint, Style.Detail, Ink.Soft, start, Middle + 6);
        return tab;
    }
}
