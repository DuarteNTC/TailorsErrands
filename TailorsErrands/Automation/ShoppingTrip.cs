using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TailorsErrands.Ways;

namespace TailorsErrands.Automation;

/// <summary>Something to buy on the market board.</summary>
/// <param name="World">Where it is the cheapest. A row in the World sheet.</param>
/// <param name="Most">What the player would pay for all of them together, with tax.</param>
public sealed record Purchase(uint Item, uint Count, uint World, long Most);

/// <summary>
/// Goes to a market board, on another world if it has to, and buys things there the way a player does it in the game's windows: look for the item, click on an offer,
/// say yes. It never pays more than the player agreed to, and says yes only to a question about exactly the price it saw in the list. The game may then ask whether the
/// character wants something they cannot equip right now. For a glamour that does not matter.
/// </summary>
/// <param name="nameOf">The name of a world.</param>
/// <param name="learn">Gets what one of an item costs here now, with tax, or 0 if nobody sells one.</param>
/// <param name="hush">Keeps other plugins from answering the game's questions while this is true.</param>
/// <param name="report">Gets a line for the log about what the game says.</param>
public sealed partial class ShoppingTrip(IReadOnlyList<Purchase> purchases, IAdventurer me, ITraveller traveller, IMarketBoard board, Func<uint, string> nameOf, Action<uint, uint> learn, Action<bool> hush,
    Action<string> report) : IJob
{
    public const string NoTraveller = "Open a market board first, or install the plugin MappingTheRealm to walk there.";
    private const string NoMoney = "You do not have enough gil.", NoPlace = "Your bags are full.";

    // What the game says when it does not sell something. Rows in the LogMessage sheet.
    private const uint BagsFull = 388, NoRoom = 1681, NoGil = 392, TooLittleGil = 1682, Unique = 389, OnlyOne = 1683, NotAllowed = 4249;
    private static readonly HashSet<uint> Refusals = [386, 387, BagsFull, Unique, 390, 391, NoGil, 468, NoRoom, TooLittleGil, OnlyOne, NotAllowed, 4525];

    private readonly List<(Purchase What, Goal Goal)> list = [.. purchases.Select(purchase => (purchase, new Goal(purchase.Item, purchase.Count)))];
    private ulong buyer; // the character that began it
    private string obstacle = string.Empty; // why there is no use in looking for anything else
    private uint refusal;
    private bool isPaying;

    public string Title => "Shopping on the market board";

    public string Doing { get; private set; } = "Getting ready";

    public IReadOnlyList<Goal> Goals => [.. this.list.Select(entry => entry.Goal)];

    public IEnumerable<Wait> Work()
    {
        if (me.IsInDuty)
            throw new Halt("You are in a duty at the moment.");
        hush(true);
        this.buyer = me.Character;
        var start = me.World;
        foreach (var stop in this.list.GroupBy(entry => entry.What.World).OrderBy(stop => stop.Key != start).ToList())
        {
            foreach (var wait in this.GoTo(stop.Key))
                yield return wait;
            if (me.World != stop.Key)
            {
                foreach (var (_, goal) in stop)
                    goal.Note = $"Could not get to {nameOf(stop.Key)}. {traveller.Problem}".TrimEnd();
                continue;
            }

            foreach (var wait in this.OpenBoard())
                yield return wait;
            foreach (var (what, goal) in stop.TakeWhile(_ => this.obstacle.Length == 0))
            {
                goal.IsNext = true;
                foreach (var wait in this.Buy(what, goal))
                    yield return wait;
                goal.IsNext = false;
            }

            board.Close();
            yield return new Wait(() => !board.IsOpen);
            if (this.obstacle.Length > 0)
                break;
        }

        foreach (var wait in this.GoTo(start))
            yield return wait;
        if (me.World != start)
            throw new Halt($"{(this.obstacle.Length > 0 ? this.obstacle : "The shopping is done.")} The way back to {nameOf(start)} did not work out. {traveller.Problem}".TrimEnd());
        if (this.obstacle.Length > 0)
            throw new Halt(this.obstacle);
    }

    public void Watch()
    {
        if (this.buyer != 0 && me.Character != 0 && me.Character != this.buyer)
            throw new Halt("You changed to another character.");
    }

    public void Hear(uint message)
    {
        if (!this.isPaying)
            return;
        report($"The game says message {message}");
        if (Refusals.Contains(message))
            this.refusal = message;
    }

    public void End()
    {
        traveller.Stop();
        board.Close();
        hush(false);
        this.list.ForEach(entry => entry.Goal.IsNext = false);
    }

    /// <summary>The largest number in a text. In the question before a purchase that is the price, because the fee and the number of things are smaller. Each language puts another sign between the thousands.</summary>
    /// <returns>-1 if there is none, or one that cannot be a price.</returns>
    public static long LargestNumber(string text)
        => Number().Matches(text).Select(match => long.TryParse(NoDigit().Replace(match.Value, string.Empty), out var number) ? number : -1).DefaultIfEmpty(-1).Max();

    [GeneratedRegex(@"(?<!\d)(?:\d{1,3}(?:[^\d\w]\d{3})+|\d+)(?!\d)")]
    private static partial Regex Number();

    [GeneratedRegex(@"\D")]
    private static partial Regex NoDigit();

    private IEnumerable<Wait> GoTo(uint world)
    {
        if (me.World == world || !traveller.IsThere)
            yield break;
        this.Doing = $"Travelling to {nameOf(world)}";
        yield return new Wait(() => me.IsFree, Patience: Wait.Minute);
        traveller.GoToWorld(world);
        yield return new Wait(() => !traveller.IsOnTheWay, "The trip to another world took too long.", 40 * Wait.Minute);
        this.SeeWhetherStopped();
        yield return new Wait(() => me.World == world && me.IsFree, Patience: traveller.Problem.Length > 0 ? 0 : Wait.Minute);
    }

    private IEnumerable<Wait> OpenBoard()
    {
        const int Tries = 3;
        for (var tries = 0; tries < Tries && !board.IsOpen; tries++)
        {
            // It may look close enough and still be too far away.
            if (!board.IsNear || tries > 0)
            {
                if (!traveller.IsThere)
                    throw new Halt(NoTraveller);
                this.Doing = "On the way to a market board";
                yield return new Wait(() => me.IsFree, Patience: Wait.Minute);
                traveller.GoToBoard();
                yield return new Wait(() => !traveller.IsOnTheWay, "The way to a market board took too long.", 30 * Wait.Minute);
                this.SeeWhetherStopped();
                if (traveller.Problem.Length > 0)
                    throw new Halt($"Did not get to a market board. {traveller.Problem}");
                yield return new Wait(() => me.IsFree && board.IsNear);
            }

            this.Doing = "Opening the market board";
            board.Open();
            yield return new Wait(() => board.IsOpen);
        }

        if (!board.IsOpen)
            throw new Halt("The market board did not open.");
    }

    // Whoever takes over on the way does not want the character to walk off again.
    private void SeeWhetherStopped()
    {
        if (traveller.WasStopped)
            throw new Halt("The trip was stopped on the way.");
    }

    private IEnumerable<Wait> Buy(Purchase what, Goal goal)
    {
        const int Tries = 5;
        var forOne = (double)what.Most / what.Count;
        var refused = new HashSet<ulong>();
        long paid = 0;
        while (!goal.IsDone)
        {
            foreach (var wait in this.LookFor(what.Item))
                yield return wait;
            if (!board.Found(what.Item))
            {
                goal.Note = "The market board did not find it.";
                yield break;
            }

            // A stack can cost more than it is worth to somebody who needs only one.
            var left = goal.Count - goal.Got;
            var best = (board.OffersFor(what.Item) ?? []).Where(offer => !refused.Contains(offer.Id)).MinBy(offer => (double)offer.Total / Math.Min(offer.Quantity, left));
            if (refused.Count == 0)
                learn(what.Item, best == null ? 0 : (uint)Math.Min(uint.MaxValue, Math.Ceiling((double)best.Total / Math.Min(best.Quantity, left))));
            if (best == null || refused.Count >= Tries)
            {
                goal.Note = Together(refused.Count > 0 ? "The game did not sell it." : "Nobody sells one here right now.");
                yield break;
            }

            // What is left of the price for everything until then. So the second one may cost a little more if the first one was cheap.
            var most = (forOne * (goal.Got + Math.Min(best.Quantity, left))) - paid;
            if (best.Total > most + 0.001)
            {
                goal.Note = Together($"It costs {Words.Gil((uint)Math.Min(uint.MaxValue, best.Total))} now. You agreed to {Words.Gil((uint)most)}.");
                yield break;
            }

            this.obstacle = me.Gil < best.Total ? NoMoney : me.Room == 0 ? NoPlace : string.Empty;
            if (this.obstacle.Length > 0)
                yield break;

            this.Doing = "Buying";
            (this.refusal, this.isPaying) = (0, true);
            var before = me.CountOf(what.Item);
            board.Take(best);
            var agreed = false;
            while (true)
            {
                yield return agreed ? new Wait(() => IsOver() || board.Question != null, "The game did not say whether it was bought. Look at your bags before you try again.", 20_000)
                    : new Wait(() => IsOver() || board.Question != null);
                if (IsOver() || board.Question is not { } question)
                    break; // perhaps it did not even ask, because the offer is gone
                report($"The game asks: {question.Text}");
                if (question.Subject == Subject.NoUse)
                {
                    board.Answer(false);
                    goal.Note = "Not bought, because your character can never use it.";
                    this.isPaying = false;
                    yield break;
                }

                if (question.Subject == Subject.Other)
                {
                    if (agreed || LargestNumber(question.Text) != best.Total)
                        throw new Halt("The game asks something else than expected. Please answer it yourself.");
                    agreed = true;
                }

                if (question.WantsTick)
                {
                    board.Tick();
                    yield return new Wait(() => board.Question is not { WantsTick: true }, "The game did not take the tick in its question.");
                    question = question with { WantsTick = false };
                }

                board.Answer(true);
                yield return new Wait(() => board.Question != question, "The game did not take the answer.");
            }

            this.isPaying = false;
            if (me.CountOf(what.Item) > before) // also if something else answered the question
            {
                goal.Got += best.Quantity;
                paid += best.Total;
                goal.Note = $"Bought for {Words.Gil((uint)Math.Min(uint.MaxValue, paid))}";
                yield return Wait.For(1_000);
                continue;
            }

            switch (this.refusal)
            {
                case BagsFull or NoRoom:
                    this.obstacle = NoPlace;
                    yield break;
                case NoGil or TooLittleGil:
                    this.obstacle = NoMoney;
                    yield break;
                case NotAllowed:
                    this.obstacle = "The game does not let this character buy on the market board.";
                    yield break;
                case Unique or OnlyOne:
                    goal.Note = "You can only have one of it.";
                    yield break;
                default:
                    refused.Add(best.Id); // somebody was faster, or it is from the player's own retainer
                    yield return Wait.For(2_000);
                    break;
            }

            bool IsOver() => this.refusal != 0 || me.CountOf(what.Item) > before;
        }

        string Together(string why) => paid == 0 ? why : $"{goal.Got} bought for {Words.Gil((uint)Math.Min(uint.MaxValue, paid))}. {why}";
    }

    private IEnumerable<Wait> LookFor(uint item)
    {
        const int Tries = 3;
        this.Doing = "Looking at what is for sale";
        for (var tries = 0; tries < Tries; tries++)
        {
            if (!board.IsOpen)
                throw new Halt("The market board was closed.");
            board.CloseOffers();
            yield return new Wait(() => !board.ShowsOffers, "The list of offers did not close.");
            yield return Wait.For(tries == 0 ? 800 : 3_000); // the game wants a break between two questions
            board.Search(item);
            yield return new Wait(() => board.Found(item), Patience: 8_000);
            if (!board.Found(item))
                continue;
            board.Choose(item);
            yield return new Wait(() => board.OffersFor(item) is { Count: > 0 }, Patience: 6_000);
            if (board.OffersFor(item) is { Count: > 0 })
                yield break;
        }
    }
}
