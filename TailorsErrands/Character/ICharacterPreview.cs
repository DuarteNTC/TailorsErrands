using System.Numerics;
using Dalamud.Bindings.ImGui;
using TailorsErrands.Looks;

namespace TailorsErrands.Character;

/// <summary>Shows the player's character in a look.</summary>
public interface ICharacterPreview
{
    /// <summary>Why there is no picture, or null while there is one or it is on its way.</summary>
    string? Problem { get; }

    /// <summary>Call it in every frame in which the look is on screen. The character goes away by itself once the calls stop.</summary>
    /// <param name="unfinished">The player is still changing the look, so there is no picture taken for its card yet.</param>
    /// <returns>The picture, or null while there is none.</returns>
    (ImTextureID Texture, Vector2 End)? Show(Look look, bool unfinished = false);

    /// <summary>From where the character is seen. It starts from the front with every look that is opened.</summary>
    PreviewCamera Camera { get; }
}
