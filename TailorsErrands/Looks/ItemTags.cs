using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace TailorsErrands.Looks;

/// <summary>What makes a piece special to get.</summary>
/// <param name="OnlineStore">Sold for real money.</param>
/// <param name="Event">The event it belongs to, in the language of the game. Empty if the game does not name it, null if there is none.</param>
/// <param name="Seasonal">Whether that is one of the yearly events, not a special one such as a collaboration.</param>
public readonly record struct Tags(bool OnlineStore, string? Event, bool Seasonal);

/// <summary>
/// Knows which items come from events and from the online store. The events are read from the game. The store is not in the game data, so that list
/// comes from LuminaSupplemental, see tools/make_data.py.
/// </summary>
public sealed class ItemTags
{
    private const uint Mgp = 29;
    private const uint SeasonalEvents = 97; // row in JournalCategory, tools/Checks tests it
    private const uint UnlocksAccessory = 20086;
    private const uint UnlocksFacewear = 37312;

    private readonly HashSet<uint> store;
    private readonly Dictionary<uint, (string Name, bool Seasonal)> events = [];
    private readonly Dictionary<(PieceKind Kind, uint Id), uint> unlockedBy = [];

    public ItemTags(
        ExcelSheet<Item> englishItems, ExcelSheet<Quest> quests, ExcelSheet<GilShop> gilShops, SubrowExcelSheet<GilShopItem> gilShopItems,
        ExcelSheet<SpecialShop> specialShops, ExcelSheet<Glasses> glasses)
    {
        this.store = ReadStore();

        // 1. Rewards of event quests.
        var festivals = new Dictionary<uint, (string Name, bool Seasonal)>();
        foreach (var quest in quests)
        {
            if (quest.Festival.RowId == 0)
                continue;
            var name = EventOf(quest);
            festivals.TryAdd(quest.Festival.RowId, name);
            foreach (var reward in quest.Reward.Select(reward => reward.RowId).Concat(quest.OptionalItemReward.Select(reward => reward.RowId)))
                this.Add(reward, name);
        }

        // 2. The Calamity Salvager sells them again to those who did the quest. Things from events without a quest are in the same lists.
        // 3. Shops that are only there during an event. They also sell things that are always for sale elsewhere.
        var eventShops = new List<(uint Item, (string Name, bool Seasonal) Event)>();
        var alwaysSold = new HashSet<uint>();
        foreach (var shop in gilShops)
        {
            if (!gilShopItems.TryGetRow(shop.RowId, out var rows))
                continue;
            var needed = rows.Select(row => row.QuestRequired.Select(quest => quest.ValueNullable).FirstOrDefault(quest => quest is { Festival.RowId: not 0 })).ToList();
            var usual = needed.Where(quest => quest != null).Select(quest => EventOf(quest!.Value)).GroupBy(name => name).MaxBy(group => group.Count())?.Key;
            for (var i = 0; i < rows.Count; i++)
            {
                var item = rows[i].Item.RowId;
                if (usual is { } name)
                    this.Add(item, needed[i] is { } quest ? EventOf(quest) : name);
                else if (shop.FestivalId != 0)
                    eventShops.Add((item, festivals.GetValueOrDefault(shop.FestivalId, (string.Empty, false))));
                else
                    alwaysSold.Add(item);
            }
        }

        // The Moogle Treasure Trove (irregular tomestones) and the prizes for MGP are things from elsewhere.
        var treasureTrove = englishItems.Where(item => item.Name.ToString().StartsWith("Irregular Tomestone", StringComparison.Ordinal)).Select(item => item.RowId).ToHashSet();
        foreach (var shop in specialShops)
        {
            foreach (var trade in shop.Item)
            {
                var costs = trade.ItemCosts.Select(cost => cost.ItemCost.RowId).ToList();
                foreach (var item in trade.ReceiveItems.Select(received => received.Item.RowId))
                {
                    if (shop.RequiredFestival.RowId == 0)
                        alwaysSold.Add(item);
                    else if (!costs.Contains(Mgp) && !costs.Any(treasureTrove.Contains))
                        eventShops.Add((item, festivals.GetValueOrDefault(shop.RequiredFestival.RowId, (string.Empty, false))));
                }
            }
        }

        foreach (var (item, name) in eventShops.Where(entry => !alwaysSold.Contains(entry.Item)))
            this.Add(item, name);

        // Facewear and fashion accessories are unlocked by using an item, and that item is what is sold or given.
        var styles = new Dictionary<uint, uint>();
        foreach (var item in englishItems)
        {
            if (item.ItemAction.ValueNullable is not { } use)
                continue;
            if (use.Action.RowId == UnlocksAccessory)
                this.unlockedBy.TryAdd((PieceKind.FashionAccessory, use.Data[0]), item.RowId);
            else if (use.Action.RowId == UnlocksFacewear)
                styles.TryAdd(glasses.GetRow(item.AdditionalData.RowId).Style.RowId, item.RowId);
        }

        // The item names the first colour of a style and unlocks all of them.
        foreach (var pair in glasses)
        {
            if (pair.Name.ByteLength > 0 && styles.TryGetValue(pair.Style.RowId, out var item))
                this.unlockedBy.Add((PieceKind.Facewear, pair.RowId), item);
        }

        static (string Name, bool Seasonal) EventOf(Quest quest)
            => quest.JournalGenre.ValueNullable is { } genre ? (genre.Name.ToString(), genre.JournalCategory.RowId == SeasonalEvents) : (string.Empty, false);
    }

    public Tags Of(PieceKind kind, uint id)
    {
        var item = kind == PieceKind.Gear ? id : this.unlockedBy.GetValueOrDefault((kind, id));
        if (item == 0)
            return default;
        var known = this.events.TryGetValue(item, out var name);
        return new Tags(this.store.Contains(item), known ? name.Name : null, name.Seasonal);
    }

    /// <summary>The item that unlocks a facewear or fashion accessory, 0 if there is none.</summary>
    public uint UnlockItem(PieceKind kind, uint id) => this.unlockedBy.GetValueOrDefault((kind, id));

    private static HashSet<uint> ReadStore()
    {
        using var stream = typeof(ItemTags).Assembly.GetManifestResourceStream("store-items.json")!;
        using var data = JsonDocument.Parse(stream);
        return data.RootElement.GetProperty("Items").EnumerateArray().Select(item => item.GetUInt32()).ToHashSet();
    }

    private void Add(uint item, (string Name, bool Seasonal) name)
    {
        if (item != 0)
            this.events.TryAdd(item, name);
    }
}
