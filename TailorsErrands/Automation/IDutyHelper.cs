namespace TailorsErrands.Automation;

/// <summary>Plays a duty for the player. Call it on the main thread.</summary>
public interface IDutyHelper
{
    bool IsThere { get; }

    /// <summary>It is there, and has nothing to do.</summary>
    bool IsIdle { get; }

    /// <summary>Why it could not start right now, for any duty. Empty if it could.</summary>
    string Obstacle { get; }

    /// <param name="territory">A row in the TerritoryType sheet.</param>
    bool KnowsWay(uint territory);

    /// <summary>Does the duty once and leaves it again.</summary>
    /// <returns>Whether it began.</returns>
    bool Start(DutyFacts duty, Company with);

    /// <summary>Has the gear repaired the way the player likes it.</summary>
    void Repair();

    /// <summary>Stops what it does for us, and nothing else.</summary>
    void Stop();
}
