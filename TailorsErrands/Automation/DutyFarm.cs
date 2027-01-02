using System;
using System.Collections.Generic;
using System.Linq;

namespace TailorsErrands.Automation;

/// <summary>Has a duty done again and again, until everything that was wanted from it is there.</summary>
/// <param name="wanted">Items, and how many of each are still missing.</param>
public sealed class DutyFarm(DutyFacts duty, string name, Company with, IReadOnlyList<(uint Item, uint Count)> wanted, IAdventurer me, IDutyHelper helper) : IJob
{
    private const int NeededRoom = 5;
    private const float Worn = 25, Repaired = 90; // percent

    private readonly List<(Goal Goal, uint Before)> list = [.. wanted.Select(one => (new Goal(one.Item, one.Count), me.CountOf(one.Item)))];
    private bool isOurs; // what the helper does at the moment

    public string Title => name;

    public string Doing { get; private set; } = "Getting ready";

    public IReadOnlyList<Goal> Goals => [.. this.list.Select(entry => entry.Goal)];

    /// <summary>How often it was done, with the one that is going on.</summary>
    public int Runs { get; private set; }

    private bool IsDone => this.list.All(entry => entry.Goal.IsDone);

    public IEnumerable<Wait> Work()
    {
        while (!this.IsDone)
        {
            if (me.IsInDuty)
                throw new Halt("You are in a duty at the moment.");
            if (me.Room < NeededRoom)
                throw new Halt("Your bags are almost full. The duty brings more things than the one you want.");
            if (duty.Obstacle(with, me) is { Length: > 0 } obstacle)
                throw new Halt(obstacle); // somebody may have left the party
            if (me.Condition <= Worn)
            {
                this.Doing = "Having your gear repaired";
                yield return new Wait(() => me.IsFree, Patience: Wait.Minute);
                helper.Repair();
                yield return new Wait(() => me.Condition >= Repaired, "Your gear is almost broken, and AutoDuty did not get it repaired. Repair it before you go on.", 10 * Wait.Minute);
                yield return Wait.For(3_000);
            }

            yield return new Wait(() => me.IsFree, "Your character is busy with something else.", Wait.Minute);
            if (helper.Obstacle is { Length: > 0 } busy)
                throw new Halt(busy);
            var doneBefore = me.DutiesDone;
            this.Runs++;
            this.Doing = $"Run {this.Runs}: on the way in";
            this.isOurs = true;
            if (!helper.Start(duty, with))
                throw new Halt("AutoDuty did not take on this duty.");
            yield return new Wait(() => me.IsInDuty || helper.IsIdle, "The duty did not begin.", 15 * Wait.Minute);
            yield return new Wait(() => me.IsInDuty, $"AutoDuty gave up before the duty began.{(with != Company.Alone && duty.ItemLevel > 0 ? $" It needs item level {duty.ItemLevel}." : string.Empty)}", 10_000);

            this.Doing = $"Run {this.Runs}: in the duty";
            yield return new Wait(() => (!me.IsInDuty && me.IsFree) || helper.IsIdle, "The duty took too long.", 95 * Wait.Minute);
            yield return new Wait(() => !me.IsInDuty); // it has nothing to do any more at about the moment the character is out

            // If the player has taken over, it must not go in again.
            if (!this.IsDone && me.IsInDuty)
                throw new Halt("AutoDuty stopped in the middle of the duty.");
            if (!this.IsDone && me.DutiesDone == doneBefore)
                throw new Halt("The duty was left before it was over.");
            this.Doing = $"Run {this.Runs}: done";
            yield return new Wait(() => me.IsFree && helper.IsIdle, "AutoDuty did not come to an end.", 3 * Wait.Minute);
            this.isOurs = false;
            yield return Wait.For(2_000);
        }
    }

    public void Watch()
    {
        if (!helper.IsThere)
            throw new Halt("The plugin AutoDuty is not running any more.");
        foreach (var (goal, before) in this.list.Where(entry => !entry.Goal.IsDone))
        {
            var count = me.CountOf(goal.Item);
            if (count > before + goal.Got) // it is 0 for a moment whenever the game loads another place
                goal.Got = count - before;
            goal.IsNext = !goal.IsDone;
            goal.Note = goal.IsDone ? $"Came in run {Math.Max(1, this.Runs)}" : string.Empty;
            if (me.IsInDuty && !goal.IsDone)
                me.RollFor(goal.Item);
        }
    }

    public void Hear(uint message)
    {
    }

    public void End()
    {
        if (this.isOurs)
            helper.Stop();
        this.list.ForEach(entry => entry.Goal.IsNext = false);
    }
}
