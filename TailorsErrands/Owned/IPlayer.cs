using System.Collections.Generic;
using TailorsErrands.Looks;
using TailorsErrands.Ways;

namespace TailorsErrands.Owned;

/// <summary>What the window asks about the character that is logged in. Call it on the main thread.</summary>
public interface IPlayer : ICharacter
{
    /// <summary>What the character has, and where. Null while nobody is logged in.</summary>
    Belongings? Read();

    /// <summary>Race and sex. Null while nobody is logged in.</summary>
    Wearer? Wearer();

    /// <summary>What the character has on, the way others see it.</summary>
    List<WornPiece> Worn();

    /// <summary>Opens the saddlebag for a moment to read it. It closes again by itself.</summary>
    void OpenSaddlebag();
}
