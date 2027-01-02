using System;
using System.Collections.Generic;
using System.Linq;
using TailorsErrands.Automation;
using TailorsErrands.Ways;

/// <summary>Stands in for Knightshopper. Each order takes two moments.</summary>
internal sealed class PretendShopper(PretendAdventurer me) : IShopHelper
{
    private int step;
    private (uint Item, uint Total) order;

    public List<string> Clicks { get; } = [];

    /// <summary>What nobody has, as far as it knows.</summary>
    public HashSet<uint> Unknown { get; } = [];

    /// <summary>It goes there, but comes back without these.</summary>
    public Dictionary<uint, string> Failures { get; } = [];

    /// <summary>What it says instead of taking an order.</summary>
    public string Refusal { get; set; } = string.Empty;

    public bool IsThere { get; set; } = true;

    public string Obstacle { get; set; } = string.Empty;

    public bool IsBusy => this.step > 0;

    public string Problem { get; private set; } = string.Empty;

    public Order Buy(Purse purse, uint item, uint total, uint person)
    {
        this.Clicks.Add($"{total}x{item} for {purse} from {person}");
        this.Problem = this.Refusal;
        if (this.Refusal.Length > 0)
            return Order.Refused;
        if (this.Unknown.Contains(item))
            return Order.NotThere;
        (this.step, this.order) = (1, (item, total));
        return Order.Begun;
    }

    public void Stop()
    {
        this.Clicks.Add("stop");
        this.step = 0;
    }

    public void Tick()
    {
        if (this.step == 0 || ++this.step < 4)
            return;
        this.step = 0;
        this.Problem = this.Failures.GetValueOrDefault(this.order.Item, string.Empty);
        if (this.Problem.Length == 0)
            me.Bags[this.order.Item] = this.order.Total;
    }
}

/// <summary>Stands in for Questionable. Each quest takes a few moments, with a break in the middle.</summary>
internal sealed class PretendQuests(PretendAdventurer me) : IQuestHelper
{
    private int step;
    private uint quest;

    public List<string> Clicks { get; } = [];

    /// <summary>Quests that are left, the first one first.</summary>
    public List<uint> Left { get; } = [];

    /// <summary>What a quest gives.</summary>
    public Dictionary<uint, uint> Rewards { get; } = [];

    public HashSet<uint> Unknown { get; } = [];

    /// <summary>It gives up in these, and says why.</summary>
    public Dictionary<uint, string> Failures { get; } = [];

    /// <summary>It does not begin with these, and says why.</summary>
    public Dictionary<uint, string> Locked { get; } = [];

    /// <summary>It does nothing any more after it began.</summary>
    public bool IsStuck { get; set; }

    public bool IsThere { get; set; } = true;

    public string Obstacle { get; set; } = string.Empty;

    public bool IsBusy => this.step is > 0 and not 3; // for a moment it looks as if it had nothing to do

    public string Problem { get; private set; } = string.Empty;

    public bool NeedsPlayer { get; set; }

    public QuestLine? Line => this.Left.Count == 0 ? null : new QuestLine(this.Left.Count, this.Left[0], $"Quest {this.Left[0]}", null);

    public bool KnowsWay(uint quest) => !this.Unknown.Contains(quest);

    public bool Start(uint quest)
    {
        this.Clicks.Add($"start {quest}");
        if (this.Locked.ContainsKey(quest))
            return false;
        (this.quest, this.step, this.Problem) = (quest, 1, string.Empty);
        return true;
    }

    public string WhyNot(uint quest) => this.Locked.GetValueOrDefault(quest, string.Empty);

    public void Stop()
    {
        this.Clicks.Add("stop");
        this.step = 0;
    }

    public void Tick()
    {
        if (this.step == 0 || (this.step == 3 && this.IsStuck) || ++this.step < 6)
            return;
        this.step = 0;
        if (this.Failures.TryGetValue(this.quest, out var why))
        {
            this.Problem = why;
            return;
        }

        this.Problem = "Finished"; // it says so after every quest
        this.Left.Remove(this.quest);
        if (this.Rewards.TryGetValue(this.quest, out var reward))
            me.Bags[reward] = me.CountOf(reward) + 1;
    }
}
