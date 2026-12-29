using Dalamud.Game;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using TailorsErrands.Looks;
using TailorsErrands.Owned;
using TailorsErrands.Windows;

namespace TailorsErrands;

public sealed class Plugin : IDalamudPlugin
{
    private const string CommandName = "/errands";

    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static ITextureProvider TextureProvider { get; private set; } = null!;
    [PluginService] internal static IAddonLifecycle AddonLifecycle { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private readonly WindowSystem windowSystem = new("TailorsErrands");
    private readonly MainWindow mainWindow;
    private readonly LinkReader linkReader = new();
    private readonly OwnedItems owned;

    // Runs off the main thread: game objects (IObjectTable etc.) are not accessible in here.
    public Plugin()
    {
        var configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        this.owned = new OwnedItems(DataManager, Log, configuration.RetainerNames, configuration.Save);
        this.mainWindow = new MainWindow(configuration, new LookImporter(this.linkReader, CreateMatcher), CreateTags, this.owned.Read);
        this.windowSystem.AddWindow(this.mainWindow);

        // Subscribe last. If the constructor throws, Dispose is never called and subscriptions would leak.
        CommandManager.AddHandler(CommandName, new CommandInfo(this.OnCommand)
        {
            HelpMessage = "Open the main window. Add the link of a glamour to import it.",
        });
        AddonLifecycle.RegisterListener(AddonEvent.PostSetup, "RetainerList", this.OnRetainerList);
        PluginInterface.UiBuilder.Draw += this.windowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi += this.ToggleMainUi;
#if DEBUG
        Framework.RunOnFrameworkThread(() => this.owned.Read()); // writes what it finds to the log
#endif
    }

    public void Dispose()
    {
        PluginInterface.UiBuilder.OpenMainUi -= this.ToggleMainUi;
        PluginInterface.UiBuilder.Draw -= this.windowSystem.Draw;
        AddonLifecycle.UnregisterListener(this.OnRetainerList);
        CommandManager.RemoveHandler(CommandName);
        this.windowSystem.RemoveAllWindows();
        this.linkReader.Dispose();
    }

    private static LookMatcher CreateMatcher() => new(
        DataManager.GetExcelSheet<Item>(ClientLanguage.English),
        DataManager.GetExcelSheet<Glasses>(ClientLanguage.English),
        DataManager.GetExcelSheet<Ornament>(ClientLanguage.English),
        DataManager.GetExcelSheet<Stain>(ClientLanguage.English));

    private static ItemTags CreateTags() => new(
        DataManager.GetExcelSheet<Item>(ClientLanguage.English),
        DataManager.GetExcelSheet<Quest>(),
        DataManager.GetExcelSheet<GilShop>(),
        DataManager.GetSubrowExcelSheet<GilShopItem>(),
        DataManager.GetExcelSheet<SpecialShop>(),
        DataManager.GetExcelSheet<Glasses>());

    // At a summoning bell, also while the window is closed.
    private void OnRetainerList(AddonEvent type, AddonArgs args) => this.owned.LearnRetainers();

    private void ToggleMainUi() => this.mainWindow.Toggle();

    private void OnCommand(string command, string arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments))
            this.mainWindow.Toggle();
        else
            this.mainWindow.OpenWith(arguments);
    }
}
