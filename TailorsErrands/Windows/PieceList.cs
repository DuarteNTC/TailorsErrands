using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Lumina.Excel.Sheets;
using TailorsErrands.Looks;
using TailorsErrands.Pages;

namespace TailorsErrands.Windows;

/// <summary>The pieces of a look below each other, next to the card with the character.</summary>
public sealed class PieceList(Stage stage, PieceFacts facts)
{
    private const string PutBack = "Put back", Arrow = "›", Ask = $"How to get it {Arrow}";
    private const float Side = 48, WordsLeft = Side + 18; // of the icon of a piece, and where the words next to it start

    /// <param name="removed">Lists the pieces the player removed from the look, instead of those it is made of.</param>
    /// <param name="asked">The piece the player wants to know more about, or null.</param>
    /// <returns>Whether the player removed a piece or put one back.</returns>
    public bool Draw(Look look, bool removed, out LookPiece? asked)
    {
        asked = null;
        const float Left = 578, Top = 364, Width = 462, Height = 546;
        ImGui.SetCursorScreenPos(stage.At(Left, Top));
        using var list = ImRaii.Child($"{(removed ? "removed" : "pieces")} {look.Added.Ticks}", new Vector2(Width, Height) * stage.Scale); // each scrolls for itself
        if (!list)
            return false;
        var start = stage.From(ImGui.GetCursorScreenPos());
        var end = start.X + Width - (ImGui.GetScrollMaxY() > 0 ? 18 : 6);
        var y = start.Y;
        var shown = look.Pieces.Where(piece => piece.Removed == removed).ToList();
        if (shown.Count == 0)
        {
            foreach (var line in stage.Wrap(removed ? "Pieces you remove from this look wait here, in case you want them back." : "You removed every piece of this look.", Style.Field, Width - 12))
                stage.Write(line, Style.Field, Ink.Soft, start.X + 4, y += 28);
        }

        var io = ImGui.GetIO();
        var ctrl = io.KeyCtrl && ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem); // the piece under a click is active
        if (ctrl && io.MouseWheel != 0)
            ImGui.SetScrollY(ImGui.GetScrollY() - (io.MouseWheel * 5 * ImGui.GetTextLineHeight())); // ImGui does not do it while Ctrl is held

        LookPiece? clicked = null;
        for (var i = 0; i < shown.Count; i++)
        {
            using var id = ImRaii.PushId(i);
            var top = y;
            y = this.DrawPiece(shown[i], start.X, top, removed ? end - stage.WidthOfSmallButton(PutBack) - 10 : end);
            if (i < shown.Count - 1)
                stage.Wide("line", start.X + 2, y - 6, end - start.X - 2, 30);
            if (removed ? this.DrawPutBack(top, end) : ctrl && this.DrawCross(start.X, top, end, y - 3))
                clicked = shown[i];
            if (!removed && !ctrl && shown[i].Kind != PieceKind.Unknown && this.DrawAsk(shown[i], start.X, top, end, y - 3))
                asked = shown[i];
        }

        ImGui.SetCursorScreenPos(stage.At(start.X, start.Y));
        ImGui.Dummy(new Vector2(1, (y - start.Y) * stage.Scale));
        if (clicked == null)
            return false;
        clicked.Removed = !clicked.Removed;
        return true;
    }

    private bool DrawPutBack(float top, float end)
    {
        var x = end - stage.WidthOfSmallButton(PutBack);
        return stage.SmallButton(PutBack, false, ref x, top + 33);
    }

    // The whole piece reacts, the words only show what will happen.
    private bool DrawAsk(LookPiece piece, float left, float top, float end, float bottom)
    {
        var (clicked, hovered, _) = stage.Area("ask", left, top, end - left, bottom - top);
        if (hovered)
            stage.Glow(new Vector2(left, top + 2), new Vector2(end, bottom), 9);
        var taken = WordsLeft + stage.WidthOf(facts.Shown(piece).Name, Style.Status) + stage.WidthOf(Ask, Style.Detail) + 20;
        var words = hovered && taken < end - left ? Ask : Arrow;
        stage.Write(words, Style.Detail, hovered ? Ink.Dark : Ink.Soft, end - 6 - stage.WidthOf(words, Style.Detail), top + 25);
        return clicked;
    }

    // The same here with the cross.
    private bool DrawCross(float left, float top, float end, float bottom)
    {
        const float Cross = 38;
        var (clicked, hovered, _) = stage.Area("remove", left, top, end - left, bottom - top);
        if (hovered)
            stage.Glow(new Vector2(left, top + 2), new Vector2(end, bottom), 9);
        stage.Wide(hovered ? "purple-lit-small" : "purple-small", end - Cross - 4, top + 14, Cross, Cross / 2);
        stage.Part("close-lit-small", end - Cross, top + 18);
        return clicked;
    }

    /// <returns>Where the next piece starts.</returns>
    private float DrawPiece(LookPiece piece, float x, float y, float end)
    {
        const float Line = 24;
        var (name, icon) = facts.Shown(piece);
        stage.Icon(icon, x + 4, y + 9, Side);

        var left = x + WordsLeft;
        var baseline = y + 25;
        var room = end - left;
        stage.Write(stage.Fit(name, Style.Status, piece.Removed ? room : room - 20), Style.Status, Ink.Dark, left, baseline);
        if (piece.Kind == PieceKind.Unknown)
        {
            baseline += Line;
            stage.Write("Not found in the game", Style.Detail, Ink.Warning, left, baseline);
        }
        else if (facts.Belongings != null)
        {
            baseline = stage.State(facts.StateOf(piece.Kind, piece.Id, facts.OwnedLike(piece)), left, baseline + Line, end) - Line;
        }

        if (!facts.Fits(piece))
        {
            baseline += Line;
            stage.Write(stage.Fit(PieceFacts.ForOthers, Style.Detail, room), Style.Detail, Ink.Warning, left, baseline);
        }

        baseline = this.DrawTagsAndDyes(piece, left, baseline, end);
        return Math.Max(baseline + 17, y + Side + 20);
    }

    /// <returns>The line of the last one.</returns>
    private float DrawTagsAndDyes(LookPiece piece, float left, float baseline, float end)
    {
        const float Line = 26, Gap = 12;
        var x = end + 1; // the first one starts a new line
        var (onlineStore, name, seasonal) = facts.TagsOf(piece.Kind, piece.Id);
        if (onlineStore)
            Tag("Online Store", new Vector4(0.65f, 0.33f, 0.13f, 1), "Sold on the FINAL FANTASY XIV Online Store for real money.");
        if (name != null)
            Tag(seasonal ? "Seasonal event" : "Special event", new Vector4(0.36f, 0.22f, 0.52f, 1), name.Length > 0 ? $"From an event: {name}." : "From an event.");

        foreach (var dye in piece.Dyes)
        {
            if (dye == 0 || !Plugin.DataManager.GetExcelSheet<Stain>().TryGetRow(dye, out var stain))
                continue;
            var text = stain.Name.ToString().Trim();
            Place(stage.WidthOf(text, Style.Detail) + 22);
            stage.Box(x, baseline - 14, 16, 16, 4, Ink.Of(stain.Color));
            stage.Write(text, Style.Detail, Ink.Soft, x + 22, baseline);
            x += stage.WidthOf(text, Style.Detail) + 22 + Gap;
        }

        if (piece.UnknownDyes.Count == 0)
            return baseline;
        foreach (var line in stage.Wrap($"Unknown dye: {string.Join(", ", piece.UnknownDyes)}", Style.Detail, end - left))
        {
            baseline += Line;
            stage.Write(line, Style.Detail, Ink.Warning, left, baseline);
        }

        return baseline;

        // Side by side while there is room.
        void Place(float width)
        {
            if (x + width <= end)
                return;
            x = left;
            baseline += Line;
        }

        void Tag(string text, Vector4 colour, string tooltip)
        {
            var width = stage.WidthOf(text, Style.Detail) + 16;
            Place(width);
            stage.Box(x, baseline - 17, width, 23, 6, colour);
            stage.Write(text, Style.Detail, Ink.Thread, x + 8, baseline);
            if (stage.Points(x, baseline - 17, width, 23))
                stage.Tooltip(tooltip);
            x += width + Gap;
        }
    }
}
