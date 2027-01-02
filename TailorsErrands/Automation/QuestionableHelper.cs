using System;
using System.Globalization;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;

namespace TailorsErrands.Automation;

/// <summary>Has the plugin Questionable play quests. The names and types are those it offers to other plugins.</summary>
public sealed class QuestionableHelper(IDalamudPluginInterface plugins) : IQuestHelper
{
    private readonly ICallGateSubscriber<bool> isRunning = plugins.GetIpcSubscriber<bool>("Questionable.IsRunning");
    private readonly ICallGateSubscriber<string, bool> hasPath = plugins.GetIpcSubscriber<string, bool>("Questionable.HasQuestPath");
    private readonly ICallGateSubscriber<string, bool> start = plugins.GetIpcSubscriber<string, bool>("Questionable.StartSingleQuest");
    private readonly ICallGateSubscriber<string, (bool IsLocked, string Why)> isLocked = plugins.GetIpcSubscriber<string, (bool IsLocked, string Why)>("Questionable.IsQuestLockedReason");
    private readonly ICallGateSubscriber<string> stopReason = plugins.GetIpcSubscriber<string>("Questionable.GetStopReason");
    private readonly ICallGateSubscriber<bool> isWaiting = plugins.GetIpcSubscriber<bool>("Questionable.IsWaitingOnPlayer");
    private readonly ICallGateSubscriber<string, bool> stop = plugins.GetIpcSubscriber<string, bool>("Questionable.Stop");

    public bool IsThere => this.hasPath.HasFunction && this.start.HasFunction;

    public string Obstacle => !this.IsThere ? "The plugin Questionable is not running." : this.IsBusy ? "Questionable is busy with something else." : string.Empty;

    public bool IsBusy => this.IsThere && this.isRunning.InvokeFunc();

    public string Problem => !this.IsThere ? "The plugin Questionable is not running any more." : this.IsBusy ? string.Empty : this.stopReason.InvokeFunc() ?? string.Empty;

    public bool NeedsPlayer => this.IsThere && this.isWaiting.InvokeFunc();

    public bool KnowsWay(uint quest) => this.IsThere && this.hasPath.InvokeFunc(NumberOf(quest));

    public bool Start(uint quest) => this.start.InvokeFunc(NumberOf(quest));

    public string WhyNot(uint quest) => this.isLocked.InvokeFunc(NumberOf(quest)).Why is { } why ? why.Replace(",", ", ", StringComparison.Ordinal) : string.Empty;

    public void Stop()
    {
        if (this.IsThere)
            this.stop.InvokeFunc("Tailor's Errands");
    }

    private static string NumberOf(uint quest) => (quest & ushort.MaxValue).ToString(CultureInfo.InvariantCulture);
}
