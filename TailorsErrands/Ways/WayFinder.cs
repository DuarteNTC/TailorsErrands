using System;
using System.Collections.Generic;
using System.Linq;
using Lumina;
using Lumina.Data;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace TailorsErrands.Ways;

/// <summary>
/// Knows the ways to get every piece a look can be made of. The game's own data has most of them, the rest is from <see cref="Supplement"/>.
/// Making one takes a moment, so do it in the background.
/// </summary>
public sealed partial class WayFinder
{
    private const uint UnlocksAccessory = 20086, UnlocksFacewear = 37312; // rows in Action, see ItemTags

    private readonly GameData game;
    private readonly Supplement supplement;
    private readonly Words words;
    private readonly People people;
    private readonly HashSet<uint> pieces;
    private readonly Dictionary<uint, List<Hint>> hints = [];
    private readonly Dictionary<uint, IReadOnlyList<Way>> known = [];
    private readonly Dictionary<Model, List<uint>> models = [];
    private readonly Dictionary<uint, bool> sources = []; // whether it is known where something is from

    // What a hint is about.
    private enum Origin : byte
    {
        GilShop,
        SpecialShop,
        Seals,
        Recipe,
        Quest,
        Achievement,
        Levequest,
        Series,
        Drop,
    }

    /// <param name="Source">The row, or for a drop its place in the list.</param>
    /// <param name="Row">The subrow, or the number of the trade in a shop.</param>
    private readonly record struct Hint(Origin Origin, uint Source, ushort Row = 0);

    // Pieces with the same numbers look the same.
    private readonly record struct Model(uint Slot, ulong Main, ulong Sub);

    public WayFinder(GameData game)
    {
        this.game = game;
        this.supplement = new Supplement();
        this.words = new Words(game.Options.DefaultExcelLanguage);
        this.pieces = this.Items.Where(IsPiece).Select(item => item.RowId).ToHashSet();
        foreach (var item in this.Items.Where(item => item.ModelMain != 0 && this.pieces.Contains(item.RowId)))
        {
            var model = ModelOf(item);
            if (!this.models.TryGetValue(model, out var same))
                this.models[model] = same = [];
            same.Add(item.RowId);
        }

        this.treasureTrove.UnionWith(game.GetExcelSheet<Item>(Language.English)!.Where(item => item.Name.ToString().StartsWith("Irregular Tomestone", StringComparison.Ordinal)).Select(item => item.RowId));

        // Not only for the pieces: some come in a coffer, and many are traded for something else that has to be got first.
        this.FindShops();
        this.FindRewards();
        for (var i = 0; i < this.supplement.Drops.Count; i++)
            this.Add(this.supplement.Drops[i].Item, new Hint(Origin.Drop, (uint)i));
        this.people = new People(game, this.supplement, this.words, Quartermasters);
        this.AddStore();
    }

    private ExcelSheet<Item> Items => this.game.GetExcelSheet<Item>()!;

    /// <summary>Whether it is something a look can be made of.</summary>
    public static bool IsPiece(Item item)
        => item.Name.ByteLength > 0
            && ((item.IsGlamorous && item.EquipSlotCategory.RowId is not (0 or 6 or 17)) // no belts and soul crystals
                || item.ItemAction.ValueNullable?.Action.RowId is UnlocksAccessory or UnlocksFacewear);

    /// <summary>Every way to get an item, the ones that take the least first. Empty if none is known.</summary>
    public IReadOnlyList<Way> Of(uint item)
        => this.known.TryGetValue(item, out var ways) ? ways : this.known[item] = [.. this.Describe(item, true).OrderBy(way => way.Kind).ThenBy(way => way.Trouble)];

    /// <summary>Whether nobody can get it any more.</summary>
    public bool IsGone(uint item) => this.supplement.Gone.Contains(item) && this.Of(item).Count == 0;

    /// <summary>An amount of an item, in words.</summary>
    public string InWords(Price price) => price.Item == Price.Gil ? Words.Gil(price.Count) : this.words.Amount(this.Items.GetRow(price.Item), price.Count);

    /// <summary>Whether it is money. What gives it is all over the game, so the few ways that are known would mislead.</summary>
    public bool IsCurrency(uint item) => this.Items.GetRowOrDefault(item) is { ItemUICategory.RowId: 100 } or { StackSize: > 999 };

    /// <summary>Whether it is known how to get everything a way asks for.</summary>
    public bool IsClear(Way way) => this.IsClear(way, 4);

    /// <summary>What the game itself says about something that is no piece. Often a hint where it is from.</summary>
    public string About(uint item)
        => this.pieces.Contains(item) ? string.Empty : string.Join(' ', Words.Clean(this.Items.GetRow(item).Description).Split([' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Other pieces that look the same.</summary>
    public IEnumerable<uint> LikeIt(uint item)
        => this.pieces.Contains(item) && this.models.TryGetValue(ModelOf(this.Items.GetRow(item)), out var same) ? same.Where(other => other != item) : [];

    // Two things can be traded for each other, so the search has to end somewhere.
    private bool IsClear(Way way, int steps)
        => (way.Materials || way.Prices.All(price => this.HasSource(price.Item, steps))) && (way.Container == 0 || way.Inner.Any(inner => this.IsClear(inner, steps)));

    private bool HasSource(uint item, int steps)
    {
        if (this.sources.TryGetValue(item, out var known) || steps == 0)
            return known;
        var found = this.IsCurrency(item) || this.Of(item).Any(way => this.IsClear(way, steps - 1));
        if (found || steps == 4)
            this.sources[item] = found;
        return found;
    }

    private string NameOf(uint item) => Words.Clean(this.Items.GetRow(item).Name);

    private static Model ModelOf(Item item) => new(item.EquipSlotCategory.RowId == 13 ? 1 : item.EquipSlotCategory.RowId, item.ModelMain, item.ModelSub); // 13 needs both hands

    private void Add(uint item, Hint hint)
    {
        if (item == 0)
            return;
        if (!this.hints.TryGetValue(item, out var known))
            this.hints[item] = known = new List<Hint>(1);
        if (known.Count == 0 || known[^1] != hint) // a reward can be there twice in a row
            known.Add(hint);
    }

    private IEnumerable<Way> Describe(uint item, bool withContainers)
    {
        if (!this.Items.TryGetRow(item, out var row))
            return [];
        var hints = this.hints.GetValueOrDefault(item) ?? [];
        var ways = this.DescribeShops(row, hints).Concat(this.DescribeRewards(row, hints)).Concat(this.DescribeDrops(row, hints, withContainers)).ToList();
        if (!row.IsUntradable && row.ItemSearchCategory.RowId != 0)
            ways.Add(new Way(WayKind.MarketBoard, 60570, "Look for it on the market board", "Market board"));
        if (this.supplement.Store.TryGetValue(item, out var page))
        {
            ways.Add(new Way(WayKind.OnlineStore, 63919, "Buy it on the online store", "Online store, for real money")
            {
                Notes = ["This costs real money."],
                Link = page == 0 ? StoreFront : $"{StoreFront}/product/{page}",
            });
        }

        if (ways.Count == 0)
            ways.AddRange(this.DescribeRelic(row));
        return ways;
    }

    private const string StoreFront = "https://store.finalfantasyxiv.com/ffxivstore/en-us";

    // The game has a fitting room for things from the store. The list has the pages, but not always the newest things.
    private void AddStore()
    {
        foreach (var item in this.game.GetExcelSheet<FittingShopItemSet>()!.SelectMany(set => set.Item).Select(item => item.RowId).Where(this.pieces.Contains))
            this.supplement.Store.TryAdd(item, 0);
    }
}
