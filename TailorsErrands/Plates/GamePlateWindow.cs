using System;
using System.Collections.Generic;
using System.Linq;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using TailorsErrands.Owned;
using PlateData = FFXIVClientStructs.FFXIV.Client.UI.Agent.AgentMiragePrismMiragePlateData;

namespace TailorsErrands.Plates;

/// <summary>
/// The real windows. It reads what they show, presses their buttons, and changes the plate in them with the functions the game calls for a click on a piece
/// or a dye. Nothing of that reaches the server before the game saves the plate. Call it on the main thread.
/// </summary>
public sealed unsafe class GamePlateWindow(OwnedItems owned) : IPlateWindow
{
    private const string DresserWindow = "MiragePrismPrismBox";
    private const string PlateWindow = "MiragePrismMiragePlate";

    // What the buttons of these two windows send.
    private const uint OpenPlatesButton = 5; // while the dresser is next to the plates, the same button shows the armoire instead
    private const uint SaveButton = 14;
    private const uint PlateButton = 17;

    private const uint DyesUnlocked = 14; // by the quest Color Your World

    private static readonly InventoryType[] Bags = [InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4];

    public PlateWindowState State
    {
        get
        {
            var dresser = AgentMiragePrismPrismBox.Instance();
            var plates = AgentMiragePrismMiragePlate.Instance();
            if (dresser == null || plates == null || !dresser->IsAgentActive() || dresser->Data == null)
                return PlateWindowState.Closed;

            // The dresser counts the steps it takes to change what it shows. It takes clicks once it is done with them.
            var step = dresser->Data->PendingStateStep;
            var ready = dresser->IsDataLoaded && dresser->Data->IsAddonReady && MirageManager.Instance()->PrismBoxLoaded;
            if (dresser->Data->PendingState == 0)
            {
                return !ready || step != 0 || Find(DresserWindow) == null ? PlateWindowState.Busy
                    : plates->IsAgentActive() ? PlateWindowState.PlatesInTheWay
                    : PlateWindowState.Dresser;
            }

            var settled = step is 4 or 26 or 36; // next to the plates: the dresser, the armoire, the dresser again
            return ready && settled && plates->IsAgentActive() && plates->Data != null && plates->Data->OpenMode == 0 && plates->CharaViewInitialized && Find(PlateWindow) != null
                ? PlateWindowState.Plates
                : PlateWindowState.Busy;
        }
    }

    public bool ArmoireLoaded => UIState.Instance()->Cabinet.IsCabinetLoaded();

    public bool Asks
    {
        get
        {
            var question = AgentMiragePrismMiragePlate.Instance()->DialogAddonId;
            var window = question == 0 ? null : RaptureAtkUnitManager.Instance()->GetAddonById(question);
            return window != null && window->IsVisible;
        }
    }

    public bool Changing => Data->HasChanges;

    public bool Unsaved
    {
        get
        {
            foreach (ref var item in Data->CurrentItems)
            {
                if (item.StainState != 0) // also set for a new or removed piece
                    return true;
            }

            return false;
        }
    }

    public int Selected => (int)Data->SelectedMiragePlateIndex;

    public IReadOnlyList<PlateSlot> Current => Read(Data->CurrentItems);

    private static PlateData* Data => AgentMiragePrismMiragePlate.Instance()->Data;

    public IReadOnlyList<PlateSlot> Saved(int plate) => Read(Data->GlamourPlates[plate].Items);

    public IReadOnlyCollection<StoredPiece>? Stored() => owned.Stored();

    public IReadOnlyDictionary<uint, int> Inventory()
    {
        var items = new Dictionary<uint, int>();
        if (!UIState.Instance()->IsUnlockLinkUnlocked(DyesUnlocked))
            return items;
        foreach (var bag in Bags)
        {
            var container = InventoryManager.Instance()->GetInventoryContainer(bag);
            for (var i = 0; container != null && container->IsLoaded && i < container->Size; i++)
            {
                var item = container->GetInventorySlot(i);
                if (item != null && item->ItemId != 0)
                    items[item->ItemId] = items.GetValueOrDefault(item->ItemId) + item->Quantity;
            }
        }

        return items;
    }

    public void OpenPlates()
    {
        if (this.State == PlateWindowState.Dresser)
            Press(DresserWindow, OpenPlatesButton);
    }

    public void OpenArmoire()
    {
        if (this.State == PlateWindowState.Plates)
            Press(DresserWindow, OpenPlatesButton);
    }

    public void Select(int plate) => Press(PlateWindow, PlateButton, (uint)plate);

    public void Save() => Press(PlateWindow, SaveButton);

    public void Put(int slot, StoredPiece piece)
    {
        // The game puts a piece in the slot the player clicked last.
        var clicked = Data->SelectedItemIndex;
        Data->SelectedItemIndex = (uint)slot;
        var source = piece.Storage == Storage.Armoire ? PlateData.ItemSource.Cabinet : PlateData.ItemSource.PrismBox;
        AgentMiragePrismMiragePlate.Instance()->SetSelectedItemData(source, piece.Place, piece.Item, piece.Dyes.First, piece.Dyes.Second);
        Data->SelectedItemIndex = clicked;
    }

    public void Clear(int slot) => AgentMiragePrismMiragePlate.Instance()->ClearItemData((uint)slot);

    public bool Dye(int slot, Dyeing dyeing)
    {
        ref var piece = ref Data->CurrentItems[slot];
        var channel = dyeing.Channel == 0 ? PlateData.ItemFlag.HasStain0 : PlateData.ItemFlag.HasStain1;
        if (!piece.Flags.HasFlag(channel) || piece.Flags.HasFlag(PlateData.ItemFlag.IsStainLocked) || !UIState.Instance()->IsUnlockLinkUnlocked(DyesUnlocked))
            return false;
        foreach (var bag in Bags)
        {
            var container = InventoryManager.Instance()->GetInventoryContainer(bag);
            for (var i = 0; container != null && container->IsLoaded && i < container->Size; i++)
            {
                var dye = container->GetInventorySlot(i);
                if (dye == null || dye->ItemId != dyeing.Item || dye->Quantity <= Promised(dye))
                    continue;
                AgentMiragePrismMiragePlate.Instance()->SetItemStain((uint)slot, dyeing.Dye, dye, dyeing.Item, dyeing.Channel);
                return true;
            }
        }

        return false;
    }

    // How many of a stack the plate in the window already uses.
    private static int Promised(InventoryItem* dye)
    {
        var count = 0;
        foreach (ref var piece in Data->CurrentItems)
        {
            for (var channel = 0; channel < 2; channel++)
            {
                if (piece.IsPendingStainFromInventoryItem[channel] && piece.PendingStainInventoryTypes[channel] == dye->GetInventoryType() && piece.PendingStainInventorySlots[channel] == dye->GetSlot())
                    count++;
            }
        }

        return count;
    }

    private static List<PlateSlot> Read(Span<PlateData.MiragePlateItem> items)
    {
        var slots = new List<PlateSlot>();
        foreach (ref var item in items)
            slots.Add(new PlateSlot(item.ItemId, new Colours(Dye(ref item, 0), Dye(ref item, 1))));
        return slots;

        static byte Dye(ref PlateData.MiragePlateItem item, int channel)
            => item.IsPendingStainFromInventoryItem[channel] || item.IsPendingStainFromItemId[channel] ? item.PendingStainIds[channel] : item.StainIds[channel];
    }

    /// <returns>Null unless the window is open and complete.</returns>
    private static AtkUnitBase* Find(string name)
    {
        var window = RaptureAtkUnitManager.Instance()->GetAddonByName(name);
        return window != null && window->IsVisible && window->IsReady ? window : null;
    }

    // Tells a window that one of its buttons was clicked. The dresser closes if this is anything but three values of this type.
    private static void Press(string name, uint button, uint value = 0)
    {
        var window = Find(name);
        if (window == null)
            return;
        var values = stackalloc AtkValue[3];
        values[0].SetUInt(button);
        values[1].SetUInt(value);
        values[2].SetUInt(0);
        window->FireCallback(3, values);
    }
}
