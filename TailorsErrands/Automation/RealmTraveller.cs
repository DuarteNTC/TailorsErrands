using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace TailorsErrands.Automation;

/// <summary>Has the plugin MappingTheRealm move the character. It knows the way through cities, aetherytes and to other worlds. The names and types are those it offers to other plugins.</summary>
public sealed partial class RealmTraveller(IDalamudPluginInterface plugins, IFramework framework, IClientState client, IDataManager data, IPluginLog log) : ITraveller
{
    private readonly ICallGateSubscriber<int> version = plugins.GetIpcSubscriber<int>("MappingTheRealm.ApiVersion");
    private readonly ICallGateSubscriber<uint[], object?, Task> toNearest = plugins.GetIpcSubscriber<uint[], object?, Task>("MappingTheRealm.PathToNearestEobj");
    private readonly ICallGateSubscriber<uint[], object?, Task> toPerson = plugins.GetIpcSubscriber<uint[], object?, Task>("MappingTheRealm.PathToNearestEnpc");
    private readonly ICallGateSubscriber<uint, CancellationToken, Task<(uint Territory, Vector3 Position)[]>> places =
        plugins.GetIpcSubscriber<uint, CancellationToken, Task<(uint Territory, Vector3 Position)[]>>("MappingTheRealm.GetObjectLocations");

    private readonly ICallGateSubscriber<uint, Task> toWorld = plugins.GetIpcSubscriber<uint, Task>("MappingTheRealm.VisitWorld");
    private readonly ICallGateSubscriber<string> status = plugins.GetIpcSubscriber<string>("MappingTheRealm.GetNavigationStatus");
    private readonly ICallGateSubscriber<Task> stop = plugins.GetIpcSubscriber<Task>("MappingTheRealm.StopAsync");

    private Task trip = Task.CompletedTask;
    private CancellationTokenSource? choosing;

    public bool IsThere => this.version.HasFunction;

    public bool IsOnTheWay => !this.trip.IsCompleted;

    public bool WasStopped => this.trip.IsCanceled;

    public string Status
    {
        get
        {
            if (!this.IsOnTheWay || !this.status.HasFunction)
                return string.Empty;
            var words = NextWord().Replace(this.status.InvokeFunc(), match => $" {match.Value.ToLowerInvariant()}");
            return words == "Idle" ? string.Empty : words;
        }
    }

    public string Problem => !this.IsThere ? "The plugin MappingTheRealm is not running." : this.trip.Exception?.GetBaseException().Message ?? string.Empty;

    public void GoToBoard() => this.Go(() =>
    {
        this.choosing?.Dispose();
        this.choosing = new CancellationTokenSource();
        return this.GoToBoard(client.TerritoryType, this.choosing.Token);
    });

    public void GoToWorld(uint world) => this.Go(() => this.toWorld.InvokeFunc(world));

    public void GoToPerson(uint person) => this.Go(() => this.toPerson.InvokeFunc([person], null)); // without options, so that the player's own settings count

    public void Stop()
    {
        this.choosing?.Cancel();
        if (this.IsOnTheWay && this.stop.HasFunction)
            this.stop.InvokeFunc(); // only what this plugin asked for
    }

    // MappingTheRealm takes the fastest way, and a teleport to another city can be faster than a walk in this one. But nobody who stands in a city with a market board wants that.
    private async Task GoToBoard(uint here, CancellationToken stopped)
    {
        if (await this.IsInTown(here, stopped))
        {
            try
            {
                await this.Walk(new Dictionary<string, bool> { ["UseAetherytes"] = false }, stopped);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.Warning(ex, "No way to the market board of this city. Looking for another one");
            }
        }

        await this.Walk(null, stopped); // without options, so that the player's own settings count
    }

    private async Task<bool> IsInTown(uint here, CancellationToken stopped)
    {
        if (!this.places.HasFunction)
            return false;
        try
        {
            var found = new List<uint>();
            foreach (var board in GameMarketBoard.Boards)
                found.AddRange((await framework.RunOnTick(() => this.places.InvokeFunc(board, stopped))).Select(place => place.Territory));
            var isHere = Towns.HasOne(data.GetExcelSheet<TerritoryType>(), here, found);
            log.Information("Market boards are known in the places {Places}. The character is in {Here}, {Result}", string.Join(", ", found.Distinct()), here, isHere ? "so it stays in this city" : "so it may teleport");
            return isHere;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.Warning(ex, "Could not find out where the market boards are");
            return false;
        }
    }

    private async Task Walk(object? options, CancellationToken stopped)
    {
        stopped.ThrowIfCancellationRequested();
        await framework.RunOnTick(() => this.toNearest.InvokeFunc([.. GameMarketBoard.Boards], options));
    }

    // Where a new word starts in a name like WaitingForMesh.
    [GeneratedRegex("(?<=[a-z])[A-Z]")]
    private static partial Regex NextWord();

    private void Go(Func<Task> start)
    {
        try
        {
            this.trip = start();
        }
        catch (Exception ex)
        {
            this.trip = Task.FromException(ex.GetBaseException());
        }
    }
}
