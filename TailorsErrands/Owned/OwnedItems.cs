using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using Lumina.Excel.Sheets;
using Action = System.Action;
using TailorsErrands.Looks;
using ArmoireRow = Lumina.Excel.Sheets.Cabinet;
using ArmoireState = FFXIVClientStructs.FFXIV.Client.Game.UI.Cabinet;

namespace TailorsErrands.Owned;

/// <summary>
/// Reads where the player keeps things. The game has the bags at hand all the time. The glamour dresser, armoire, saddlebag and retainers are only there
/// while they are open, but its item search keeps a record of what was in them, also from earlier sessions. That record is used while they are closed.
/// Only reads memory: nothing is sent to the server. Call it on the main thread.
/// </summary>
public sealed unsafe class OwnedItems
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

    private readonly IPluginLog log;
    private readonly Dictionary<ulong, string> retainerNames;
    private readonly Action saveNames;

    private readonly Dictionary<uint, uint> armoireItems; // row in the armoire's sheet → item
    private readonly Dictionary<uint, uint[]> outfits; // outfit → its pieces, in the order of the game's marks
    private readonly ushort[] facewear;
    private readonly uint[] accessories;

    private string lastReport = string.Empty;

    /// <param name="retainerNames">Names by retainer. The game only knows them after a summoning bell was used, so they are remembered in here.</param>
    public OwnedItems(IDataManager data, IPluginLog log, Dictionary<ulong, string> retainerNames, Action saveNames)
    {
        this.log = log;
        this.retainerNames = retainerNames;
        this.saveNames = saveNames;
        this.armoireItems = data.GetExcelSheet<ArmoireRow>().Where(row => row.Item.RowId != 0).ToDictionary(row => row.RowId, row => row.Item.RowId);
        this.outfits = data.GetExcelSheet<MirageStoreSetItem>().Where(row => row.RowId != 0).ToDictionary(row => row.RowId, row => new[]
        {
            row.MainHand.RowId, row.OffHand.RowId, row.Head.RowId, row.Body.RowId, row.Hands.RowId, row.Legs.RowId, row.Feet.RowId,
            row.Earrings.RowId, row.Necklace.RowId, row.Bracelets.RowId, row.Ring.RowId,
        });
        this.facewear = data.GetExcelSheet<Glasses>().Where(row => row.RowId != 0).Select(row => (ushort)row.RowId).ToArray();
        this.accessories = data.GetExcelSheet<Ornament>().Where(row => row.RowId != 0).Select(row => row.RowId).ToArray();
    }

    /// <summary>Null while no character is logged in.</summary>
    public Belongings? Read()
    {
        var state = PlayerState.Instance();
        var inventory = InventoryManager.Instance();
        if (state == null || state->ContentId == 0 || inventory == null)
            return null;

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
        this.AddDresser(found, record);
        this.AddArmoire(found, record);
        AddSaddlebag(found, inventory, record);
        this.AddRetainers(found, record);
        this.Report(found, record);
        return found;
    }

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
            this.saveNames();
        return hired;
    }

    private static bool RetainersKnown => RetainerManager.Instance() != null && RetainerManager.Instance()->IsReady;

    /// <returns>Whether there was anything in it.</returns>
    private static bool AddContainer(Belongings found, InventoryManager* inventory, InventoryType type, Storage storage)
    {
        var container = inventory->GetInventoryContainer(type);
        if (container == null || !container->IsLoaded)
            return false;
        var any = false;
        for (var i = 0; i < container->Size; i++)
        {
            var slot = container->GetInventorySlot(i);
            if (slot == null || slot->ItemId == 0)
                continue;
            found.Add(slot->ItemId, new Place(storage));
            any = true;
        }

        return any;
    }

    private static void AddSaddlebag(Belongings found, InventoryManager* inventory, ItemFinderModule* record)
    {
        // The game calls the saddlebag loaded when there is nothing in it and no record either. It may not have been opened yet, so that does not count.
        var known = false;
        foreach (var bag in Saddlebags)
            known |= AddContainer(found, inventory, bag, Storage.Saddlebag);
        if (known)
            return;

        known = record != null && record->IsSaddleBagCached;
        if (record != null)
        {
            foreach (var item in Together(record->SaddleBagItemIds, record->PremiumSaddleBagItemIds))
            {
                found.Add(item, new Place(Storage.Saddlebag));
                known = true;
            }
        }

        if (!known)
            found.NotSeen.Add("saddlebag");
    }

    // Empty slots are 0.
    private static List<uint> Together(ReadOnlySpan<uint> first, ReadOnlySpan<uint> second)
    {
        var items = new List<uint>();
        foreach (var item in first)
        {
            if (item != 0)
                items.Add(item);
        }

        foreach (var item in second)
        {
            if (item != 0)
                items.Add(item);
        }

        return items;
    }

    private void AddDresser(Belongings found, ItemFinderModule* record)
    {
        var items = this.OpenDresser() ?? this.RecordedDresser(record);
        if (items == null)
            found.NotSeen.Add("glamour dresser");
        else
            items.ForEach(item => found.Add(item, new Place(Storage.GlamourDresser)));
    }

    private List<uint>? OpenDresser()
    {
        var dresser = MirageManager.Instance();
        if (dresser == null || !dresser->PrismBoxLoaded)
            return null;
        var items = new List<uint>();
        for (var i = 0; i < dresser->PrismBoxItemIds.Length; i++)
        {
            var item = dresser->PrismBoxItemIds[i];
            if (item == 0)
                continue;
            if (!this.outfits.TryGetValue(Belongings.BaseItem(item), out var pieces))
            {
                items.Add(item);
                continue;
            }

            for (var piece = 0; piece < pieces.Length; piece++)
            {
                if (pieces[piece] != 0 && dresser->IsSetSlotUnlocked((uint)i, piece))
                    items.Add(pieces[piece]);
            }
        }

        return items;
    }

    private List<uint>? RecordedDresser(ItemFinderModule* record)
    {
        if (record == null)
            return null;
        var items = new List<uint>();
        for (var i = 0; i < record->GlamourDresserItemIds.Length; i++)
        {
            var item = record->GlamourDresserItemIds[i];
            if (item == 0)
                continue;
            if (!this.outfits.TryGetValue(Belongings.BaseItem(item), out var pieces))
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

    private void AddArmoire(Belongings found, ItemFinderModule* record)
    {
        var items = this.OpenArmoire() ?? this.RecordedArmoire(record);
        if (items == null)
            found.NotSeen.Add("armoire");
        else
            items.ForEach(item => found.Add(item, new Place(Storage.Armoire)));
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

    private List<uint>? RecordedArmoire(ItemFinderModule* record)
    {
        if (record == null)
            return null;
        var items = Belongings.BitsOf(record->CabinetItemUnlockBits.ToArray()).Select(row => this.armoireItems.GetValueOrDefault(row)).Where(item => item != 0).ToList();
        return items.Count > 0 || record->CabinetState == (byte)ArmoireState.CabinetState.Loaded ? items : null;
    }

    private void AddRetainers(Belongings found, ItemFinderModule* record)
    {
        var hired = this.LearnRetainers();
        var seen = new HashSet<ulong>();
        if (record != null)
        {
            foreach (var entry in record->RetainerInventories)
            {
                var bags = entry.Item2.Value;
                if (bags == null)
                    continue;
                seen.Add(entry.Item1);
                var place = new Place(Storage.Retainer, this.retainerNames.GetValueOrDefault(entry.Item1, string.Empty));
                foreach (var item in Together(bags->EquippedItemIds, bags->ItemIds))
                    found.Add(item, place);
            }
        }

        var unseen = hired.Count(id => !seen.Contains(id));
        if (unseen > 0)
            found.NotSeen.Add(unseen == 1 ? "1 retainer" : $"{unseen} retainers");
        else if (hired.Count == 0 && seen.Count == 0 && !RetainersKnown)
            found.NotSeen.Add("retainers");
    }

    // Test versions write down what was read, and whether the game's record says the same as the dresser and armoire themselves while those are open.
    [System.Diagnostics.Conditional("DEBUG")]
    private void Report(Belongings found, ItemFinderModule* record)
    {
        if (record == null)
            return;
        var retainers = new List<string>();
        foreach (var entry in record->RetainerInventories)
            retainers.Add($"{(this.retainerNames.ContainsKey(entry.Item1) ? "named" : "no name")} {(entry.Item2.Value == null ? -1 : Together(entry.Item2.Value->EquippedItemIds, entry.Item2.Value->ItemIds).Count)}");
        var bag = InventoryManager.Instance()->GetInventoryContainer(InventoryType.SaddleBag1);
        var report = $"{found.Items} different items; not seen: {(found.NotSeen.Count == 0 ? "nothing" : string.Join(", ", found.NotSeen))}; "
            + $"dresser {Compare(this.OpenDresser(), this.RecordedDresser(record))}, cached {record->IsGlamourDresserCached}; "
            + $"armoire {Compare(this.OpenArmoire(), this.RecordedArmoire(record))}, state {record->CabinetState}; "
            + $"saddlebag {Together(record->SaddleBagItemIds, record->PremiumSaddleBagItemIds).Count}, cached {record->IsSaddleBagCached}, open {bag != null && bag->IsLoaded} with {(bag == null ? 0 : bag->Size)} slots; "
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
