using System;
using System.Collections.Generic;
using System.Linq;
using Lumina.Excel.Sheets;

namespace TailorsErrands.Ways;

/// <summary>What is made, and what is given for quests, achievements and the like.</summary>
public sealed partial class WayFinder
{
    private const uint FirstCrafter = 8; // row in ClassJob for the first row in CraftType
    private const ushort OneOfSeveral = 1, ForJob = 2; // kinds of rewards of a quest

    // The clothes for two people who marry, which the game hands out by script: rows in Item, and the quest it starts with. Each comes in three versions, one for each plan.
    private const uint FirstForWedding = 8669, LastForWedding = 8692, Wedding = 67114;
    private static readonly string[] Plans = ["the standard plan, which is free", "the gold plan, which costs real money", "the platinum plan, which costs real money"];

    private readonly Dictionary<uint, string> events = [];

    // The Moogle Treasure Trove asks for tomestones that are only there for it. Its last time has a number, but no name in the list, and some of its shops have neither.
    private readonly HashSet<uint> treasureTrove = [];
    private (uint Tomestone, uint Festival) lastTrove;

    // The quest that opens a duty, by its row in InstanceContent.
    private readonly Dictionary<uint, (int Rank, uint Quest)> openers = [];

    private void FindRewards()
    {
        foreach (var recipe in this.game.GetExcelSheet<Recipe>()!)
            this.Add(recipe.ItemResult.RowId, new Hint(Origin.Recipe, recipe.RowId));
        foreach (var achievement in this.game.GetExcelSheet<Achievement>()!)
            this.Add(achievement.Item.RowId, new Hint(Origin.Achievement, achievement.RowId));

        var byJob = this.game.GetSubrowExcelSheet<QuestClassJobReward>()!;
        foreach (var quest in this.game.GetExcelSheet<Quest>()!)
        {
            if (quest.Festival.RowId != 0 && quest.JournalGenre.ValueNullable is { } genre)
                this.events.TryAdd(quest.Festival.RowId, this.words.Event(genre.Name));
            if (quest.Name.ByteLength == 0)
                continue; // not in the game any more
            this.FindOpened(quest);
            foreach (var reward in quest.Reward.Where(reward => reward.RowId != 0))
            {
                if (reward.Is<Item>())
                    this.Add(reward.RowId, new Hint(Origin.Quest, quest.RowId));
                else if (reward.IsSubrow<QuestClassJobReward>() && byJob.TryGetRow(reward.RowId, out var rows))
                {
                    foreach (var item in rows.SelectMany(row => row.RewardItem))
                        this.Add(item.RowId, new Hint(Origin.Quest, quest.RowId, ForJob));
                }
            }

            foreach (var reward in quest.OptionalItemReward)
                this.Add(reward.RowId, new Hint(Origin.Quest, quest.RowId, OneOfSeveral));
        }

        // Many leves share the same rewards.
        var rewards = new Dictionary<uint, List<uint>>();
        foreach (var leve in this.game.GetExcelSheet<Leve>()!.Where(leve => leve.Name.ByteLength > 0 && leve.LeveRewardItem.IsValid))
        {
            if (!rewards.TryGetValue(leve.LeveRewardItem.RowId, out var items))
                rewards[leve.LeveRewardItem.RowId] = items = [.. leve.LeveRewardItem.Value.LeveRewardItemGroup.SelectMany(group => group.ValueNullable?.Item.Select(item => item.RowId) ?? []).Distinct()];
            foreach (var item in items)
                this.Add(item, new Hint(Origin.Levequest, leve.RowId));
        }

        foreach (var series in this.game.GetExcelSheet<PvPSeries>()!)
        {
            for (var level = 0; level < series.LevelRewards.Count; level++)
            {
                foreach (var item in series.LevelRewards[level].LevelRewardItem)
                    this.Add(item.RowId, new Hint(Origin.Series, series.RowId, (ushort)level));
            }
        }
    }

    // Few quests say in their own column which duty they open. Others name it in their script, and so do some later ones about the same duty.
    private void FindOpened(Quest quest)
    {
        const int Column = 1000;
        Add(quest.InstanceContentUnlock.RowId, -Column);
        foreach (var line in quest.QuestParams)
        {
            if (line.ScriptArg != 0 && line.ScriptInstruction.Data.Span.StartsWith("INSTANCEDUNGEON"u8))
                Add(line.ScriptArg, quest.ClassJobLevel[0]);
        }

        void Add(uint duty, int rank)
        {
            if (duty != 0 && (!this.openers.TryGetValue(duty, out var known) || rank < known.Rank))
                this.openers[duty] = (rank, quest.RowId);
        }
    }

    /// <summary>What a quest is called, and where it starts. The place is null if that is not known.</summary>
    public (string Name, Location? Place) AboutQuest(uint row)
        => this.game.GetExcelSheet<Quest>()!.GetRowOrDefault(row) is { } quest ? (Words.Clean(quest.Name), this.StartOf(quest).FirstOrDefault()) : (string.Empty, null);

    /// <summary>What is left to do for a quest that is not done yet: how many quests with this one, and the first of them.</summary>
    public (int Count, uint First) QuestsLeft(uint quest, Func<uint, bool> isDone)
    {
        const byte OneIsEnough = 2;
        var quests = this.game.GetExcelSheet<Quest>()!;
        var left = new HashSet<uint>();
        var first = quest;
        var found = false;
        var open = new Stack<uint>([quest]);
        while (open.TryPop(out var row))
        {
            if (!left.Add(row) || quests.GetRowOrDefault(row) is not { } one)
                continue;
            var before = one.PreviousQuest.Select(previous => previous.RowId).Where(previous => quests.GetRowOrDefault(previous) is { Name.ByteLength: > 0 }).ToList();
            if (one.PreviousQuestJoin == OneIsEnough && before.Count > 0)
                before = before.Any(isDone) ? [] : before[..1];
            before.RemoveAll(previous => isDone(previous));
            if (before.Count == 0 && !found)
                (first, found) = (row, true); // the start of the branch it went back on first
            before.ForEach(open.Push);
        }

        return (left.Count, first);
    }

    private IEnumerable<Way> DescribeRewards(Item item, List<Hint> hints)
    {
        foreach (var hint in hints)
        {
            switch (hint.Origin)
            {
                case Origin.Recipe:
                    yield return this.DescribeRecipe(this.game.GetExcelSheet<Recipe>()!.GetRow(hint.Source));
                    break;
                case Origin.Quest:
                    yield return this.DescribeQuest(item, this.game.GetExcelSheet<Quest>()!.GetRow(hint.Source), hint.Row);
                    break;
                case Origin.Achievement:
                    var achievement = this.game.GetExcelSheet<Achievement>()!.GetRow(hint.Source);
                    var title = $"Achievement: {this.NameOfAchievement(achievement.RowId)}";
                    yield return new Way(WayKind.Achievement, 60404, title, title) { Notes = [Words.Clean(achievement.Description)], Achievement = achievement.RowId };
                    break;
                case Origin.Series:
                    yield return new Way(WayKind.PvpSeries, 61806, $"PvP series {hint.Source}, level {hint.Row}", $"PvP series {hint.Source}")
                    {
                        Needs = [new Need(NeedKind.Series, hint.Source, $"Only during PvP series {hint.Source}", "That series is on right now", true)],
                    };
                    break;
            }
        }

        var leves = hints.Where(hint => hint.Origin == Origin.Levequest).Select(hint => this.game.GetExcelSheet<Leve>()!.GetRow(hint.Source)).OrderBy(leve => leve.ClassJobLevel).ToList();
        if (leves.Count > 0)
            yield return this.DescribeLeves(leves);

        if (item.RowId is >= FirstForWedding and <= LastForWedding)
        {
            var plan = (item.RowId - FirstForWedding) % 3;
            yield return new Way(WayKind.Quest, 71221, "The Ceremony of Eternal Bonding", "Ceremony of Eternal Bonding")
            {
                Notes = [$"For two who marry, with {Plans[plan]}"],
                IsPaid = plan > 0,
                Needs = [this.QuestNeed(Wedding)],
                Quest = Wedding,
                Places = this.StartOf(this.game.GetExcelSheet<Quest>()!.GetRow(Wedding)),
            };
        }
    }

    private Location[] StartOf(Quest quest)
    {
        var giver = quest.IssuerStart.Is<ENpcResident>() ? this.words.Name(quest.IssuerStart.GetValueOrDefault<ENpcResident>()?.Singular ?? default) : string.Empty;
        return quest.IssuerLocation.ValueNullable is { } at && this.people.Locate(at.Territory.RowId, at.Map.RowId, at.X, at.Z, giver) is { } place ? [place] : [];
    }

    private Way DescribeRecipe(Recipe recipe)
    {
        var job = this.game.GetExcelSheet<ClassJob>()!.GetRow(FirstCrafter + recipe.CraftType.RowId);
        var name = Words.First(job.Name.ToString());
        var level = recipe.RecipeLevelTable.Value;
        var text = $"{name}, level {level.ClassJobLevel}{(level.Stars == 0 ? "" : level.Stars == 1 ? ", 1 star" : $", {level.Stars} stars")}";
        var needs = new List<Need> { new(NeedKind.Level, (1000 * (uint)job.ExpArrayIndex) + level.ClassJobLevel, $"Needs {name} level {level.ClassJobLevel}") };
        if (recipe.SecretRecipeBook.RowId != 0)
            needs.Add(new Need(NeedKind.Book, recipe.SecretRecipeBook.RowId, $"Needs {recipe.SecretRecipeBook.Value.Name}", $"You know {recipe.SecretRecipeBook.Value.Name}"));
        if (recipe.Quest.RowId != 0)
            needs.Add(this.QuestNeed(recipe.Quest.RowId));
        return new Way(WayKind.Craft, 62100 + job.RowId, $"Craft it: {text}", $"Craft: {text}")
        {
            Notes = recipe.IsSpecializationRequired ? ["Only for specialists"] : recipe.IsExpert ? ["An expert recipe"] : [],
            Prices = [.. recipe.Ingredient.Zip(recipe.AmountIngredient, (item, amount) => new Price(item.RowId, amount)).Where(price => price.Item is not (0 or uint.MaxValue) && price.Count > 0)],
            Materials = true,
            Needs = needs,
            Recipe = recipe.RowId,
            Trouble = level.ClassJobLevel + (10 * level.Stars),
        };
    }

    private Way DescribeQuest(Item item, Quest quest, ushort kind)
    {
        var name = Words.Clean(quest.Name);
        var genre = quest.JournalGenre.ValueNullable?.Name.ToString() ?? string.Empty;
        var level = quest.ClassJobLevel[0];
        var notes = new List<string> { level < 2 ? genre : $"Level {level}{(genre.Length > 0 ? $", {genre}" : "")}" };
        var prices = new List<Price>();
        if (kind == OneOfSeveral)
            notes.Add("You choose one of its rewards");
        else if (kind == ForJob)
        {
            // One reward for each job, and some want the step before in return.
            var rows = quest.Reward.Where(reward => reward.IsSubrow<QuestClassJobReward>()).SelectMany(reward => this.game.GetSubrowExcelSheet<QuestClassJobReward>()!.GetRowOrDefault(reward.RowId) ?? default(IEnumerable<QuestClassJobReward>) ?? []);
            var row = rows.First(row => row.RewardItem.Any(reward => reward.RowId == item.RowId));
            if (row.ClassJobCategory.ValueNullable is { } jobs && jobs.Name.ByteLength > 0)
                notes.Add($"For {jobs.Name}");
            prices.AddRange(row.RequiredItem.Zip(row.RequiredAmount, (required, amount) => new Price(required.RowId, amount)).Where(price => price.Item != 0 && price.Count > 0));
        }

        var once = new Need(NeedKind.QuestOpen, quest.RowId, "You did this quest already", string.Empty, true);
        var festival = quest.Festival.RowId;
        var title = festival != 0 ? this.EventOf(festival) : $"Quest: {name}";
        return new Way(festival != 0 ? WayKind.Event : WayKind.Quest, festival != 0 ? 61848u : 71221u, title, title)
        {
            Notes = festival != 0 ? [$"For the quest {name}"] : notes,
            Prices = prices,
            Needs = [.. festival != 0 ? [EventNeed(festival, title)] : (Need[])[], .. quest.IsRepeatable ? [] : (Need[])[once]],
            Places = this.StartOf(quest),
            Quest = quest.RowId,
            Trouble = level,
        };
    }

    private Way DescribeLeves(List<Leve> leves)
    {
        var first = leves[0];
        var place = first.LevelLevemete.ValueNullable is { } at ? this.people.Locate(at.Territory.RowId, at.Map.RowId, at.X, at.Z, string.Empty) : null;
        return new Way(WayKind.Levequest, 61811, $"Levequest: {first.Name}", $"Levequest: {first.Name}")
        {
            Notes = [$"Level {first.ClassJobLevel}. One of several possible rewards", .. leves.Count == 1 ? [] : (string[])[$"Also: {AndMore(leves.Skip(1).Select(leve => leve.Name.ToString()).Distinct())}"]],
            Places = place == null ? [] : [place],
            Trouble = first.ClassJobLevel,
        };
    }

    // Only for what nothing else is known about: the steps of relic weapons and tools are handed out by people with a script of their own.
    private IEnumerable<Way> DescribeRelic(Item item)
    {
        foreach (var (_, quest, before) in this.supplement.Relics.Where(relic => relic.Item == item.RowId))
        {
            var name = this.game.GetExcelSheet<Quest>()!.GetRowOrDefault(quest) is { } known ? Words.Clean(known.Name) : string.Empty;
            var title = before != 0 ? $"The next step of {this.NameOf(before)}" : name.Length > 0 ? $"Relic: {name}" : "The first step of a relic";
            yield return new Way(WayKind.Relic, 71221, title, title)
            {
                Notes = before != 0 && name.Length > 0 ? [$"The quest is {name}"] : [],
                Prices = before != 0 ? [new Price(before, 1)] : [],
            };
        }
    }

    private string EventOf(uint festival, IEnumerable<Price>? prices = null)
        => prices?.Any(price => this.treasureTrove.Contains(price.Item)) == true ? "Event: Moogle Treasure Trove"
            : (this.supplement.Festivals.GetValueOrDefault(festival) ?? this.events.GetValueOrDefault(festival)) is { } name ? $"Event: {name}" : "A special event";

    // The first ones, and how many there are besides those.
    private static string AndMore(IEnumerable<string> names, int shown = 3)
    {
        var all = names.ToList();
        return all.Count <= shown + 1 ? string.Join(", ", all) : $"{string.Join(", ", all.Take(shown))} and {all.Count - shown} more";
    }
}
