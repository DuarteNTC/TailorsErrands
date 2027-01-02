using System.Numerics;
using Dalamud.Bindings.ImGui;
using TailorsErrands.Character;
using TailorsErrands.Looks;

namespace TailorsErrands.Pages;

/// <summary>The player's character in a look, drawn by the game, and what the mouse does with it.</summary>
public sealed class Figure(ICharacterPreview preview)
{
    private bool moved; // whether the right button, while it was held on the character, was more than a click

    /// <summary>What to say while there is no picture.</summary>
    public string Words => preview.Problem ?? "Getting dressed...";

    /// <summary>The player did not take a closer look yet.</summary>
    public bool ShowsWhole => preview.Camera.ShowsWhole;

    /// <summary>Draws the character. The last item has to be a button for both sides of the mouse in the same place.</summary>
    /// <param name="from">A corner on the screen.</param>
    /// <param name="to">The one across.</param>
    /// <param name="unfinished">See <see cref="ICharacterPreview.Show"/>.</param>
    /// <param name="cut">How much of the width of the picture is left out at each side.</param>
    /// <returns>Whether there is a picture.</returns>
    public bool Draw(Look look, Vector2 from, Vector2 to, bool unfinished = false, float cut = 0)
    {
        if (preview.Show(look, unfinished) is not { } picture)
            return false;
        this.MoveCamera(from, to);

        // The game's picture is larger than its place in a small window, and a pixel of the screen only looks at the middle of what it stands for. So it
        // is drawn four times, a little to each side, and each time fainter: that adds up to the average, without ragged edges.
        var sides = new Vector2(cut, 0);
        for (var i = 0; i < 4; i++)
        {
            var aside = new Vector2((i % 2) - 0.5f, (i / 2) - 0.5f) / 2 / (to - from) * picture.End;
            var share = ImGui.GetColorU32(new Vector4(1, 1, 1, 1f / (i + 1)));
            ImGui.GetWindowDrawList().AddImage(picture.Texture, from, to, (sides * picture.End) + aside, ((Vector2.One - sides) * picture.End) + aside, share);
        }

        return true;
    }

    /// <summary>The mouse does what it does in the game's own windows with a character: the left button turns it, the right one moves it, the wheel zooms.</summary>
    private void MoveCamera(Vector2 from, Vector2 to)
    {
        var (io, camera, height) = (ImGui.GetIO(), preview.Camera, to.Y - from.Y);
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
            var at = io.MousePos - ((from + to) / 2);
            camera.Zoom(io.MouseWheel, new Vector2(at.X, -at.Y) / height);
        }
    }
}
