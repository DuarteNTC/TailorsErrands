using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using TailorsErrands.Looks;
using TailorsErrands.Pages;

namespace TailorsErrands.Windows;

/// <summary>The large card with the player's character in a look, and how much of it the player has.</summary>
public sealed class CharacterBox(Stage stage, PieceFacts pieces, Figure figure)
{
    // The large card is the fourth card of the catalog with room for the whole character. Left and right are for the texts.
    public const float Left = 259, Right = 538;
    private static readonly Vector2 PhotoFrom = new(255, 332.5f);
    private static readonly Vector2 PhotoTo = new(541, 809.5f);

    /// <param name="unfinished">The player is still changing the look.</param>
    /// <param name="covered">The mouse is over something in front of the character.</param>
    public void DrawPicture(Look look, bool unfinished = false, bool covered = false)
    {
        var size = PhotoTo - PhotoFrom;
        ImGui.SetCursorScreenPos(stage.At(PhotoFrom.X, PhotoFrom.Y));
        ImGui.InvisibleButton("character", size * stage.Scale, ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight);
        if (figure.Draw(look, stage.At(PhotoFrom.X, PhotoFrom.Y), stage.At(PhotoTo.X, PhotoTo.Y), unfinished))
        {
            // Not in the way once the player takes a closer look.
            var hints = ImGui.IsItemHovered() && !ImGui.IsItemActive() && !covered && figure.ShowsWhole;
            if (hints)
                Shade();
            stage.Part("look");
            if (!hints)
                return;
            Middle("Drag to turn, right drag to move,", 776);
            Middle("wheel to zoom, right click to reset", 798);
            return;
        }

        stage.Stretched("photo", PhotoFrom.X - 3, PhotoFrom.Y - 3, size.X + 6, size.Y + 6);
        stage.Part("look");
        var lines = stage.Wrap(figure.Words, Style.Field, size.X - (unfinished ? 124 : 40)); // between the places of the atelier
        foreach (var (line, i) in lines.Select((line, i) => (line, i)))
            Middle(line, 575 + ((i - (lines.Count / 2f)) * 28), Style.Field);

        // Behind the hints.
        void Shade()
        {
            var dark = ImGui.GetColorU32(new Vector4(0, 0, 0, 0.75f));
            ImGui.GetWindowDrawList().AddRectFilledMultiColor(stage.At(PhotoFrom.X, 730), stage.At(PhotoTo.X, PhotoTo.Y), 0, 0, dark, dark);
        }

        void Middle(string text, float baseline, Style style = Style.Detail)
            => stage.Write(text, style, Ink.Thread, (PhotoFrom.X + PhotoTo.X - stage.WidthOf(text, style)) / 2, baseline);
    }

    /// <summary>How many pieces the player has, as numbers and as a bar.</summary>
    /// <returns>The room that is left for words next to the numbers.</returns>
    public float DrawCount(Look look)
    {
        const float Room = Right - Left;
        var (all, have, _) = pieces.Count(look);
        if (pieces.Belongings == null || all == 0)
            return Room;
        var count = $"{have}/{all}";
        var width = stage.WidthOf(count, Style.Count);
        stage.Write(count, Style.Count, Ink.Dark, Right - width, 876);
        stage.Progress(new Vector2(259, 884), 281, have, all);
        return Room - width - 12;
    }
}
