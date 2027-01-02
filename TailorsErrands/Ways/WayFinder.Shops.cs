using System;
using System.Collections.Generic;
using System.Linq;
using Lumina.Excel.Sheets;

namespace TailorsErrands.Ways;

/// <summary>What people in shops give for gil, seals and other things.</summary>
public sealed partial class WayFinder
{
    // The one of the Maelstrom, of the Twin Adder and of the Immortal Flames, in the order of the companies. Their seals are items 20, 21 and 22.
    private static readonly uint[] Quartermasters = [1002387, 1002393, 1002390];
    private const uint FirstSeal = 20;

    // Some shops name a currency by its place in a list. The tomestones in there change with patches, the scrips do not.
    private readonly Dictionary<uint, uint> tomestones = [];
    private static readonly Dictionary<uint, uint> Scrips = new() { [2] = 33913, [4] = 33914, [6] = 41784, [7] = 41785 };

    /// <summary>The same offer is often made in many places.</summary>
    /// <param name="Festival">The event it belongs to, 0 for none.</param>
    /// <param name="With">What else comes with it, in words.</param>
    /// <param name="Others">The same as items.</param>
    private sealed record Offer(List<Price> Prices, List<Need> Needs, uint Festival, string With, List<uint> Others)
    {
        public List<Location> Places { get; } = [];

        public string Key => $"{PriceKey} {string.Join(',', this.Needs.Select(need => $"{need.Kind}{need.Id}"))} {this.Festival} {this.With}";

        /// <summary>Whether it is the same, but asks for more than another one.</summary>
        public bool IsWorseThan(Offer other)
            => other != this && this.PriceKey == other.PriceKey && (other.Festival == 0 || other.Festival == this.Festival) && this.With == other.With
                && other.Needs.All(this.Needs.Contains) && (other.Needs.Count < this.Needs.Count || (other.Festival == 0 && this.Festival != 0));

        private string PriceKey => string.Join(',', this.Prices.OrderBy(price => price.Item).Select(price => $"{price.Count}x{price.Item}"));
    }

    private void FindShops()
    {
        foreach (var tomestone in this.game.GetExcelSheet<TomestonesItem>()!.Where(tomestone => tomestone.Tomestones.RowId != 0))
            this.tomestones[tomestone.Tomestones.RowId] = tomestone.Item.RowId;

        foreach (var row in this.game.GetSubrowExcelSheet<GilShopItem>()!.SelectMany(shop => shop))
            this.Add(row.Item.RowId, new Hint(Origin.GilShop, row.RowId, row.SubrowId));
        foreach (var row in this.game.GetSubrowExcelSheet<GCScripShopItem>()!.SelectMany(shop => shop))
            this.Add(row.Item.RowId, new Hint(Origin.Seals, row.RowId, row.SubrowId));
        foreach (var shop in this.game.GetExcelSheet<SpecialShop>()!)
        {
            ushort number = 0;
            foreach (var trade in shop.Item)
            {
                foreach (var received in trade.ReceiveItems)
                    this.Add(received.Item.RowId, new Hint(Origin.SpecialShop, shop.RowId, number));
                number++;
                if (shop.RequiredFestival.RowId != 0 && trade.ItemCosts[0].ItemCost.RowId is var cost && cost > this.lastTrove.Tomestone && this.treasureTrove.Contains(cost))
                    this.lastTrove = (cost, shop.RequiredFestival.RowId);
            }
        }
    }

    private IEnumerable<Way> DescribeShops(Item item, List<Hint> hints)
    {
        var offers = new Dictionary<string, Offer>();
        foreach (var hint in hints)
        {
            if (hint.Origin == Origin.GilShop)
                this.ReadGilShop(item, hint, offers);
            else if (hint.Origin == Origin.SpecialShop)
                this.ReadSpecialShop(item, hint, offers);
        }

        foreach (var offer in offers.Values.Where(offer => !offers.Values.Any(offer.IsWorseThan)))
            yield return this.ToWay(offer);
        foreach (var hint in hints.Where(hint => hint.Origin == Origin.Seals))
            yield return this.DescribeSeals(hint);
    }

    private void ReadGilShop(Item item, Hint hint, Dictionary<string, Offer> offers)
    {
        var shop = this.game.GetExcelSheet<GilShop>()!.GetRow(hint.Source);
        var goods = this.game.GetSubrowExcelSheet<GilShopItem>()!.GetSubrow(hint.Source, hint.Row);
        var needs = new List<Need>();
        if (shop.Quest.RowId != 0)
            needs.Add(this.QuestNeed(shop.Quest.RowId));
        if (goods.AchievementRequired.RowId != 0)
            needs.Add(this.AchievementNeed(goods.AchievementRequired.RowId));

        // With two quests, either of them is enough: they are those of two jobs that wear the same piece.
        var quests = goods.QuestRequired.Select(quest => quest.RowId).Where(quest => quest != 0).ToList();
        foreach (var quest in quests.DefaultIfEmpty(0u))
            this.AddOffer(offers, hint.Source, [new Price(Price.Gil, item.PriceMid)], quest == 0 ? needs : [.. needs, this.QuestNeed(quest)], shop.FestivalId, []);
    }

    private void ReadSpecialShop(Item item, Hint hint, Dictionary<string, Offer> offers)
    {
        var shop = this.game.GetExcelSheet<SpecialShop>()!.GetRow(hint.Source);
        var trade = shop.Item[hint.Row];
        var prices = trade.ItemCosts.Where(cost => cost.CurrencyCost > 0).Select(cost => new Price(this.CurrencyOf(cost.CostType, cost.ItemCost.RowId), cost.CurrencyCost)).ToList();
        if (prices.Any(price => price.Item == 0))
            return; // a currency nobody has any more

        var needs = new List<Need>();
        foreach (var quest in new[] { shop.Quest.RowId, trade.Quest.RowId }.Where(quest => quest != 0).Distinct())
            needs.Add(this.QuestNeed(quest));
        if (trade.AchievementUnlock.RowId != 0)
            needs.Add(this.AchievementNeed(trade.AchievementUnlock.RowId));
        if (shop.RequiredContentFinderCondition.ValueNullable is { ContentLinkType: 1 } duty)
            needs.Add(this.DutyNeed(duty, $"Needs {duty.Name}"));
        var others = trade.ReceiveItems.Where(received => received.Item.RowId != 0 && received.Item.RowId != item.RowId).Select(received => new Price(received.Item.RowId, received.ReceiveCount)).ToList();
        var festival = shop.RequiredFestival.RowId == 0 && prices.Any(price => this.treasureTrove.Contains(price.Item)) ? this.lastTrove.Festival : shop.RequiredFestival.RowId;
        this.AddOffer(offers, hint.Source, prices, needs, festival, others);
    }

    private void AddOffer(Dictionary<string, Offer> offers, uint shop, List<Price> prices, List<Need> needs, uint festival, List<Price> with)
    {
        // Somebody who only comes for an event sells only then.
        var places = this.people.OfShop(shop).GroupBy(place => festival != 0 ? festival : place.Festival, place => place.Place).ToList();
        foreach (var here in places)
            Find(here.Key).Places.AddRange(here);
        if (places.Count == 0 && prices.Count == 0 && needs.Any(need => need.Kind == NeedKind.Achievement))
            Find(festival); // a reward is a reward, even if nobody knows who hands it out. But a shop without a person is closed.

        Offer Find(uint during)
        {
            var offer = new Offer(prices, needs, during, string.Join(", ", with.Select(this.InWords)), with.ConvertAll(other => other.Item));
            return offers.TryGetValue(offer.Key, out var same) ? same : offers[offer.Key] = offer;
        }
    }

    private Way ToWay(Offer offer)
    {
        var places = offer.Places.OrderBy(place => this.people.TroubleOf(place.Territory)).Aggregate(new List<Location>(), (known, place) =>
        {
            if (!known.Any(place.IsNextTo)) // some people are there more than once, for each stage of a story
                known.Add(place);
            return known;
        });
        var from = places.Count > 0 ? $", {places[0].Zone}" : string.Empty;
        var festival = this.EventOf(offer.Festival, offer.Prices);
        var price = string.Join(" + ", offer.Prices.Select(this.InWords));
        var achievement = offer.Needs.FirstOrDefault(need => need.Kind == NeedKind.Achievement);
        var way = offer switch
        {
            { Festival: not 0 } => new Way(WayKind.Event, 61848, festival, festival),
            { Prices: [{ Item: Price.Gil }] } => new Way(WayKind.Vendor, 60412, "Buy it from a vendor", price + from),
            { Prices.Count: > 0 } => new Way(offer.Prices.Any(price => this.pieces.Contains(price.Item)) ? WayKind.Upgrade : WayKind.Exchange, 60935, "Trade for it", price + from),
            _ when achievement != null => new Way(WayKind.Achievement, 60404, "A reward for an achievement", $"Achievement: {this.NameOfAchievement(achievement.Id)}"),
            _ => new Way(WayKind.Vendor, 60412, "Get it for free", places.Count > 0 ? $"Free from {places[0].Person}{from}" : "Free"),
        };
        return way with
        {
            Prices = offer.Prices,
            Needs = offer.Festival == 0 ? offer.Needs : [EventNeed(offer.Festival, festival), .. offer.Needs.Select(need => this.During(offer.Festival, need))],
            Places = places,
            Notes = offer.With.Length > 0 ? [$"Comes with {offer.With}"] : [],
            With = offer.Others,
            Trouble = offer.Prices.Count + offer.Needs.Count,
        };
    }

    private Way DescribeSeals(Hint hint)
    {
        var goods = this.game.GetSubrowExcelSheet<GCScripShopItem>()!.GetSubrow(hint.Source, hint.Row);
        var company = this.game.GetExcelSheet<GCScripShopCategory>()!.GetRow(hint.Source).GrandCompany;
        var seal = FirstSeal + company.RowId - 1;
        var rank = goods.RequiredGrandCompanyRank.RowId;
        var title = company.RowId switch
        {
            1 => this.game.GetExcelSheet<GCRankLimsaMaleText>()!.GetRowOrDefault(rank)?.Singular,
            2 => this.game.GetExcelSheet<GCRankGridaniaMaleText>()!.GetRowOrDefault(rank)?.Singular,
            _ => this.game.GetExcelSheet<GCRankUldahMaleText>()!.GetRowOrDefault(rank)?.Singular,
        };
        return new Way(WayKind.GrandCompany, 61812, $"Grand company: {this.words.Name(company.Value.Name)}", this.words.Amount(this.Items.GetRow(seal), goods.CostGCSeals))
        {
            Prices = [new Price(seal, goods.CostGCSeals)],
            Needs = [new Need(NeedKind.Rank, (100 * company.RowId) + rank, $"Needs the rank {(title is { } name ? this.words.Name(name) : rank)}")],
            Places = this.people.OfPerson(Quartermasters[company.RowId - 1]).Select(place => place.Place).ToList(),
        };
    }

    private uint CurrencyOf(byte type, uint number) => type switch
    {
        2 => this.tomestones.GetValueOrDefault(number),
        3 => Scrips.GetValueOrDefault(number),
        _ => number,
    };

    private Need QuestNeed(uint row)
    {
        if (this.game.GetExcelSheet<Quest>()!.GetRowOrDefault(row) is not { } quest)
            return new Need(NeedKind.Unlock, row, "Has to be unlocked first", "Unlocked"); // the numbers below those of the quests are other things the game keeps track of
        var name = Words.Clean(quest.Name);
        return quest.Festival.RowId != 0
            ? new Need(NeedKind.Quest, row, $"Only if you did the quest {name} back then. {this.EventOf(quest.Festival.RowId)}", $"You did the quest {name}", true)
            : new Need(NeedKind.Quest, row, $"Needs the quest {name}", $"You did the quest {name}");
    }

    private Need DutyNeed(ContentFinderCondition duty, string missing) => new(NeedKind.Duty, duty.Content.RowId, missing) { Quest = this.openers.GetValueOrDefault(duty.Content.RowId).Quest };

    // While an event is on, its quests can still be done.
    private Need During(uint festival, Need need)
        => need is { Kind: NeedKind.Quest, Final: true } && this.game.GetExcelSheet<Quest>()!.GetRow(need.Id) is var quest && quest.Festival.RowId == festival
            ? new Need(NeedKind.Quest, need.Id, $"Needs the quest {Words.Clean(quest.Name)}", need.Met) : need;

    private Need AchievementNeed(uint row)
    {
        var name = this.NameOfAchievement(row);
        return new Need(NeedKind.Achievement, row, $"Needs the achievement {name}", $"You have the achievement {name}");
    }

    private string NameOfAchievement(uint row) => Words.Clean(this.game.GetExcelSheet<Achievement>()!.GetRow(row).Name);

    /// <param name="name">With the word event in front of it, see EventOf.</param>
    private static Need EventNeed(uint festival, string name) => new(NeedKind.Event, festival, $"Only during {name[..1].ToLowerInvariant()}{name[1..]}".Replace("event: ", "the event ", StringComparison.Ordinal), "The event is on right now", true);
}
