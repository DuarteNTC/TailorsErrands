using System;
using System.Collections.Generic;
using System.Linq;

namespace TailorsErrands.Automation;

/// <summary>Something that somebody gives for money or for other things.</summary>
/// <param name="Purse">The money for it. Null if the player has to hand over something else.</param>
public sealed record Ware(uint Item, uint Count, Purse? Purse);

/// <summary>Gets things from a person in the world. What the helper cannot buy, the player gets there: this takes the character to the person, and sees when it is done.</summary>
/// <param name="person">A row in the ENpcBase sheet.</param>
/// <param name="buys">False to only go there.</param>
public sealed class VendorTrip(IReadOnlyList<Ware> wares, uint person, string name, bool buys, IAdventurer me, ITraveller traveller, IShopHelper shopper) : IJob
{
    public const string NoTraveller = "Only the plugin MappingTheRealm can take you there, and it is not running.";

    private readonly List<(Ware What, Goal Goal, uint Before)> list = [.. wares.Select(ware => (ware, new Goal(ware.Item, ware.Count), me.CountOf(ware.Item)))];
    private ulong buyer; // the character that began it
    private bool isOurs; // what the helper does at the moment

    public string Title => $"Visit {name}";

    public string Doing { get; private set; } = "Getting ready";

    public IReadOnlyList<Goal> Goals => [.. this.list.Select(entry => entry.Goal)];

    /// <summary>The character is with the person, and it is the player's turn.</summary>
    public bool HasArrived { get; private set; }

    public IEnumerable<Wait> Work()
    {
        if (me.IsInDuty)
            throw new Halt("You are in a duty at the moment.");
        this.buyer = me.Character;
        foreach (var (what, goal, before) in this.list.Where(entry => buys && entry.What.Purse != null))
        {
            goal.IsNext = true;
            this.Doing = "On the way to buy it";
            yield return new Wait(() => me.IsFree, "Your character is busy with something else.", Wait.Minute);
            var order = shopper.Buy(what.Purse!.Value, what.Item, before + what.Count, person);
            if (order == Order.Refused)
                throw new Halt(shopper.Problem);
            if (order == Order.Begun)
            {
                this.isOurs = true;
                yield return new Wait(() => !shopper.IsBusy, "Knightshopper took too long.", 30 * Wait.Minute);
                this.isOurs = false;
                yield return new Wait(() => goal.IsDone, Patience: 3_000);
                if (!goal.IsDone)
                    goal.Note = shopper.Problem is { Length: > 0 } problem ? problem : "Knightshopper came back without it.";
            }

            goal.IsNext = false;
        }

        var left = this.list.Where(entry => !entry.Goal.IsDone && entry.Goal.Note.Length == 0).Select(entry => entry.Goal).ToList();
        if (left.Count == 0)
            yield break;
        if (!traveller.IsThere)
            throw new Halt(NoTraveller);
        left.ForEach(goal => goal.IsNext = true);
        this.Doing = $"On the way to {name}";
        yield return new Wait(() => me.IsFree, "Your character is busy with something else.", Wait.Minute);
        traveller.GoToPerson(person);
        yield return new Wait(() => !traveller.IsOnTheWay, $"The way to {name} took too long.", 30 * Wait.Minute);
        if (traveller.WasStopped)
            throw new Halt("The trip was stopped on the way.");
        if (traveller.Problem.Length > 0)
            throw new Halt($"Did not get to {name}. {traveller.Problem}");
        this.HasArrived = true;
        yield return new Wait(() => me.IsFree);
        me.TalkTo(person);
        this.Doing = $"You are with {name}. Now it is your turn";
        yield return new Wait(() => left.All(goal => goal.IsDone), $"You are with {name}, but did not get everything yet.", 15 * Wait.Minute);
    }

    public void Watch()
    {
        if (this.buyer != 0 && me.Character != 0 && me.Character != this.buyer)
            throw new Halt("You changed to another character.");
        foreach (var (_, goal, before) in this.list.Where(entry => !entry.Goal.IsDone))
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
        traveller.Stop();
        if (this.isOurs)
            shopper.Stop();
        this.list.ForEach(entry => entry.Goal.IsNext = false);
    }
}
