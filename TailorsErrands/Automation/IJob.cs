using System;
using System.Collections.Generic;

namespace TailorsErrands.Automation;

/// <summary>Something a job waits for before it goes on.</summary>
/// <param name="Otherwise">What to tell the player if it does not happen in time. If this is empty, the job goes on anyway and sees for itself.</param>
/// <param name="Patience">Milliseconds.</param>
public sealed record Wait(Func<bool> Until, string Otherwise = "", long Patience = 5_000)
{
    public const long Minute = 60_000;

    /// <summary>A break. Nobody clicks ten times a second.</summary>
    public static Wait For(long milliseconds) => new(() => false, Patience: milliseconds);
}

/// <summary>Ends a job. The message is for the player.</summary>
public sealed class Halt(string why) : Exception(why);

/// <summary>Something a job is meant to bring.</summary>
public sealed class Goal(uint item, uint count)
{
    public uint Item => item;

    public uint Count => count;

    public uint Got { get; set; }

    public bool IsDone => this.Got >= count;

    /// <summary>The job is busy with it.</summary>
    public bool IsNext { get; set; }

    /// <summary>What became of it, such as its price. Empty if there is nothing to say.</summary>
    public string Note { get; set; } = string.Empty;
}

/// <summary>An errand that the plugin runs for the player.</summary>
public interface IJob
{
    string Title { get; }

    /// <summary>What happens at the moment.</summary>
    string Doing { get; }

    /// <summary>What to say once every goal is reached.</summary>
    string Success => "You have everything.";

    IReadOnlyList<Goal> Goals { get; }

    /// <summary>Goes on from each step when what that waits for has happened. Ends with a <see cref="Halt"/> if something is in the way.</summary>
    IEnumerable<Wait> Work();

    /// <summary>For what has to happen during every step. Called a few times a second.</summary>
    void Watch();

    /// <summary>The game says something.</summary>
    /// <param name="message">A row in the LogMessage sheet.</param>
    void Hear(uint message);

    /// <summary>Leaves everything in order, also if it was stopped in the middle.</summary>
    void End();
}
