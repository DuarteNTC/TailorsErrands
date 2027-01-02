namespace TailorsErrands.Automation;

/// <summary>Plays quests for the player. All numbers are rows in the Quest sheet. Call it on the main thread.</summary>
public interface IQuestHelper
{
    bool IsThere { get; }

    /// <summary>Why it could not start right now, for any quest. Empty if it could.</summary>
    string Obstacle { get; }

    bool KnowsWay(uint quest);

    /// <summary>Accepts the quest and does it, and no other one after it.</summary>
    /// <returns>Whether it began.</returns>
    bool Start(uint quest);

    /// <summary>Why it does not begin with a quest. Empty if that is not known.</summary>
    string WhyNot(uint quest);

    /// <summary>It does something. Between two steps it may look as if it did not, for a moment.</summary>
    bool IsBusy { get; }

    /// <summary>Why it gave up on the quest. Empty if it did not.</summary>
    string Problem { get; }

    /// <summary>It cannot do the next step by itself.</summary>
    bool NeedsPlayer { get; }

    /// <summary>Stops it.</summary>
    void Stop();
}
