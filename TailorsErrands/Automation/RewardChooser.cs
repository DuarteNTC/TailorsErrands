using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;
using AtkValueType = FFXIVClientStructs.FFXIV.Component.GUI.AtkValueType;

namespace TailorsErrands.Automation;

/// <summary>
/// At the end of some quests the player can have one of several things. Questionable takes one there that it finds useful. This takes the one that is wanted for a look,
/// but only if it is among them, and only marks it: somebody else presses the button that ends the quest.
/// </summary>
public sealed unsafe class RewardChooser(IAddonLifecycle windows, IFramework framework, IGameGui gui, IPluginLog log)
{
    private const string Window = "JournalResult";
    private const int FirstChoice = 82, MostChoices = 5; // among the values of the window
    private const int Canvas = 7; // the part with the rewards, in the list of nodes
    private const int Pick = 9, FirstPick = 7; // what a click on the first one sends
    private const uint HighQuality = 1_000_000;

    private HashSet<uint> wanted = [];

    /// <param name="items">Nothing, to leave it to others again.</param>
    public void Want(IReadOnlyCollection<uint> items)
    {
        if (this.wanted.Count > 0)
            windows.UnregisterListener(this.OnOpened);
        this.wanted = [.. items];
        if (this.wanted.Count > 0) // from now on, so that it is the last one to hear about the window
            windows.RegisterListener(AddonEvent.PostSetup, Window, this.OnOpened);
    }

    private void OnOpened(AddonEvent type, AddonArgs args)
    {
        this.Choose((AtkUnitBase*)args.Addon.Address);
        framework.RunOnTick(() => this.Choose((AtkUnitBase*)gui.GetAddonByName(Window).Address), delayTicks: 1); // in case another plugin was later after all
    }

    private void Choose(AtkUnitBase* window)
    {
        if (this.wanted.Count == 0 || window == null || window->AtkValuesCount < FirstChoice + MostChoices)
            return;
        var choices = new uint[MostChoices];
        for (var i = 0; i < MostChoices; i++)
            choices[i] = window->AtkValues[FirstChoice + i].Type == AtkValueType.UInt ? window->AtkValues[FirstChoice + i].UInt % HighQuality : 0;
        var at = choices.Where(choice => choice != 0).ToList().FindIndex(this.wanted.Contains);
        if (at < 0)
            return;
        var node = window->UldManager.NodeListCount > Canvas ? window->UldManager.NodeList[Canvas] : null;
        var canvas = node == null ? null : node->GetAsAtkComponentJournalCanvas();
        if (canvas == null)
        {
            log.Warning("The window with the rewards of a quest looks different than expected");
            return;
        }

        log.Information("Of the rewards {Choices}, number {Number} is wanted", string.Join(", ", choices), at + 1);
        AtkEvent click = default;
        AtkEventData about = default;
        canvas->ReceiveEvent((AtkEventType)Pick, FirstPick + at, &click, &about);
    }
}
