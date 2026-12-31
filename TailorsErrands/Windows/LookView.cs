using System.Linq;
using Dalamud.Bindings.ImGui;
using Dalamud.Utility;
using TailorsErrands.Looks;

namespace TailorsErrands.Windows;

/// <summary>One look: the player's character in it on a large card, and next to it the pieces, how to get one of them, or what the player does with the look: craft a plate, export it.</summary>
public sealed class LookView(Stage stage, PieceList pieces, CharacterBox box, PlateView plates, ExportView export, WayView ways)
{
    private Look? removedOf; // the look whose removed pieces are shown, null while it is those the look is made of

    public enum Choice
    {
        Stay,
        Back,
        Edit,
        Remove,
    }

    public static string TitleOf(Look look) => look.Title.Length > 0 ? look.Title : $"Look of {look.Added.ToLocalTime():g}";

    public static string AuthorOf(Look look) => look.Own ? "Made by you" : look.Author.Length > 0 ? look.Author : look.Link.Length > 0 ? "Unknown author" : "From a friend";

    /// <summary>In place of the search while a look is open.</summary>
    public Choice DrawButtons(Look look)
    {
        const float Middle = 283;
        var x = 241f;
        if (plates.IsOpen(look))
        {
            plates.DrawHeading(x, Middle);
            return Choice.Stay;
        }

        if (export.IsOpen(look))
        {
            export.DrawHeading(x, Middle);
            return Choice.Stay;
        }

        if (ways.IsOpen(look))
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
            export.Open(look);
        if (stage.Button(look.Own ? "Remove" : "Remove look", false, ref x, Middle) && ImGui.GetIO().KeyCtrl)
            choice = Choice.Remove;
        if (ImGui.IsItemHovered() && !ImGui.GetIO().KeyCtrl)
            stage.Tooltip("Hold Ctrl and click to remove this look.");
        plates.DrawButton(look, Middle);
        if (choice != Choice.Stay)
            this.removedOf = null;
        return choice;
    }

    /// <returns>Whether the player changed what the look is made of.</returns>
    public bool Draw(Look look)
    {
        box.DrawPicture(look);
        const float Room = CharacterBox.Right - CharacterBox.Left;
        var (title, author) = (TitleOf(look), AuthorOf(look));
        stage.Write(stage.Fit(title, Style.Title, Room), Style.Title, Ink.Dark, CharacterBox.Left, 844);
        stage.Write(stage.Fit(author, Style.Author, box.DrawCount(look)), Style.Author, Ink.Soft, CharacterBox.Left + 1, 873);
        if (stage.Points(246, 815, 306, 92))
        {
            var (all, have, ready) = pieces.Count(look);
            var owned = pieces.Belongings == null ? "" : have == all ? "\nYou have every piece." : $"\nYou have {have} of {all} pieces.";
            var by = look.Author.Length == 0 ? author : look.Own ? $"{author}, after a look by {look.Author}" : $"by {author}";
            stage.Tooltip($"{title}\n{by}{owned}{(ready > 0 ? $"\n{ready} can go on a glamour plate right away." : "")}");
        }

        if (plates.IsOpen(look))
        {
            plates.Draw(look);
            return false;
        }

        if (export.IsOpen(look))
        {
            export.Draw(look);
            return false;
        }

        if (ways.IsOpen(look))
            return ways.Draw();

        this.DrawTabs(look);
        var changed = pieces.Draw(look, this.removedOf == look, out var asked);
        if (asked != null)
            ways.Open(look, asked);
        return changed;
    }

    private void DrawTabs(Look look)
    {
        const float Middle = 338;
        const string Hint = "Ctrl + click to remove";
        var kept = look.Kept().Count();
        var x = 578f;
        if (stage.SmallButton($"Pieces ({kept})", this.removedOf != look, ref x, Middle))
            this.removedOf = null;
        if (stage.SmallButton($"Removed ({look.Pieces.Count - kept})", this.removedOf == look, ref x, Middle))
            this.removedOf = look;
        var start = 1034 - stage.WidthOf(Hint, Style.Detail);
        if (kept > 0 && this.removedOf != look && start > x + 5)
            stage.Write(Hint, Style.Detail, Ink.Soft, start, Middle + 6);
    }
}
