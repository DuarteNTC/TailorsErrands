namespace TailorsErrands.Ways;

/// <summary>What the ways to get things ask about the character who is logged in.</summary>
public interface ICharacter
{
    /// <summary>Whether the character has done or reached something. Null if the game does not tell, for example about achievements before their list was opened.</summary>
    bool? Has(Need need);

    /// <summary>How many of an item the character has, with money and with what is with retainers.</summary>
    uint CountOf(uint item);

    /// <summary>The level of the best job that fights.</summary>
    uint Level { get; }
}
