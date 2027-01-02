using System;
using System.Collections.Generic;
using System.Linq;
using Lumina.Excel.Sheets;

namespace TailorsErrands.Ways;

/// <summary>What drops, and what comes inside of something else.</summary>
public sealed partial class WayFinder
{
    // Coffers in the field have names in the list: the kind of coffer, then its colour. With the zone, and what the player has to look for.
    private static readonly Dictionary<string, (uint Zone, string What)> Fields = new()
    {
        ["Pagos"] = (763, "coffers of the happy bunny"),
        ["Pyros"] = (795, "coffers of the happy bunny"),
        ["Hydatos"] = (827, "coffers of the happy bunny"),
        ["OccultTreasure"] = (1252, "treasure coffers"),
        ["OccultPot"] = (1252, "coffers of the magic pot"),
        ["OccultGoldenCoffer"] = (1252, "golden coffers"),
        ["OccultNorthHornTreasure"] = (1346, "treasure coffers"),
        ["OccultNorthHornPot"] = (1346, "coffers of the magic pot"),
        ["OccultNorthHornGoldenCoffer"] = (1346, "golden coffers"),
    };

    // Where sacks and lockboxes are from, by the numbers of the list: rows in DeepDungeon, then zones.
    private static readonly Dictionary<uint, uint> DeepDungeons = new() { [8] = 1, [9] = 2, [10] = 3, [17] = 4 };
    private static readonly Dictionary<uint, uint> Zones = new() { [11] = 732, [12] = 763, [13] = 795, [14] = 827, [15] = 920, [16] = 732, [18] = 1310, [19] = 1319 };

    private const uint TreasureHunt = 9, DeepDungeonFloors = 21; // rows in ContentType
    private const uint OpensSet = 29153, Opens = 4647; // rows in Action, for coffers. The second one is for sets too, but most of its coffers go by the job.

    // Rows in ContentUICategory.
    private static readonly HashSet<uint> Extreme = [19, 20, 22, 33, 39, 47], Savage = [12, 13, 17, 35, 41, 49], Alliance = [14, 15, 18, 36, 42, 50];

    // What is usual for a piece, in percent, where the list does not know it.
    private const float UsualInDuty = 8, UsualForCoffer = 20, UsualInCoffer = 2.5f, UsualInField = 1.5f, UsualInSack = 1, UsualOnVenture = 5;

    private IEnumerable<Way> DescribeDrops(Item item, List<Hint> hints, bool withContainers)
    {
        var drops = hints.Where(hint => hint.Origin == Origin.Drop).Select(hint => this.supplement.Drops[(int)hint.Source]).ToLookup(drop => drop.Kind);
        foreach (var drop in drops[DropKind.Duty])
        {
            if (this.DescribeDuty(drop) is { } way)
                yield return way;
        }

        if (drops[DropKind.Coffers].Any())
        {
            var coffers = drops[DropKind.Coffers].OrderByDescending(drop => drop.Chance).ToList();
            yield return new Way(WayKind.Treasure, 61808, "Treasure coffers in the open", $"Treasure coffers, {ZoneOf(coffers[0].Source)}")
            {
                Notes = [AndMore(coffers.Select(drop => $"{ZoneOf(drop.Source)}{(drop.Chance > 0 ? $" ({Short(drop.Chance)})" : "")}"))],
                Chance = ChanceOf(coffers[0], UsualInCoffer),
            };
        }

        foreach (var kind in drops[DropKind.Field].GroupBy(drop => drop.Name.Split(' ')[0]))
        {
            var (zone, what) = Fields[kind.Key];
            var colours = kind.OrderByDescending(drop => drop.Chance).Select(drop => $"{drop.Name.Split(' ')[1].ToLowerInvariant()} {Short(drop.Chance)}");
            yield return new Way(WayKind.FieldOperation, zone < 1000 ? 61833u : 61851u, $"{ZoneOf(zone)}: {what}", $"{ZoneOf(zone)}, {what}")
            {
                Notes = [$"Chance about: {string.Join(", ", colours)}"],
                Chance = kind.Max(drop => ChanceOf(drop, UsualInField)),
                Trouble = 100 - kind.Max(drop => drop.Chance),
            };
        }

        foreach (var drop in drops[DropKind.Fate])
        {
            if (this.game.GetExcelSheet<Fate>()!.GetRowOrDefault(drop.Source) is { } fate)
                yield return new Way(WayKind.Fate, 61809, $"FATE: {fate.Name}", $"FATE: {fate.Name}") { Notes = [$"Level {fate.ClassJobLevel}{(drop.Chance > 0 ? $". {Words.Chance(drop.Chance)}" : "")}"], Chance = ChanceOf(drop, 100) };
        }

        if (drops[DropKind.Monster].Any())
        {
            var monsters = drops[DropKind.Monster].Select(drop => this.words.Name(this.game.GetExcelSheet<BNpcName>()!.GetRow(drop.Source).Singular)).Distinct().ToList();
            yield return new Way(WayKind.Monster, 61809, "Some monsters drop it", $"Dropped by {monsters[0]}") { Notes = [AndMore(monsters)] };
        }

        foreach (var drop in drops[DropKind.Venture])
        {
            var venture = this.game.GetExcelSheet<RetainerTaskRandom>()!.GetRow(drop.Source).Name;
            yield return new Way(WayKind.Venture, 61818, $"Retainer venture: {venture}", $"Retainer venture: {venture}") { Notes = [drop.Chance > 0 ? Words.Chance(drop.Chance) : "Very rare"], Chance = ChanceOf(drop, UsualOnVenture), Trouble = 100 - drop.Chance };
        }

        if (drops[DropKind.Voyage].Any())
        {
            var sectors = drops[DropKind.Voyage].Select(drop => Words.First(this.game.GetExcelSheet<SubmarineExploration>()!.GetRow(drop.Source).Destination.ToString())).ToList();
            yield return new Way(WayKind.Voyage, 61821, "Submersible voyages of your free company", $"Submersible voyage: {sectors[0]}") { Notes = [AndMore(sectors, 2)] };
        }

        foreach (var drop in drops[DropKind.Place])
            yield return this.DescribePlace(drop.Source);

        if (!withContainers)
            yield break;
        foreach (var way in this.DescribeContainers(drops[DropKind.Container]))
            yield return way;

        string ZoneOf(uint zone) => this.game.GetExcelSheet<TerritoryType>()!.GetRow(zone).PlaceName.Value.Name.ToString();
    }

    private Way? DescribeDuty(Drop drop)
    {
        if (this.game.GetExcelSheet<ContentFinderCondition>()!.GetRowOrDefault(drop.Source) is not { Name.ByteLength: > 0 } duty)
            return null;
        var chance = drop.Chance;
        var likely = ChanceOf(drop, this.pieces.Contains(drop.Item) ? UsualInDuty : this.contents.Contains(drop.Item) ? UsualForCoffer : 100); // tokens are there each time
        var name = Words.First(duty.Name.ToString());
        if (duty.ContentType.RowId == TreasureHunt) // found with a map, not in the Duty Finder
            return new Way(WayKind.Treasure, duty.ContentType.Value.Icon, $"Treasure hunt: {name}", $"Treasure hunt: {name}") { Notes = chance > 0 ? [Words.Chance(chance)] : [], Chance = likely, Trouble = 100 - chance };
        return new Way(duty.ContentType.RowId == DeepDungeonFloors ? WayKind.DeepDungeon : WayKind.Duty, duty.ContentType.Value.Icon, name, $"{name}, level {duty.ClassJobLevelRequired}")
        {
            Notes = [$"{this.words.One(duty.ContentType.Value.Name)}, level {duty.ClassJobLevelRequired}{(chance > 0 ? $". {Words.Chance(chance)}" : "")}"],
            Needs = duty.ContentLinkType == 1 ? [this.DutyNeed(duty, "You have not unlocked it yet")] : [],
            Duty = duty.IsInDutyFinder || duty.HighEndDuty ? drop.Source : 0,
            Chance = likely,
            Challenge = ChallengeOf(duty),
            Level = duty.ClassJobLevelRequired,
            Unrestricted = duty.AllowUndersized,
            Trouble = (chance > 0 ? 100 - chance : 70) + (duty.ClassJobLevelRequired / 10f),
        };
    }

    private static Challenge ChallengeOf(ContentFinderCondition duty) => (duty.ContentType.RowId, duty.ContentUICategory.RowId) switch
    {
        (4, var list) => Extreme.Contains(list) || duty.HighEndDuty ? Challenge.Extreme : Challenge.Trial,
        (5, var list) => Savage.Contains(list) || duty.HighEndDuty ? Challenge.Savage : Alliance.Contains(list) ? Challenge.Alliance : Challenge.Raid,
        (28, _) => Challenge.Ultimate,
        (30, _) => Challenge.Variant,
        (37, _) => Challenge.Chaotic,
        _ => Challenge.Dungeon,
    };

    // Some are there more than once in each try.
    private static float ChanceOf(Drop drop, float usual) => drop.Chance > 0 ? Math.Min(drop.Chance, 100) : usual;

    private Way DescribePlace(uint place)
    {
        var deep = DeepDungeons.TryGetValue(place, out var dungeon);
        var name = Words.First(deep ? this.game.GetExcelSheet<DeepDungeon>()!.GetRow(dungeon).Name.ToString() : this.game.GetExcelSheet<TerritoryType>()!.GetRow(Zones[place]).PlaceName.Value.Name.ToString());
        return new Way(deep ? WayKind.DeepDungeon : WayKind.FieldOperation, deep ? 61824u : place switch { 15 => 61838u, 18 or 19 => 61847u, _ => 61833u }, name, name);
    }

    private IEnumerable<Way> DescribeContainers(IEnumerable<Drop> drops)
    {
        // Sacks and lockboxes only come from one place, so that place is the way.
        var containers = drops.ToLookup(drop => this.supplement.SackPlaces.GetValueOrDefault(drop.Source));
        foreach (var place in containers.Where(place => place.Key != 0))
        {
            var sacks = place.OrderByDescending(drop => drop.Chance).Select(drop => $"{this.NameOf(drop.Source)}{(drop.Chance > 0 ? $" ({Short(drop.Chance)})" : "")}");
            yield return this.DescribePlace(place.Key) with { Notes = [$"Comes in: {AndMore(sacks)}"], Chance = place.Max(drop => ChanceOf(drop, UsualInSack)), Trouble = 100 - place.Max(drop => drop.Chance) };
        }

        foreach (var drop in containers[0].OrderByDescending(drop => drop.Chance))
        {
            var container = this.Items.GetRow(drop.Source);
            var ways = this.Describe(drop.Source, false).OrderBy(way => way.Kind).ThenBy(way => way.Trouble).ToList();
            if (container.Name.ByteLength == 0 || (ways.Count == 0 && this.supplement.Gone.Contains(drop.Source)))
                continue;
            var name = this.NameOf(drop.Source);
            var isSet = this.IsSet(container);
            var isSure = drop.Chance is 0 or >= 99.5f;
            yield return new Way(ways.Count > 0 ? ways[0].Kind : WayKind.Unknown, container.Icon, $"Comes in: {name}", $"In {name}")
            {
                Notes =
                [
                    .. isSure ? (string[])[] : [Words.Chance(drop.Chance)],
                    .. isSure && !isSet && container.ItemAction.ValueNullable?.Action.RowId == Opens ? ["What is in it goes by the job you are on when you open it"] : (string[])[],
                    .. ways.Count == 0 ? ["How to get that is not known"] : (string[])[],
                ],
                Container = drop.Source,
                Inner = ways,
                With = isSet ? [.. this.contents[drop.Source].Where(other => other != drop.Item)] : [],
                Chance = ChanceOf(drop, 100),
                Trouble = 50 + (ways.Count > 0 ? ways[0].Trouble : 100) - (drop.Chance / 10), // what is not inside of something is easier
            };
        }
    }

    // Those with a whole set have something for each place on the body, and the others many versions for the same one.
    private bool IsSet(Item container)
        => container.ItemAction.ValueNullable?.Action.RowId is OpensSet or Opens && this.contents[container.RowId].ToList() is var inside && inside.Select(piece => this.Items.GetRow(piece).EquipSlotCategory.RowId).Distinct().Count() * 2 > inside.Count;

    private static string Short(float chance) => chance >= 1 ? $"{chance:0}%" : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{chance:0.##}%");
}
