using System.Collections.Generic;
using TailorsErrands.Looks;
using TailorsErrands.Ways;

namespace TailorsErrands.Owned;

/// <summary>What the window asks about the character that is logged in. Call it on the main thread.</summary>
public interface IPlayer
{
    /// <summary>What the character has, and where. Null while nobody is logged in.</summary>
    Belongings? Read();

    /// <summary>Race and sex. Null while nobody is logged in.</summary>
    Wearer? Wearer();

    /// <summary>What the character has on, the way others see it.</summary>
    List<WornPiece> Worn();

    /// <summary>Whether the character has done or reached something. Null if the game does not tell, for example about achievements before their list was opened.</summary>
    bool? Has(Need need);

    /// <summary>Opens the saddlebag for a moment to read it. It closes again by itself.</summary>
    void OpenSaddlebag();
}
