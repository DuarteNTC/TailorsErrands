using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;

namespace TailorsErrands.Ways;

/// <summary>Opens the game's own windows about a way.</summary>
public interface IGuide
{
    void ShowOnMap(Location place);

    /// <param name="recipe">Row in the Recipe sheet.</param>
    void ShowRecipe(uint recipe);

    /// <param name="duty">Row in the ContentFinderCondition sheet.</param>
    void ShowDuty(uint duty);
}

public sealed unsafe class GameGuide(IGameGui gameGui) : IGuide
{
    private const uint CraftingLog = 9, DutyFinder = 33; // rows in MainCommand
    private const uint NotNow = 1773; // row in LogMessage: "Unable to execute command at this time."

    public void ShowOnMap(Location place) => gameGui.OpenMapWithMapLink(new MapLinkPayload(place.Territory, place.Map, place.X, place.Y));

    public void ShowRecipe(uint recipe)
    {
        var log = AgentRecipeNote.Instance();
        if (log != null && IsAllowed(CraftingLog))
            log->OpenRecipeByRecipeId(recipe);
    }

    public void ShowDuty(uint duty)
    {
        var finder = AgentContentsFinder.Instance();
        if (finder != null && IsAllowed(DutyFinder))
            finder->OpenRegularDuty(duty, false);
    }

    // What is grey in the game's own menu does not open from here either, and the game says so.
    private static bool IsAllowed(uint command)
    {
        var ui = UIModule.Instance();
        var menu = AgentHUD.Instance();
        if (ui == null || menu == null)
            return false;
        if (ui->IsMainCommandUnlocked(command) && menu->IsMainCommandEnabled(command))
            return true;
        var messages = RaptureLogModule.Instance();
        if (messages != null)
            messages->ShowLogMessage(NotNow);
        return false;
    }
}
