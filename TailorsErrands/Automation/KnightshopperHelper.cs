using System;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;

namespace TailorsErrands.Automation;

/// <summary>Has the plugin Knightshopper buy things. The names, types and numbers are those it offers to other plugins. The player has to allow each plugin there first.</summary>
public sealed class KnightshopperHelper(IDalamudPluginInterface plugins, IPluginLog log) : IShopHelper
{
    public const string NotAllowed = "Knightshopper has to allow it first: type /knightshopper, open its settings and add TailorsErrands under IPC.";
    private const int NeededVersion = 5;
    private const long Fresh = 3_000; // milliseconds

    // What it answers when it is asked to start, and how an order stands.
    private const int Started = 0, Busy = 1, NotReady = 4, Forbidden = 6, Unavailable = 7, TooPoor = 10;
    private const int Running = 1, Cancelling = 2, Succeeded = 3;

    private readonly ICallGateSubscriber<int> version = plugins.GetIpcSubscriber<int>("Knightshopper.ApiVersion");
    private readonly ICallGateSubscriber<bool> isBusy = plugins.GetIpcSubscriber<bool>("Knightshopper.IsBusy");
    private readonly ICallGateSubscriber<int, (uint ItemId, uint Quantity)[], (int Result, Guid Order, string Message)> buyList =
        plugins.GetIpcSubscriber<int, (uint ItemId, uint Quantity)[], (int Result, Guid Order, string Message)>("Knightshopper.Purchase.StartItems");

    private readonly ICallGateSubscriber<int, uint, uint, uint, (int Result, Guid Order, string Message)> buyFrom =
        plugins.GetIpcSubscriber<int, uint, uint, uint, (int Result, Guid Order, string Message)>("Knightshopper.Purchase.StartItemFromVendor");

    private readonly ICallGateSubscriber<Guid, (int State, int Index, int Total, uint Item, string Message)> status =
        plugins.GetIpcSubscriber<Guid, (int State, int Index, int Total, uint Item, string Message)>("Knightshopper.Purchase.GetStatus");

    private readonly ICallGateSubscriber<Guid, bool> cancel = plugins.GetIpcSubscriber<Guid, bool>("Knightshopper.Purchase.Cancel");

    private Guid order;
    private string refusal = string.Empty;
    private (string Words, long Until) obstacle = (string.Empty, 0);

    public bool IsThere => this.version.HasFunction;

    public string Obstacle
    {
        get
        {
            if (Environment.TickCount64 > this.obstacle.Until)
                this.obstacle = (this.FindObstacle(), Environment.TickCount64 + Fresh);
            return this.obstacle.Words;
        }
    }

    public bool IsBusy => this.IsThere && this.order != Guid.Empty && this.status.InvokeFunc(this.order).State is Running or Cancelling;

    public string Problem
    {
        get
        {
            if (!this.IsThere)
                return "The plugin Knightshopper is not running any more.";
            if (this.order == Guid.Empty)
                return this.refusal;
            var (state, _, _, _, message) = this.status.InvokeFunc(this.order);
            return state is Running or Cancelling or Succeeded ? string.Empty : message is { Length: > 0 } ? $"Knightshopper says: {message}" : "Knightshopper did not get it.";
        }
    }

    public Order Buy(Purse purse, uint item, uint total, uint person)
    {
        var (result, started, message) = this.buyFrom.InvokeFunc((int)purse, item, total, person);
        log.Information("Knightshopper should get item {Item} from {Person} until there are {Total}: {Result} {Message}", item, person, total, result, message);
        (this.order, this.refusal) = (result == Started ? started : Guid.Empty, result == Started ? string.Empty : WordsFor(result, message));
        this.obstacle.Until = 0;
        return result switch { Started => Order.Begun, Unavailable => Order.NotThere, _ => Order.Refused };
    }

    public void Stop()
    {
        if (this.IsBusy)
            this.cancel.InvokeFunc(this.order);
    }

    private static string WordsFor(int result, string message) => result switch
    {
        Busy => "Knightshopper is busy with something else.",
        NotReady => "Knightshopper is not ready yet.",
        Forbidden => NotAllowed,
        TooPoor => "Knightshopper keeps your money together. You set a minimum for it there.",
        _ => message is { Length: > 0 } ? $"Knightshopper says: {message}" : "Knightshopper did not take the order.",
    };

    private string FindObstacle()
    {
        if (!this.IsThere)
            return "The plugin Knightshopper is not running.";
        if (this.version.InvokeFunc() < NeededVersion)
            return "Knightshopper needs an update.";
        if (this.isBusy.InvokeFunc())
            return WordsFor(Busy, string.Empty);
        var (result, _, _) = this.buyList.InvokeFunc((int)Purse.Gil, []); // buys nothing, but it tells whether we may
        return result is Forbidden or NotReady ? WordsFor(result, string.Empty) : string.Empty;
    }
}
