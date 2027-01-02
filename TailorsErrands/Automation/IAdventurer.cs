namespace TailorsErrands.Automation;

/// <summary>The character at this moment, as far as a job has to know. An interface so that jobs can be tested without the game. Call it on the main thread.</summary>
public interface IAdventurer
{
    /// <summary>Tells one character from another. 0 while nobody is logged in.</summary>
    ulong Character { get; }

    /// <summary>The world the character is on. A row in the World sheet.</summary>
    uint World { get; }

    /// <summary>Nothing keeps the character from walking away.</summary>
    bool IsFree { get; }

    bool IsInDuty { get; }

    /// <summary>How many duties they have done to the end since the plugin was loaded. One that they left early does not count.</summary>
    int DutiesDone { get; }

    /// <summary>Of the job they have on. 0 if that one does not fight.</summary>
    uint Level { get; }

    /// <summary>How many people are in the party, with the character.</summary>
    int Party { get; }

    uint Gil { get; }

    /// <summary>Empty places in the bags.</summary>
    uint Room { get; }

    /// <summary>What is left of the piece of gear that is worn out the most, in percent.</summary>
    float Condition { get; }

    /// <summary>How many of an item the character has with them.</summary>
    uint CountOf(uint item);

    /// <summary>If the game wants to know who gets this item out of a coffer, says that the character would like to.</summary>
    void RollFor(uint item);

    /// <summary>Talks to somebody who stands close enough, and does nothing if they do not.</summary>
    /// <param name="person">A row in the ENpcBase sheet.</param>
    void TalkTo(uint person);
}
