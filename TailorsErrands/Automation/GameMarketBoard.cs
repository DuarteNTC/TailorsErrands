using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using Lumina.Text.ReadOnly;
using AtkValueType = FFXIVClientStructs.FFXIV.Component.GUI.AtkValueType;
using ObjectKind = Dalamud.Game.ClientState.Objects.Enums.ObjectKind;

namespace TailorsErrands.Automation;

/// <summary>The real market board. It reads what the game's windows show and sends what a click in them sends. Call it on the main thread.</summary>
public sealed unsafe class GameMarketBoard(IObjectTable objects, IDataManager data) : IMarketBoard
{
    /// <summary>Everything in the world that opens the market board. Rows in the EObjName sheet.</summary>
    public static readonly uint[] Boards = [2000073, 2000402, 2000440, 2000442, 2010285];

    private const string BoardWindow = "ItemSearch", OfferWindow = "ItemSearchResult", QuestionWindow = "SelectYesno";
    private const byte Interaction = 0x18; // what the game asks about when somebody clicks on something

    // What the windows send for a click.
    private const int ClickItem = 5, SearchNames = 9, ClickOffer = 2, Yes = 0, No = 1, Cross = -1;
    private const bool AsClicked = true; // the window then closes if the click ends it, such as the answer to a question

    // Rows in the Addon sheet. The first two come after the question about the price, with a box to tick.
    private const uint NotNow = 11502, Never = 11503, KnownAction = 4937, KnownAccessory = 1324;

    private readonly Lazy<Dictionary<string, Subject>> questions = new(() =>
    {
        var texts = data.GetExcelSheet<Addon>();
        return new[] { (NotNow, Subject.NotNow), (Never, Subject.NoUse), (KnownAction, Subject.NoUse), (KnownAccessory, Subject.NoUse) }
            .GroupBy(known => Plain(texts.GetRow(known.Item1).Text.ExtractText())).ToDictionary(same => same.Key, same => same.First().Item2);
    });

    public bool IsNear => this.Nearest() != null;

    public bool IsOpen => Find(BoardWindow) != null;

    public bool ShowsOffers => RaptureAtkUnitManager.Instance()->GetAddonByName(OfferWindow) is var window && window != null && window->IsVisible;

    public Question? Question
    {
        get
        {
            var window = (AddonSelectYesno*)Find(QuestionWindow);
            if (window == null || window->PromptText == null)
                return null;
            var text = new ReadOnlySeStringSpan(window->PromptText->NodeText.AsSpan()).ExtractText();
            return new Question(this.questions.Value.GetValueOrDefault(Plain(text), Subject.Other), text, WantsTick(window));
        }
    }

    public void Open()
    {
        if (this.Nearest() is { } board)
            TargetSystem.Instance()->InteractWithObject((GameObject*)board.Address, false);
    }

    public void Search(uint item)
    {
        var window = Find(BoardWindow);
        if (window == null || AgentItemSearch.Instance()->IsPartialSearching)
            return;
        // Some names have signs in them that show where a line can end. What is between two of them is enough.
        var name = data.GetExcelSheet<Item>().GetRow(item).Name.ExtractText().Split('\u00AD').MaxBy(part => part.Length)!;
        var bytes = Encoding.UTF8.GetBytes(name + '\0');
        const int Name = 4, Count = Name + 1; // the values in between belong to another kind of search
        var values = stackalloc AtkValue[Count];
        for (var i = 0; i < Name; i++)
            values[i].SetInt(i == 0 ? SearchNames : 0);
        fixed (byte* text = bytes)
        {
            values[Name].Type = AtkValueType.String;
            values[Name].String = text;
            window->FireCallback(Count, values, AsClicked);
        }
    }

    public bool Found(uint item) => IndexOf(item) >= 0;

    public void Choose(uint item)
    {
        if (IndexOf(item) is >= 0 and var index)
            Click(BoardWindow, ClickItem, index);
    }

    public IReadOnlyList<Offer>? OffersFor(uint item)
    {
        var search = InfoProxyItemSearch.Instance();
        if (Find(OfferWindow) == null || search == null || search->SearchItemId != item || search->WaitingForListings)
            return null;
        var mine = new HashSet<ulong>();
        for (var i = 0; i < Math.Min(search->PlayerRetainerCount, (uint)search->PlayerRetainers.Length); i++)
            mine.Add(search->PlayerRetainers[i].RetainerId);
        var offers = new List<Offer>();
        for (var i = 0; i < Math.Min(search->ListingCount, (uint)search->Listings.Length); i++)
        {
            ref var listing = ref search->Listings[i];
            if (listing.ItemId != item)
                return null; // from the search before
            if (!listing.IsMannequin && !listing.IsSellingAsSet && listing.Quantity > 0 && !mine.Contains(listing.RetainerId))
                offers.Add(new Offer(listing.ListingId, i, listing.Quantity, ((long)listing.UnitPrice * listing.Quantity) + listing.TotalTax));
        }

        return offers;
    }

    public void Take(Offer offer)
    {
        var search = InfoProxyItemSearch.Instance();
        if (search != null && offer.Place < search->ListingCount && search->Listings[offer.Place].ListingId == offer.Id)
            Click(OfferWindow, ClickOffer, offer.Place);
    }

    public void Tick()
    {
        var window = (AddonSelectYesno*)Find(QuestionWindow);
        if (window == null || !WantsTick(window))
            return;
        // A click on the box changes it and then tells the window, which makes its yes work.
        var box = window->ConfirmCheckBox;
        for (var click = box->OwnerNode->AtkResNode.AtkEventManager.Event; click != null; click = click->NextEvent)
        {
            if (click->State.EventType != AtkEventType.ButtonClick || click->Listener != (AtkEventListener*)window)
                continue;
            box->SetChecked(true);
            AtkEventData nothing = default;
            window->AtkUnitBase.ReceiveEvent(AtkEventType.ButtonClick, (int)click->Param, click, &nothing);
            return;
        }
    }

    public void Answer(bool yes) => Click(QuestionWindow, yes ? Yes : No);

    public void CloseOffers() => Click(OfferWindow, Cross);

    public void Close()
    {
        this.CloseOffers();
        Click(BoardWindow, Cross);
    }

    private static bool WantsTick(AddonSelectYesno* window)
        => window->YesButton != null && !window->YesButton->IsEnabled && window->ConfirmCheckBox != null && window->ConfirmCheckBox->OwnerNode != null
            && window->ConfirmCheckBox->OwnerNode->AtkResNode.IsVisible() && !window->ConfirmCheckBox->IsChecked;

    private static string Plain(string text) => string.Concat(text.Where(letter => !char.IsWhiteSpace(letter)));

    /// <returns>Null unless the window is open and complete.</returns>
    private static AtkUnitBase* Find(string name)
    {
        var window = RaptureAtkUnitManager.Instance()->GetAddonByName(name);
        return window != null && window->IsVisible && window->IsReady ? window : null;
    }

    // The place among what the last search found.
    private static int IndexOf(uint item)
    {
        var search = AgentItemSearch.Instance();
        if (Find(BoardWindow) == null || search == null || search->IsPartialSearching || search->ItemBuffer == null)
            return -1;
        return new ReadOnlySpan<uint>(search->ItemBuffer, (int)search->ItemCount).IndexOf(item);
    }

    private static void Click(string name, params ReadOnlySpan<int> what)
    {
        var window = Find(name);
        if (window == null)
            return;
        var values = stackalloc AtkValue[what.Length];
        for (var i = 0; i < what.Length; i++)
            values[i].SetInt(what[i]);
        window->FireCallback((uint)what.Length, values, AsClicked);
    }

    // The nearest one, if it is close enough by the game's own rule.
    private IGameObject? Nearest()
    {
        var events = EventFramework.Instance();
        if (objects.LocalPlayer is not { } player || events == null)
            return null;
        var board = objects.Where(thing => thing.ObjectKind == ObjectKind.EventObj && Boards.Contains(thing.BaseId) && thing.IsTargetable).MinBy(thing => Vector3.DistanceSquared(thing.Position, player.Position));
        return board != null && events->CheckInteractRange((GameObject*)player.Address, (GameObject*)board.Address, Interaction, false) ? board : null;
    }
}
