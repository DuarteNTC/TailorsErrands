using System;
using System.Collections.Generic;
using System.Linq;
using TailorsErrands.Ways;

namespace TailorsErrands.Automation;

/// <summary>Has quests done one after the other, up to the one that is wanted.</summary>
/// <param name="name">Of the last quest.</param>
/// <param name="wanted">What the last quest gives, or else what it opens the way to.</param>
/// <param name="isReward">It gives them.</param>
/// <param name="left">What is left to do for the last quest. Null if it is done.</param>
/// <param name="isDone">For any quest, at this moment.</param>
/// <param name="choose">Gets what to take if a quest lets the player choose, and nothing once that is over.</param>
public sealed class QuestRun(string name, IReadOnlyList<(uint Item, uint Count)> wanted, bool isReward, Func<QuestLine?> left, Func<uint, bool> isDone, Action<IReadOnlyCollection<uint>> choose, IAdventurer me,
    IQuestHelper helper) : IJob
{
    private readonly List<(Goal Goal, uint Before)> list = [.. wanted.Select(one => (new Goal(one.Item, one.Count), me.CountOf(one.Item)))];
    private ulong player; // the character that began it
    private bool isOurs; // what the helper does at the moment
    private string quest = string.Empty; // the name of the one that is going on

    public string Title => name;

    public string Doing { get; private set; } = "Getting ready";

    public string Success => isReward ? "You have everything." : "The quests are done. Now you can get it.";

    public IReadOnlyList<Goal> Goals => [.. this.list.Select(entry => entry.Goal)];

    public int Done { get; private set; }

    /// <summary>How many quests there are, with the ones that are done.</summary>
    public int All { get; private set; } = 1;

    public IEnumerable<Wait> Work()
    {
        if (me.IsInDuty)
            throw new Halt("You are in a duty at the moment.");
        this.player = me.Character;
        if (isReward)
            choose([.. wanted.Select(one => one.Item)]);
        this.list.ForEach(entry => entry.Goal.IsNext = true);
        while (left() is { } line)
        {
            this.All = this.Done + line.Left;
            this.quest = line.Next;
            if (!helper.KnowsWay(line.Quest))
                throw new Halt($"Questionable does not know the way through {line.Next}. Do that quest yourself, then go on here.");
            this.Doing = $"{line.Next}: getting ready";
            yield return new Wait(() => me.IsFree, "Your character is busy with something else.", Wait.Minute);
            yield return new Wait(() => !helper.IsBusy, "Questionable is busy with something else.", Wait.Minute); // it still tidies up after the one before
            if (!helper.Start(line.Quest))
                throw new Halt($"Questionable cannot begin {line.Next}. {(helper.WhyNot(line.Quest) is { Length: > 0 } why ? why : "You may need another job or a higher level for it.")}");
            this.isOurs = true;
            while (!isDone(line.Quest))
            {
                yield return new Wait(() => IsOver() || !helper.IsBusy, $"{line.Next} took too long.", 180 * Wait.Minute);
                if (IsOver())
                    break;

                // Between two steps it does nothing for a moment.
                yield return new Wait(() => IsOver() || helper.IsBusy || !me.IsFree, $"Questionable does not go on with {line.Next}.", Wait.Minute);
                yield return Wait.For(500);
            }

            if (!isDone(line.Quest))
            {
                yield return new Wait(() => isDone(line.Quest)); // it may be over a moment before the game says so
                if (!isDone(line.Quest))
                    throw new Halt($"Questionable stopped in {line.Next}. {helper.Problem}".TrimEnd());
            }

            this.isOurs = false;
            this.Done++;
            yield return new Wait(() => left()?.Quest != line.Quest, Patience: 10_000); // what is left is only looked up every now and then

            bool IsOver() => isDone(line.Quest) || helper.Problem.Length > 0;
        }

        this.Done = this.All; // some may have been done along the way
        if (!isReward)
        {
            foreach (var (goal, _) in this.list)
                (goal.Got, goal.Note) = (goal.Count, "Nothing is in the way any more");
            yield break;
        }

        yield return new Wait(() => this.list.All(entry => entry.Goal.IsDone), Patience: 10_000);
        foreach (var (goal, _) in this.list.Where(entry => !entry.Goal.IsDone))
            goal.Note = "The quest is done, but it is not in your bags.";
    }

    public void Watch()
    {
        if (!helper.IsThere)
            throw new Halt("The plugin Questionable is not running any more.");
        if (this.player != 0 && me.Character != 0 && me.Character != this.player)
            throw new Halt("You changed to another character.");
        if (this.isOurs)
            this.Doing = helper.NeedsPlayer ? $"{this.quest}: it is your turn, Questionable cannot do this step" : $"{this.quest}: on it";
        foreach (var (goal, before) in this.list.Where(entry => isReward && !entry.Goal.IsDone))
        {
            var count = me.CountOf(goal.Item);
            if (count > before + goal.Got) // it is 0 for a moment whenever the game loads another place
                goal.Got = count - before;
            if (goal.IsDone)
                goal.Note = "You have it now";
        }
    }

    public void Hear(uint message)
    {
    }

    public void End()
    {
        choose([]);
        if (this.isOurs)
            helper.Stop();
        this.list.ForEach(entry => entry.Goal.IsNext = false);
    }
}
