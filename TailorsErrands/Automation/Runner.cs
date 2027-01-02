using System;
using System.Collections.Generic;
using System.Linq;

namespace TailorsErrands.Automation;

public enum RunState
{
    Idle,
    Working,

    /// <summary>It brought everything.</summary>
    Done,

    /// <summary>Something is missing. <see cref="Runner.Problem"/> says why.</summary>
    Stopped,
}

/// <summary>Runs one job at a time, a step whenever the game is ready for it. Call it on the main thread.</summary>
/// <param name="clock">Milliseconds.</param>
/// <param name="report">Gets a line for the log about each step.</param>
/// <param name="tell">Gets a line for the player when a job is over, because they may have closed the window.</param>
public sealed class Runner(Func<long> clock, Action<string> report, Action<string> tell)
{
    private const string ByPlayer = "You stopped it.";

    private IEnumerator<Wait>? work;
    private Wait? waiting;
    private long waitingSince;
    private string lastStep = string.Empty;

    public RunState State { get; private set; }

    public bool IsWorking => this.State == RunState.Working;

    /// <summary>The one it works on, or else the last one until <see cref="Reset"/>.</summary>
    public IJob? Job { get; private set; }

    /// <summary>Why something is missing.</summary>
    public string Problem { get; private set; } = string.Empty;

    /// <returns>False while it works on another one.</returns>
    public bool Start(IJob job)
    {
        if (this.IsWorking)
            return false;
        (this.Job, this.Problem, this.State) = (job, string.Empty, RunState.Working);
        (this.work, this.waiting, this.lastStep) = (job.Work().GetEnumerator(), null, string.Empty);
        report($"{job.Title}: {string.Join(", ", job.Goals.Select(goal => $"{goal.Count}x{goal.Item}"))}");
        return true;
    }

    public void Stop(string why = ByPlayer)
    {
        if (this.IsWorking)
            this.End(why);
    }

    /// <summary>Forgets a job that is over.</summary>
    public void Reset()
    {
        if (!this.IsWorking)
            (this.Job, this.State) = (null, RunState.Idle);
    }

    public void Hear(uint message)
    {
        if (this.IsWorking)
            this.Job!.Hear(message);
    }

    /// <summary>Call it a few times a second.</summary>
    public void Update()
    {
        if (this.work == null || this.Job is not { } job)
            return;
        try
        {
            job.Watch();
            if (this.waiting is { } wait && !wait.Until())
            {
                if (clock() - this.waitingSince < wait.Patience)
                    return;
                if (wait.Otherwise.Length > 0)
                    throw new Halt(wait.Otherwise);
            }

            var goesOn = this.work.MoveNext();
            if (job.Doing != this.lastStep)
                report(this.lastStep = job.Doing);
            if (goesOn)
                (this.waiting, this.waitingSince) = (this.work.Current, clock());
            else
                this.End(job.Goals.All(goal => goal.IsDone) ? string.Empty : "Not everything worked out.");
        }
        catch (Halt halt)
        {
            this.End(halt.Message);
        }
        catch (Exception ex)
        {
            report(ex.ToString());
            this.End("Something went wrong. The game or another plugin may have been updated.");
        }
    }

    private void End(string problem)
    {
        var job = this.Job!;
        this.work = null;
        (this.Problem, this.State) = (problem, problem.Length == 0 ? RunState.Done : RunState.Stopped);
        try
        {
            job.End();
        }
        catch (Exception ex)
        {
            report(ex.ToString());
        }

        report($"{job.Title}: {(problem.Length == 0 ? "done" : problem)} {string.Join(", ", job.Goals.Select(goal => $"{goal.Got} of {goal.Count}x{goal.Item}{(goal.Note.Length > 0 ? $" ({goal.Note})" : string.Empty)}"))}");
        if (problem != ByPlayer)
            tell(problem.Length == 0 ? $"{job.Title}: everything is there." : $"{job.Title}: {problem}");
    }
}
