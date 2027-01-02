using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using Lumina.Excel.Sheets;
using Action = System.Action;
using TailorsErrands.Looks;
using TailorsErrands.Plates;
using TailorsErrands.Ways;
using ArmoireRow = Lumina.Excel.Sheets.Cabinet;
using Achievements = FFXIVClientStructs.FFXIV.Client.Game.UI.Achievement;

namespace TailorsErrands.Owned;

/// <summary>
/// Reads where the player keeps things. The game has the bags at hand all the time. The glamour dresser, armoire, saddlebag and retainers are only there
/// while they are open, but its item search keeps a record of what was in them, also from earlier sessions. That record is used while they are closed.
/// Not for the armoire: the game does not keep that part up to date, so the plugin remembers what was in there itself.
/// Reading only looks at memory. The one thing it does in the game is open and close the saddlebag, when the player asks for a sync. Call it on the main thread.
/// </summary>
public sealed unsafe class OwnedItems : IPlayer
{
    private static readonly (Storage Storage, InventoryType[] Containers)[] AlwaysThere =
    [
        (Storage.Equipped, [InventoryType.EquippedItems]),
        (Storage.Inventory, [InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4]),
        (Storage.ArmouryChest,
        [
            InventoryType.ArmoryMainHand, InventoryType.ArmoryOffHand, InventoryType.ArmoryHead, InventoryType.ArmoryBody, InventoryType.ArmoryHands,
            InventoryType.ArmoryLegs, InventoryType.ArmoryFeets, InventoryType.ArmoryEar, InventoryType.ArmoryNeck, InventoryType.ArmoryWrist, InventoryType.ArmoryRings,
        ]),
    ];

    private static readonly InventoryType[] Saddlebags =
        [InventoryType.SaddleBag1, InventoryType.SaddleBag2, InventoryType.PremiumSaddleBag1, InventoryType.PremiumSaddleBag2];

    private const uint SaddlebagCommand = 77; // row in the sheet MainCommand
    public static readonly string[] SaddlebagWindows = ["InventoryBuddy", "InventoryBuddy2"];

    private readonly IPluginLog log;
    private readonly Dictionary<ulong, string> retainerNames;
    private readonly Dictionary<ulong, List<uint>> armoires;
    private readonly Dictionary<ulong, Dictionary<string, DateTime>> lastRead;
    private readonly Action save;
    private readonly HashSet<(ulong Character, string Storage)> current = []; // read since login
    private long saddlebagShownSince; // 0 while it is closed
    private bool saddlebagRead;
    private long saddlebagAsked; // when a sync asked for it, 0 if none did

    private readonly Dictionary<uint, uint> armoireItems; // row in the armoire's sheet → item
    private readonly Dictionary<uint, uint> armoireRows = []; // the other way around
    private readonly Dictionary<uint, uint[]> outfits; // outfit → its pieces, in the order of the game's marks
    private readonly ushort[] facewear;
    private readonly uint[] accessories;
    private readonly HashSet<uint> comesInHighQuality;
    private readonly int[] fighters; // places in the game's list of levels
    private readonly Dictionary<uint, List<uint>> aetherytes = []; // by zone. Attuning to one of them is what the game remembers about a visit.

    private Belongings? last; // what was read before
    private string lastReport = string.Empty;

    /// <param name="retainerNames">Names by retainer. The game only knows them after a summoning bell was used, so they are remembered in here.</param>
    /// <param name="armoires">Items in the armoire by character, as they were when it was last open.</param>
    /// <param name="lastRead">When each storage was last read, by character.</param>
    public OwnedItems(IDataManager data, IPluginLog log, Dictionary<ulong, string> retainerNames, Dictionary<ulong, List<uint>> armoires,
        Dictionary<ulong, Dictionary<string, DateTime>> lastRead, Action save)
    {
        this.log = log;
        this.retainerNames = retainerNames;
        this.armoires = armoires;
        this.lastRead = lastRead;
        this.save = save;
        this.armoireItems = data.GetExcelSheet<ArmoireRow>().Where(row => row.Item.RowId != 0).ToDictionary(row => row.RowId, row => row.Item.RowId);
        foreach (var (row, item) in this.armoireItems)
            this.armoireRows.TryAdd(item, row);
        this.outfits = data.GetExcelSheet<MirageStoreSetItem>().Where(row => row.RowId != 0).ToDictionary(row => row.RowId, row => new[]
        {
            row.MainHand.RowId, row.OffHand.RowId, row.Head.RowId, row.Body.RowId, row.Hands.RowId, row.Legs.RowId, row.Feet.RowId,
            row.Earrings.RowId, row.Necklace.RowId, row.Bracelets.RowId, row.Ring.RowId,
        });
        this.facewear = data.GetExcelSheet<Glasses>().Where(row => row.RowId != 0).Select(row => (ushort)row.RowId).ToArray();
        this.accessories = data.GetExcelSheet<Ornament>().Where(row => row.RowId != 0).Select(row => row.RowId).ToArray();
        this.comesInHighQuality = data.GetExcelSheet<Item>().Where(item => item.CanBeHq).Select(item => item.RowId).ToHashSet();
        this.fighters = data.GetExcelSheet<ClassJob>().Where(job => job is { RowId: not 0, ExpArrayIndex: >= 0, DohDolJobIndex: < 0, IsLimitedJob: false }).Select(job => (int)job.ExpArrayIndex).Distinct().ToArray();
        foreach (var crystal in data.GetExcelSheet<Aetheryte>().Where(crystal => crystal.IsAetheryte && crystal.Territory.RowId != 0))
            this.AddAetheryte(crystal.Territory.RowId, crystal.RowId);
        foreach (var zone in data.GetExcelSheet<TerritoryType>().Where(zone => zone.Aetheryte.RowId != 0 && !this.aetherytes.ContainsKey(zone.RowId)))
            this.AddAetheryte(zone.RowId, zone.Aetheryte.RowId);
    }

    public uint Level
    {
        get
        {
            var state = PlayerState.Instance();
            var best = 0;
            if (state == null || state->ContentId == 0)
                return 0;
            foreach (var place in this.fighters)
                best = Math.Max(best, state->ClassJobLevels[place]);
            return (uint)best;
        }
    }

    public Belongings? Read()
    {
        var state = PlayerState.Instance();
        var inventory = InventoryManager.Instance();
        if (state == null || state->ContentId == 0 || inventory == null)
            return this.last = null;

        var found = new Belongings();
        foreach (var (storage, containers) in AlwaysThere)
        {
            foreach (var container in containers)
                AddContainer(found, inventory, container, storage);
        }

        foreach (var id in this.facewear)
        {
            if (state->IsGlassesUnlocked(id))
                found.AddUnlocked(PieceKind.Facewear, id);
        }

        foreach (var id in this.accessories)
        {
            if (state->IsOrnamentUnlocked(id))
                found.AddUnlocked(PieceKind.FashionAccessory, id);
        }

        var record = ItemFinderModule.Instance();
        this.AddDresser(found, record, state->ContentId);
        this.AddArmoire(found, state->ContentId);
        this.AddSaddlebag(found, inventory, record, state->ContentId);
        this.AddRetainers(found, record, state->ContentId);
        this.Report(found, record);
        return this.last = found;
    }

    // The game counts money and what the character carries. The rest is known from the last reading, which may be a second old.
    public uint CountOf(uint item) => Math.Max(this.Carried(item), this.last?.CountOf(item) ?? 0);

    /// <summary>How many of an item the character has with them.</summary>
    public uint Carried(uint item)
    {
        var inventory = InventoryManager.Instance();
        if (inventory == null || item == 0)
            return 0;
        var carried = inventory->GetInventoryItemCount(item) + (this.comesInHighQuality.Contains(item) ? inventory->GetInventoryItemCount(item, true) : 0);
        return (uint)Math.Max(carried, 0);
    }

    public Wearer? Wearer()
    {
        var state = PlayerState.Instance();
        return state == null || state->ContentId == 0 ? null : new Wearer(state->Race, state->Sex);
    }

    public List<WornPiece> Worn()
    {
        var worn = new List<WornPiece>();
        var player = Control.GetLocalPlayer();
        var gear = InventoryManager.Instance() == null ? null : InventoryManager.Instance()->GetInventoryContainer(InventoryType.EquippedItems);
        if (player == null || gear == null || !gear->IsLoaded)
            return worn;
        for (var spot = Spot.MainHand; spot <= Spot.LeftRing; spot++)
        {
            var item = gear->GetInventorySlot(Spots.Worn(spot));
            if (item != null && item->ItemId != 0)
                worn.Add(new WornPiece(spot, PieceKind.Gear, item->GlamourId != 0 ? item->GlamourId : Belongings.BaseItem(item->ItemId), item->Stains[0], item->Stains[1]));
        }

        if (player->DrawData.GlassesIds[0] is not 0 and var glasses)
            worn.Add(new WornPiece(Spot.Facewear, PieceKind.Facewear, glasses, 0, 0));
        if (player->OrnamentData.OrnamentId is not 0 and var ornament)
            worn.Add(new WornPiece(Spot.FashionAccessory, PieceKind.FashionAccessory, ornament, 0, 0));
        return worn;
    }

    public bool? Has(Need need)
    {
        var state = PlayerState.Instance();
        var ui = UIState.Instance();
        if (state == null || state->ContentId == 0 || ui == null)
            return null;
        var id = need.Id;
        switch (need.Kind)
        {
            case NeedKind.Quest:
                return QuestManager.IsQuestComplete(id);
            case NeedKind.QuestOpen:
                return !QuestManager.IsQuestComplete(id);
            case NeedKind.Unlock:
                return ui->IsUnlockLinkUnlocked(id);
            case NeedKind.Achievement:
                var achievements = Achievements.Instance();
                return achievements == null || !achievements->IsLoaded() ? null : achievements->IsComplete((int)id);
            case NeedKind.Rank:
                return state->GrandCompany == id / 100 && state->GetGrandCompanyRank() >= id % 100;
            case NeedKind.Duty:
                return UIState.IsInstanceContentUnlocked(id);
            case NeedKind.Book:
                return state->IsSecretRecipeBookUnlocked(id);
            case NeedKind.Level:
                return state->ClassJobLevels[(int)(id / 1000)] >= id % 1000;
            case NeedKind.Event:
                var game = GameMain.Instance();
                if (game == null)
                    return null;
                foreach (var festival in game->ActiveFestivals)
                {
                    if (festival.Id == id)
                        return true;
                }

                return false;
            case NeedKind.Series:
                var pvp = PvPProfile.Instance();
                return pvp == null || !pvp->IsLoaded ? null : pvp->Series == id;
            case NeedKind.Zone:
                if (!this.aetherytes.TryGetValue(id, out var crystals))
                    return null;
                foreach (var crystal in crystals)
                {
                    if (ui->IsAetheryteUnlocked(crystal))
                        return true;
                }

                return false;
            default:
                return null;
        }
    }

    /// <summary>What can go on a glamour plate, for the game's window that makes them. Null while the game does not have the glamour dresser at hand.</summary>
    public List<StoredPiece>? Stored()
    {
        if (this.OpenDresser() is not { } stored)
            return null;
        var armoire = this.OpenArmoire() ?? this.armoires.GetValueOrDefault(PlayerState.Instance()->ContentId) ?? [];
        foreach (var item in armoire)
        {
            if (this.armoireRows.TryGetValue(item, out var row))
                stored.Add(new StoredPiece(Storage.Armoire, row, item, default));
        }

        return stored;
    }

    /// <summary>Whether the armoire has a place for an item.</summary>
    public bool ArmoireTakes(uint item) => this.armoireRows.ContainsKey(item);

    /// <summary>Another character may log in next, or the player may change things without the plugin.</summary>
    public void OnLogout()
    {
        this.current.Clear();
        this.last = null;
        this.saddlebagShownSince = 0;
        this.saddlebagRead = false;
        this.saddlebagAsked = 0;
    }

    // The way the main menu does it.
    public void OpenSaddlebag()
    {
        if (SaddlebagShown || !UIModule.Instance()->IsMainCommandUnlocked(SaddlebagCommand))
            return;
        this.saddlebagAsked = Environment.TickCount64;
        UIModule.Instance()->ExecuteMainCommand(SaddlebagCommand);
    }

    public void OnSaddlebagOpening() => this.saddlebagShownSince = Environment.TickCount64;

    public void OnSaddlebagClosing()
    {
        this.saddlebagRead |= this.SaddlebagArrived;
        this.saddlebagShownSince = 0;
        this.saddlebagAsked = 0;
    }

    // The items come a moment after the window. From then on what it shows is complete, also when that is nothing.
    private bool SaddlebagArrived => this.saddlebagShownSince != 0 && Environment.TickCount64 - this.saddlebagShownSince > 1500;

    /// <summary>Remembers the names of the retainers. The game knows them once the list at a summoning bell was opened.</summary>
    /// <returns>The retainers of this character, or nothing if the game does not know them yet.</returns>
    public List<ulong> LearnRetainers()
    {
        var hired = new List<ulong>();
        if (!RetainersKnown)
            return hired;
        var learned = false;
        foreach (var retainer in RetainerManager.Instance()->Retainers)
        {
            if (retainer.RetainerId == 0)
                continue;
            hired.Add(retainer.RetainerId);
            var name = retainer.NameString;
            if (name.Length == 0 || this.retainerNames.GetValueOrDefault(retainer.RetainerId) == name)
                continue;
            this.retainerNames[retainer.RetainerId] = name;
            learned = true;
        }

        if (learned)
            this.save();
        return hired;
    }

    private static bool RetainersKnown => RetainerManager.Instance() != null && RetainerManager.Instance()->IsReady;

    /// <param name="items">Gets the items that were in it.</param>
    private static void AddContainer(Belongings found, InventoryManager* inventory, InventoryType type, Storage storage, HashSet<uint>? items = null)
    {
        var container = inventory->GetInventoryContainer(type);
        if (container == null || !container->IsLoaded)
            return;
        for (var i = 0; i < container->Size; i++)
        {
            var slot = container->GetInventorySlot(i);
            if (slot == null || slot->ItemId == 0)
                continue;
            found.Add(slot->ItemId, new Place(storage), (uint)Math.Max(slot->Quantity, 1), new Colours(slot->Stains[0], slot->Stains[1]));
            items?.Add(slot->ItemId);
        }
    }

    private static bool SaddlebagShown
    {
        get
        {
            foreach (var name in SaddlebagWindows)
            {
                var window = RaptureAtkUnitManager.Instance()->GetAddonByName(name);
                if (window != null && window->IsVisible)
                    return true;
            }

            return false;
        }
    }

    private void AddSaddlebag(Belongings found, InventoryManager* inventory, ItemFinderModule* record, ulong character)
    {
        if (!SaddlebagShown)
            this.saddlebagShownSince = 0;
        else if (this.saddlebagShownSince == 0)
            this.saddlebagShownSince = Environment.TickCount64;
        this.saddlebagRead |= this.SaddlebagArrived;

        // The game calls the saddlebag loaded when there is nothing in it and no record either. It may not have been opened yet, so that does not count.
        var items = new HashSet<uint>();
        foreach (var bag in Saddlebags)
            AddContainer(found, inventory, bag, Storage.Saddlebag, items);
        var isCurrent = items.Count > 0 || this.saddlebagRead || (record != null && record->IsSaddleBagCached);
        if (items.Count == 0 && !this.saddlebagRead && record != null)
        {
            foreach (var (item, count) in Together(record->SaddleBagItemIds, record->SaddleBagItemCount, record->PremiumSaddleBagItemIds, record->PremiumSaddleBagItemCount))
            {
                found.Add(item, new Place(Storage.Saddlebag), count);
                items.Add(item);
            }
        }

        this.AddSource(found, character, "saddlebag", Storage.Saddlebag, string.Empty, isCurrent, isCurrent || items.Count > 0 ? items.Count : null);

        // Only close what the sync opened. In a duty the game refuses to open it, and the player may do so much later.
        if (this.saddlebagAsked == 0 || !this.SaddlebagArrived)
            return;
        var opened = this.saddlebagShownSince - this.saddlebagAsked < 3000;
        this.saddlebagAsked = 0;
        if (!opened)
            return;
        UIModule.Instance()->ExecuteMainCommand(SaddlebagCommand);
    }

    /// <param name="isCurrent">Whether the game has it at hand right now. Once it had, it counts as current until the character logs out.</param>
    /// <param name="items">How many different items are known to be in it, or null if nothing is known.</param>
    private void AddSource(Belongings found, ulong character, string key, Storage storage, string name, bool isCurrent, int? items)
    {
        if (!this.lastRead.TryGetValue(character, out var times))
            this.lastRead[character] = times = [];
        if (isCurrent)
        {
            this.current.Add((character, key));
            if (!times.TryGetValue(key, out var before) || DateTime.UtcNow - before > TimeSpan.FromMinutes(10))
            {
                times[key] = DateTime.UtcNow;
                this.save();
            }
        }

        DateTime? read = times.TryGetValue(key, out var time) ? time : null;
        var freshness = this.current.Contains((character, key)) ? Freshness.Current : items != null || read != null ? Freshness.Earlier : Freshness.Never;
        found.Sources.Add(new Source(storage, name, freshness, read, items ?? 0));
    }

    /// <summary>What two parts of the game's record say, and how many there are of each. Empty slots are 0.</summary>
    /// <param name="amounts">Can be empty, for things there is only one of in each slot.</param>
    private static List<(uint Item, uint Count)> Together(ReadOnlySpan<uint> first, ReadOnlySpan<ushort> amounts, ReadOnlySpan<uint> second, ReadOnlySpan<ushort> secondAmounts)
    {
        var items = new List<(uint, uint)>();
        AddPart(first, amounts);
        AddPart(second, secondAmounts);
        return items;

        void AddPart(ReadOnlySpan<uint> part, ReadOnlySpan<ushort> counts)
        {
            for (var i = 0; i < part.Length; i++)
            {
                if (part[i] != 0)
                    items.Add((part[i], i < counts.Length ? Math.Max(counts[i], (ushort)1) : 1u));
            }
        }
    }

    // The game's record does not have the colours.
    private void AddDresser(Belongings found, ItemFinderModule* record, ulong character)
    {
        var place = new Place(Storage.GlamourDresser);
        var open = this.OpenDresser();
        var recorded = open == null ? this.RecordedDresser(record) : null;
        open?.ForEach(piece => found.Add(piece.Item, place, 1, piece.Dyes));
        recorded?.ForEach(item => found.Add(item, place));
        this.AddSource(found, character, "dresser", Storage.GlamourDresser, string.Empty, open != null || (record != null && record->IsGlamourDresserCached), open?.Count ?? recorded?.Count);
    }

    private void AddAetheryte(uint zone, uint crystal)
    {
        if (!this.aetherytes.TryGetValue(zone, out var known))
            this.aetherytes[zone] = known = [];
        known.Add(crystal);
    }

    private List<StoredPiece>? OpenDresser()
    {
        var dresser = MirageManager.Instance();
        if (dresser == null || !dresser->PrismBoxLoaded)
            return null;
        var stored = new List<StoredPiece>();
        for (var i = 0u; i < dresser->PrismBoxItemIds.Length; i++)
        {
            var item = Belongings.BaseItem(dresser->PrismBoxItemIds[(int)i]);
            if (item == 0)
                continue;
            if (!this.outfits.TryGetValue(item, out var pieces))
            {
                stored.Add(new StoredPiece(Storage.GlamourDresser, i, item, new Colours(dresser->PrismBoxStain0Ids[(int)i], dresser->PrismBoxStain1Ids[(int)i])));
                continue;
            }

            // The pieces of an outfit have no dyes.
            for (var piece = 0; piece < pieces.Length; piece++)
            {
                if (pieces[piece] != 0 && dresser->IsSetSlotUnlocked(i, piece))
                    stored.Add(new StoredPiece(Storage.GlamourDresser, i, pieces[piece], default));
            }
        }

        return stored;
    }

    private List<uint>? RecordedDresser(ItemFinderModule* record)
    {
        if (record == null)
            return null;
        var items = new List<uint>();
        for (var i = 0; i < record->GlamourDresserItemIds.Length; i++)
        {
            var item = Belongings.BaseItem(record->GlamourDresserItemIds[i]);
            if (item == 0)
                continue;
            if (!this.outfits.TryGetValue(item, out var pieces))
            {
                items.Add(item);
                continue;
            }

            for (var piece = 0; piece < pieces.Length; piece++)
            {
                if (pieces[piece] != 0 && (record->GlamourDresserItemSetUnlockBits[i] >> piece & 1) != 0)
                    items.Add(pieces[piece]);
            }
        }

        return items.Count > 0 || record->IsGlamourDresserCached ? items : null;
    }

    // Remembers what is in the armoire whenever the game has it at hand.
    private void AddArmoire(Belongings found, ulong character)
    {
        var known = this.armoires.GetValueOrDefault(character);
        var open = this.OpenArmoire();
        if (open != null && (known == null || !known.SequenceEqual(open)))
        {
            this.armoires[character] = known = open;
            this.save();
        }

        known?.ForEach(item => found.Add(item, new Place(Storage.Armoire), 1, default(Colours))); // nothing in there is dyed
        this.AddSource(found, character, "armoire", Storage.Armoire, string.Empty, open != null, known?.Count);
    }

    private List<uint>? OpenArmoire()
    {
        var state = UIState.Instance();
        if (state == null || !state->Cabinet.IsCabinetLoaded())
            return null;
        var items = new List<uint>();
        foreach (var (row, item) in this.armoireItems)
        {
            if (state->Cabinet.IsItemInCabinet(row))
                items.Add(item);
        }

        return items;
    }

    private void AddRetainers(Belongings found, ItemFinderModule* record, ulong character)
    {
        var hired = this.LearnRetainers();
        var seen = new Dictionary<ulong, int>();
        if (record != null)
        {
            foreach (var entry in record->RetainerInventories)
            {
                var bags = entry.Item2.Value;
                if (bags == null)
                    continue;
                var items = Together(bags->EquippedItemIds, [], bags->ItemIds, bags->ItemCount);
                seen.Add(entry.Item1, items.DistinctBy(item => item.Item).Count());
                var place = new Place(Storage.Retainer, this.retainerNames.GetValueOrDefault(entry.Item1, string.Empty));
                foreach (var (item, count) in items)
                    found.Add(item, place, count);
            }
        }

        // The record may still have retainers that were let go.
        var retainers = hired.Count > 0 ? hired : seen.Keys.ToList();
        foreach (var id in retainers.OrderBy(id => this.retainerNames.GetValueOrDefault(id, string.Empty), StringComparer.Ordinal))
        {
            var known = seen.TryGetValue(id, out var count);
            this.AddSource(found, character, $"retainer {id}", Storage.Retainer, this.retainerNames.GetValueOrDefault(id, string.Empty), known && record->IsRetainerCurrent(id), known ? count : null);
        }

        if (retainers.Count == 0 && !RetainersKnown)
            found.Sources.Add(new Source(Storage.Retainer, string.Empty, Freshness.Never, null, 0));
    }

    // Test versions write down what was read, and whether the game's record says the same as the dresser itself while that is open.
    [System.Diagnostics.Conditional("DEBUG")]
    private void Report(Belongings found, ItemFinderModule* record)
    {
        if (record == null)
            return;
        var retainers = new List<string>();
        foreach (var entry in record->RetainerInventories)
            retainers.Add($"{(this.retainerNames.ContainsKey(entry.Item1) ? "named" : "no name")} {(entry.Item2.Value == null ? -1 : Together(entry.Item2.Value->EquippedItemIds, [], entry.Item2.Value->ItemIds, []).Count)}");
        var bag = InventoryManager.Instance()->GetInventoryContainer(InventoryType.SaddleBag1);
        var report = $"{found.Items} different items; sync [{string.Join(", ", found.Sources.Select(source => $"{source.Storage} {source.Freshness} {source.Items}"))}]; "
            + $"dresser {Compare(this.OpenDresser()?.ConvertAll(piece => piece.Item), this.RecordedDresser(record))}, cached {record->IsGlamourDresserCached}; "
            + $"armoire open {this.OpenArmoire()?.Count.ToString() ?? "no"}, remembered {this.armoires.GetValueOrDefault(PlayerState.Instance()->ContentId)?.Count.ToString() ?? "no"}; "
            + $"saddlebag {Together(record->SaddleBagItemIds, [], record->PremiumSaddleBagItemIds, []).Count}, cached {record->IsSaddleBagCached}, open {bag != null && bag->IsLoaded} with {(bag == null ? 0 : bag->Size)} slots; "
            + $"retainers [{string.Join(", ", retainers)}], list ready {RetainersKnown}";
        if (report == this.lastReport)
            return;
        this.lastReport = report;
        this.log.Information("Owned items: {Report}", report);

        static string Compare(List<uint>? open, List<uint>? recorded)
        {
            if (open == null || recorded == null)
                return $"open {open?.Count.ToString() ?? "no"}, record {recorded?.Count.ToString() ?? "no"}";
            var onlyOpen = open.Except(recorded).ToList();
            var onlyRecord = recorded.Except(open).ToList();
            return $"open {open.Count}, record {recorded.Count}, only open [{string.Join(" ", onlyOpen.Take(8))}], only record [{string.Join(" ", onlyRecord.Take(8))}]";
        }
    }
}
