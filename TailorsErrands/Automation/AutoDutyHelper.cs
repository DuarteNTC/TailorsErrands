using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;

namespace TailorsErrands.Automation;

/// <summary>
/// Has the plugin AutoDuty do a duty. It gets settings of its own there, a copy of what the player has, so the player's own stay as they are.
/// The names and types are those AutoDuty offers to other plugins.
/// </summary>
public sealed class AutoDutyHelper(IDalamudPluginInterface plugins, ICommandManager commands) : IDutyHelper
{
    private const string Us = "TailorsErrands";

    private readonly ICallGateSubscriber<bool> isStopped = plugins.GetIpcSubscriber<bool>("AutoDuty.IsStopped");
    private readonly ICallGateSubscriber<uint, bool> hasPath = plugins.GetIpcSubscriber<uint, bool>("AutoDuty.ContentHasPath");
    private readonly ICallGateSubscriber<string, string> get = plugins.GetIpcSubscriber<string, string>("AutoDuty.GetConfig");
    private readonly ICallGateSubscriber<string, object, object> set = plugins.GetIpcSubscriber<string, object, object>("AutoDuty.SetConfig");
    private readonly ICallGateSubscriber<string, bool, object> useOurs = plugins.GetIpcSubscriber<string, bool, object>("AutoDuty.PluginConfig");
    private readonly ICallGateSubscriber<string, uint, int, bool, object> run = plugins.GetIpcSubscriber<string, uint, int, bool, object>("AutoDuty.RunForPlugin");
    private readonly ICallGateSubscriber<object> stop = plugins.GetIpcSubscriber<object>("AutoDuty.Stop");

    // It walks with the help of vnavmesh. MappingTheRealm answers to the same name while that is off.
    private readonly ICallGateSubscriber<bool> canWalk = plugins.GetIpcSubscriber<bool>("vnavmesh.Nav.IsReady");

    public bool IsThere => this.isStopped.HasFunction;

    public bool IsIdle => this.IsThere && this.isStopped.InvokeFunc();

    public string Obstacle => !this.IsThere ? "The plugin AutoDuty is not running."
        : !this.canWalk.HasFunction ? "AutoDuty cannot walk without the plugin MappingTheRealm or vnavmesh."
        : !this.IsIdle ? "AutoDuty is busy with something else."
        : string.Empty;

    public bool KnowsWay(uint territory) => this.IsThere && this.hasPath.InvokeFunc(territory);

    public bool Start(DutyFacts duty, Company with)
    {
        this.useOurs.InvokeAction(Us, true);
        this.Set("Meta.Unsynced", with == Company.Alone ? "True" : "False");
        this.Set("Meta.AutoDutyModeEnum", "Looping"); // the next one means something else in another mode
        this.Set("Meta.DutyModeEnum", with == Company.Npcs ? "Support" : duty.Kind switch { DutyKind.Dungeon => "Regular", DutyKind.Trial => "Trial", _ => "Raid" });
        this.Set("DutyConfig.AutoExitDuty", "True");
        this.Set("DutyConfig.OnlyExitWhenDutyDone", "True");
        this.Set("DutyConfig.LootTreasure", "True");
        this.Set("DutyConfig.LootBossTreasureOnly", "False");

        // Nothing of what the player has set up for before and after a run. AutoDuty could leave that out by itself, but then it writes what it finds here into the player's own settings afterwards.
        this.Set("Loop.Pre.Enabled", "False");
        this.Set("Loop.Between.Enabled", "False");
        this.Set("Loop.Termination.Enabled", "False");
        const bool LeaveOut = false;
        this.run.InvokeAction(Us, duty.Territory, 1, LeaveOut);
        return !this.IsIdle;
    }

    public void Repair() => commands.ProcessCommand("/autoduty repair");

    public void Stop()
    {
        if (!this.IsThere)
            return;
        if (!this.IsIdle)
            this.stop.InvokeAction();
        this.useOurs.InvokeAction(Us, false);
    }

    // It saves its settings to the disk each time one is set.
    private void Set(string name, string value)
    {
        var now = this.get.InvokeFunc(name);
        if (now.Length == 0)
            throw new Halt("This version of AutoDuty has other settings than expected. One of the two plugins needs an update.");
        if (now != value)
            this.set.InvokeAction(name, value);
    }
}
