using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using TailorsErrands.Character;
using TailorsErrands.Looks;

namespace TailorsErrands.Windows;

/// <summary>The large card with the player's character in a look, and how much of it the player has.</summary>
public sealed class CharacterBox(Stage stage, PieceList pieces, ICharacterPreview preview)
{
    // The large card is the fourth card of the catalog with room for the whole character. Left and right are for the texts.
    public const float Left = 259, Right = 538;
    private static readonly Vector2 PhotoFrom = new(255, 332.5f);
    private static readonly Vector2 PhotoTo = new(541, 809.5f);

    private bool moved; // whether the right button, while it was held on the character, was more than a click

    /// <param name="unfinished">See <see cref="ICharacterPreview.Show"/>.</param>
    /// <param name="covered">The mouse is over something in front of the character.</param>
    public void DrawPicture(Look look, bool unfinished = false, bool covered = false)
    {
        var size = PhotoTo - PhotoFrom;
        ImGui.SetCursorScreenPos(stage.At(PhotoFrom.X, PhotoFrom.Y));
        ImGui.InvisibleButton("character", size * stage.Scale, ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight);
        if (preview.Show(look, unfinished) is { } picture)
        {
            this.MoveCamera(size.Y * stage.Scale);
            // The game's picture is larger than its place in a small window, and a pixel of the screen only looks at the middle of what it stands for. So it
            // is drawn four times, a little to each side, and each time fainter: that adds up to the average, without ragged edges.
            for (var i = 0; i < 4; i++)
            {
                var aside = new Vector2((i % 2) - 0.5f, (i / 2) - 0.5f) / 2 / (size * stage.Scale) * picture.End;
                var share = ImGui.GetColorU32(new Vector4(1, 1, 1, 1f / (i + 1)));
                ImGui.GetWindowDrawList().AddImage(picture.Texture, stage.At(PhotoFrom.X, PhotoFrom.Y), stage.At(PhotoTo.X, PhotoTo.Y), aside, picture.End + aside, share);
            }

            // Not in the way once the player takes a closer look.
            var hints = ImGui.IsItemHovered() && !ImGui.IsItemActive() && !covered && preview.Camera.ShowsWhole;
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
        var lines = stage.Wrap(preview.Problem ?? "Getting dressed...", Style.Field, size.X - (unfinished ? 124 : 40)); // between the places of the atelier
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

    /// <summary>The mouse does what it does in the game's own windows with a character: the left button turns it, the right one moves it, the wheel zooms.</summary>
    /// <param name="height">Of the picture, in pixels of the screen.</param>
    private void MoveCamera(float height)
    {
        var (io, camera) = (ImGui.GetIO(), preview.Camera);
        if (ImGui.IsItemActivated())
            this.moved = false;
        if (ImGui.IsItemActive())
        {
            this.moved |= ImGui.IsMouseDragging(ImGuiMouseButton.Right);
            if (ImGui.IsMouseDown(ImGuiMouseButton.Left))
                camera.Turn(io.MouseDelta.X);
            else if (this.moved)
                camera.Move(new Vector2(io.MouseDelta.X, -io.MouseDelta.Y) / height);
        }

        if (ImGui.IsItemDeactivated() && ImGui.IsMouseReleased(ImGuiMouseButton.Right) && !this.moved)
            camera.Reset();
        if (ImGui.IsItemHovered() && io.MouseWheel != 0)
        {
            var at = io.MousePos - stage.At((PhotoFrom.X + PhotoTo.X) / 2, (PhotoFrom.Y + PhotoTo.Y) / 2);
            camera.Zoom(io.MouseWheel, new Vector2(at.X, -at.Y) / height);
        }
    }
}
