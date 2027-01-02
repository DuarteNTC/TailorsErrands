using System;
using System.Linq;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using TailorsErrands.Owned;
using ObjectKind = Dalamud.Game.ClientState.Objects.Enums.ObjectKind;

namespace TailorsErrands.Automation;

/// <summary>The real character. Call it on the main thread.</summary>
public sealed unsafe class GameAdventurer : IAdventurer
{
    // Where the game's window for coffers asks for an item out of greed. It leads to the function for need, greed and pass.
    private const string RollCall = "E8 ?? ?? ?? ?? EB ?? 48 8D 4F 10 E8 ?? ?? ?? ?? 44 8B C0 48 8D 0D ?? ?? ?? ?? BA 02 00 00 00";
    private const int SoulCrystal = 13; // it does not wear out
    private const float FullCondition = 300; // for one percent
    private const long BetweenRolls = 2_000;
    private const float TalkingDistance = 7;

    private static readonly ConditionFlag[] InTheWay = [ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51, ConditionFlag.Casting, ConditionFlag.InCombat, ConditionFlag.Unconscious, ConditionFlag.Occupied,
        ConditionFlag.OccupiedInEvent, ConditionFlag.OccupiedInQuestEvent, ConditionFlag.OccupiedInCutSceneEvent, ConditionFlag.OccupiedSummoningBell, ConditionFlag.Occupied33, ConditionFlag.Occupied38,
        ConditionFlag.Occupied39, ConditionFlag.WatchingCutscene, ConditionFlag.WatchingCutscene78, ConditionFlag.TradeOpen, ConditionFlag.Crafting, ConditionFlag.Gathering, ConditionFlag.LoggingOut];

    private readonly IObjectTable objects;
    private readonly ICondition condition;
    private readonly IPlayerState player;
    private readonly IPartyList party;
    private readonly IPluginLog log;
    private readonly OwnedItems owned;
    private readonly delegate* unmanaged<Loot*, RollResult, uint, void> roll;
    private long nextRoll;

    public GameAdventurer(IObjectTable objects, ICondition condition, IPlayerState player, IPartyList party, ISigScanner scanner, IPluginLog log, OwnedItems owned)
    {
        (this.objects, this.condition, this.player, this.party, this.log, this.owned) = (objects, condition, player, party, log, owned);
        if (scanner.TryScanText(RollCall, out var address))
            this.roll = (delegate* unmanaged<Loot*, RollResult, uint, void>)address;
        else
            log.Warning("Could not find how to ask for an item from a coffer. The game may have been updated");
    }

    public ulong Character => this.player.ContentId;

    public uint World => this.player.IsLoaded ? this.player.CurrentWorld.RowId : 0;

    public bool IsFree => this.objects.LocalPlayer != null && !this.condition.Any(InTheWay);

    public bool IsInDuty => this.condition.Any(ConditionFlag.BoundByDuty, ConditionFlag.BoundByDuty56, ConditionFlag.BoundByDuty95);

    public int DutiesDone { get; private set; }

    public uint Level => this.player.IsLoaded && this.player.ClassJob.ValueNullable is { DohDolJobIndex: < 0 } ? (uint)Math.Max(this.player.Level, (short)0) : 0;

    public int Party
    {
        get
        {
            var worlds = InfoProxyCrossRealm.Instance(); // a party of several worlds is kept somewhere else
            return Math.Max(1, Math.Max(this.party.Length, worlds != null && worlds->IsInCrossRealmParty ? InfoProxyCrossRealm.GetPartyMemberCount() : 0));
        }
    }

    public uint Gil => InventoryManager.Instance() == null ? 0 : InventoryManager.Instance()->GetGil();

    public uint Room => InventoryManager.Instance() == null ? 0 : InventoryManager.Instance()->GetEmptySlotsInBag();

    public float Condition
    {
        get
        {
            var gear = InventoryManager.Instance() == null ? null : InventoryManager.Instance()->GetInventoryContainer(InventoryType.EquippedItems);
            var least = 100f;
            for (var i = 0; gear != null && gear->IsLoaded && i < gear->Size; i++)
            {
                var item = gear->GetInventorySlot(i);
                if (item != null && item->ItemId != 0 && i != SoulCrystal)
                    least = Math.Min(least, item->Condition / FullCondition);
            }

            return least;
        }
    }

    public uint CountOf(uint item) => this.owned.Carried(item);

    public void TalkTo(uint person)
    {
        if (this.objects.LocalPlayer is not { } me || TargetSystem.Instance() == null)
            return;
        var nearest = this.objects.Where(thing => thing.ObjectKind == ObjectKind.EventNpc && thing.BaseId == person && thing.IsTargetable).MinBy(thing => Vector3.DistanceSquared(thing.Position, me.Position));
        if (nearest != null && Vector3.Distance(nearest.Position, me.Position) < TalkingDistance)
            TargetSystem.Instance()->InteractWithObject((GameObject*)nearest.Address, false);
    }

    /// <summary>The game says that the duty is complete.</summary>
    public void OnDutyDone() => this.DutiesDone++;

    public void RollFor(uint item)
    {
        var loot = Loot.Instance();
        if (this.roll == null || loot == null || Environment.TickCount64 < this.nextRoll)
            return;
        for (var i = 0; i < loot->Items.Length; i++)
        {
            ref var found = ref loot->Items[i];
            if (found.ItemId == 0 || Belongings.BaseItem(found.ItemId) != item || found.RollResult != RollResult.UnAwarded || found.RollState is not (RollState.UpToNeed or RollState.UpToGreed))
                continue;
            var way = found.RollState == RollState.UpToNeed ? RollResult.Needed : RollResult.Greeded;
            this.log.Information("The game asks who gets item {Item}, and the character rolls {Way}", item, way);
            this.nextRoll = Environment.TickCount64 + BetweenRolls;
            this.roll(loot, way, (uint)i);
            return;
        }
    }
}
