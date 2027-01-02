using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Dalamud.Game;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.Chat;
using Dalamud.Game.Command;
using Dalamud.Game.DutyState;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using TailorsErrands.Automation;
using TailorsErrands.Character;
using TailorsErrands.Gallery;
using TailorsErrands.Looks;
using TailorsErrands.Market;
using TailorsErrands.Owned;
using TailorsErrands.Pages;
using TailorsErrands.Plates;
using TailorsErrands.Ways;
using TailorsErrands.Windows;

namespace TailorsErrands;

public sealed class Plugin : IDalamudPlugin
{
    private const string CommandName = "/errands";
    private const uint PlateSaved = 4382; // row in the sheet LogMessage: "Glamour plate 1 saved."

    // Glamour dresser, armoire (to store and to take out), summoning bell and saddlebag.
    private static readonly string[] StorageWindows = ["MiragePrismPrismBox", "Cabinet", "CabinetWithdraw", "RetainerList", .. OwnedItems.SaddlebagWindows];

    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static ITextureProvider TextureProvider { get; private set; } = null!;
    [PluginService] internal static IAddonLifecycle AddonLifecycle { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] internal static IPlayerState PlayerState { get; private set; } = null!;
    [PluginService] internal static IPartyList PartyList { get; private set; } = null!;
    [PluginService] internal static IDutyState DutyState { get; private set; } = null!;
    [PluginService] internal static ISigScanner SigScanner { get; private set; } = null!;
    [PluginService] internal static ITextureReadbackProvider TextureReadback { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private readonly WindowSystem windowSystem = new("TailorsErrands");
    private readonly MainWindow mainWindow;
    private readonly LinkReader linkReader = new();
    private readonly Universalis universalis = new();
    private readonly MarketPrices prices;
    private readonly OwnedItems owned;
    private readonly CharacterPreview preview;
    private readonly Art art;
    private readonly Lettering lettering;
    private readonly CardPhotos photos;
    private readonly Lettering galleryLettering;
    private readonly Shelf shelf;
    private readonly Portraits portraits;
    private readonly PlateMaker plateMaker;
    private readonly GameAdventurer adventurer;
    private readonly RealmTraveller traveller = new(PluginInterface, Framework, ClientState, DataManager, Log);
    private readonly RewardChooser rewards = new(AddonLifecycle, Framework, GameGui, Log);
    private readonly Lazy<Dictionary<uint, Purse>> purses = new(() => Purses.Read(DataManager.GameData));
    private readonly Runner runner;
    private long nextUpdate;

    // Runs off the main thread: game objects (IObjectTable etc.) are not accessible in here.
    public Plugin()
    {
        var configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        this.owned = new OwnedItems(DataManager, Log, configuration.RetainerNames, configuration.Armoires, configuration.LastRead, configuration.Save);
        var pictures = new LookPictures(Path.Combine(PluginInterface.GetPluginConfigDirectory(), "looks"));
        this.preview = new CharacterPreview(Framework, ClientState, ObjectTable, Condition, DataManager, TextureReadback, Log, pictures,
            look => configuration.Looks.Contains(look), configuration.Save);
        this.art = new Art(TextureProvider, Log);
        this.lettering = new Lettering(PluginInterface.UiBuilder, Log, Lettering.Book);
        this.photos = new CardPhotos(TextureProvider, DataManager, Log);
        this.galleryLettering = new Lettering(PluginInterface.UiBuilder, Log, Easel.Faces);
        this.shelf = new Shelf(TextureProvider, Log);
        this.portraits = new Portraits(TextureProvider, DataManager, pictures, Log);
        this.prices = new MarketPrices(this.universalis.AskAsync, () => PlayerState.IsLoaded ? PlayerState.CurrentWorld.RowId : 0, () => configuration.MarketPrices, () => Environment.TickCount64, line => Log.Information("{Line}", line));
        var book = new WayBook(CreateWayFinder, this.owned, this.prices);
        var names = new EnglishNames(DataManager);
        var guidepost = new Guidepost(book, new GameGuide(GameGui));
        this.plateMaker = CreatePlateMaker(new GamePlateWindow(this.owned));
        this.adventurer = new GameAdventurer(ObjectTable, Condition, PlayerState, PartyList, SigScanner, Log, this.owned);
        this.runner = new Runner(() => Environment.TickCount64, line => Log.Information("{Line}", line), line => ChatGui.Print(line, "Tailor's Errands"));
        var pieces = new PieceFacts(CreateTags, book);
        var session = new Session(configuration, new LookImporter(this.linkReader, CreateMatcher), pieces, new ErrandPlan(pieces, book, names), new WayTrail(pieces, book, names),
            new RunDesk(pieces, book, this.runner, this.CreateCrew(), configuration), new PlateDesk(pieces, this.plateMaker, this.owned.ArmoireTakes), pictures, this.owned, CreateWardrobe, names);
        var frame = new WindowFrame(configuration);
        var figure = new Figure(this.preview);
        this.mainWindow = new MainWindow(session, frame, new Book(new Stage(this.art, this.lettering), session, frame, book, guidepost, figure, pictures, this.photos),
            new GalleryDesign(new Easel(this.shelf, this.galleryLettering), this.portraits, session, frame, book, guidepost, figure));
        this.windowSystem.AddWindow(this.mainWindow);

        // Subscribe last. If the constructor throws, Dispose is never called and subscriptions would leak.
        CommandManager.AddHandler(CommandName, new CommandInfo(this.OnCommand)
        {
            HelpMessage = "Open the main window. Add the link of a glamour to import it, or \"stop\" to end an errand that the plugin runs for you.",
        });
        AddonLifecycle.RegisterListener(AddonEvent.PostSetup, "RetainerList", this.OnRetainerList);
        AddonLifecycle.RegisterListener(AddonEvent.PostSetup, OwnedItems.SaddlebagWindows, this.OnSaddlebagOpening);
        AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, StorageWindows, this.OnStorageClosing);
        ClientState.Logout += this.OnLogout;
        DutyState.DutyCompleted += this.OnDutyCompleted;
        ChatGui.LogMessage += this.OnLogMessage;
        Framework.Update += this.OnUpdate;
        PluginInterface.UiBuilder.Draw += this.windowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi += this.ToggleMainUi;
#if DEBUG
        Framework.RunOnFrameworkThread(() => this.owned.Read()); // writes what it finds to the log
#endif
    }

    public void Dispose()
    {
        this.runner.Stop("The plugin was closed.");
        PluginInterface.UiBuilder.OpenMainUi -= this.ToggleMainUi;
        PluginInterface.UiBuilder.Draw -= this.windowSystem.Draw;
        Framework.Update -= this.OnUpdate;
        ChatGui.LogMessage -= this.OnLogMessage;
        AddonLifecycle.UnregisterListener(this.OnRetainerList, this.OnSaddlebagOpening, this.OnStorageClosing);
        DutyState.DutyCompleted -= this.OnDutyCompleted;
        ClientState.Logout -= this.OnLogout;
        CommandManager.RemoveHandler(CommandName);
        this.windowSystem.RemoveAllWindows();
        this.preview.Dispose();
        this.photos.Dispose();
        this.portraits.Dispose();
        this.shelf.Dispose();
        this.galleryLettering.Dispose();
        this.lettering.Dispose();
        this.art.Dispose();
        this.linkReader.Dispose();
        this.universalis.Dispose();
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
        DataManager.GetExcelSheet<Glasses>(),
        DataManager.GetExcelSheet<FittingShopItemSet>());

    private static WayFinder CreateWayFinder()
    {
        try
        {
            var watch = Stopwatch.StartNew();
            var finder = new WayFinder(DataManager.GameData);
            Log.Information("Read how to get things in {Time} ms", watch.ElapsedMilliseconds);
            return finder;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Could not read how to get things");
            throw;
        }
    }

    private static Wardrobe CreateWardrobe() => new(
        DataManager.GetExcelSheet<Item>(),
        DataManager.GetExcelSheet<Item>(ClientLanguage.English),
        DataManager.GetExcelSheet<Glasses>(),
        DataManager.GetExcelSheet<Ornament>(),
        DataManager.GetExcelSheet<ClassJob>(),
        DataManager.GetExcelSheet<RawRow>(name: "ClassJobCategory"),
        DataManager.GetExcelSheet<EquipSlotCategory>(),
        DataManager.GetExcelSheet<EquipRaceCategory>());

    internal static PlateMaker CreatePlateMaker(IPlateWindow window)
    {
        var items = DataManager.GetExcelSheet<Item>();
        var stains = DataManager.GetExcelSheet<Stain>();
        return new PlateMaker(window, item => items.GetRowOrDefault(item)?.DyeCount ?? 0, dye => PlatePlan.DyesFor(stains.GetRow(dye)), () => Environment.TickCount64, line => Log.Information("{Line}", line));
    }

    private Crew CreateCrew() => new(
        this.adventurer,
        this.traveller,
        new GameMarketBoard(ObjectTable, DataManager),
        new AutoDutyHelper(PluginInterface, CommandManager),
        new KnightshopperHelper(PluginInterface, Log),
        new QuestionableHelper(PluginInterface),
        this.prices,
        duty => DutyFacts.Read(DataManager.GameData, duty),
        world => DataManager.GetExcelSheet<World>().GetRowOrDefault(world)?.Name.ToString() ?? "another world",
        item => this.purses.Value.TryGetValue(item, out var purse) ? purse : null,
        new Hush(PluginInterface).Set,
        this.rewards.Want,
        line => Log.Information("{Line}", line));

    // At a summoning bell, also while the window is closed.
    private void OnRetainerList(AddonEvent type, AddonArgs args) => this.owned.LearnRetainers();

    private void OnSaddlebagOpening(AddonEvent type, AddonArgs args) => this.owned.OnSaddlebagOpening();

    // Also while the window of the plugin is closed.
    private void OnStorageClosing(AddonEvent type, AddonArgs args)
    {
        if (OwnedItems.SaddlebagWindows.Contains(args.AddonName))
            this.owned.OnSaddlebagClosing();
        this.owned.Read();
    }

    private void OnLogout(int type, int code)
    {
        if (!this.traveller.IsOnTheWay) // the way to another data center may look like this
            this.runner.Stop("You logged out.");
        this.owned.OnLogout();
    }

    private void OnDutyCompleted(IDutyStateEventArgs args) => this.adventurer.OnDutyDone();

    private void OnLogMessage(ILogMessage message)
    {
        this.runner.Hear(message.LogMessageId);
        if (message.LogMessageId != PlateSaved)
            return;
        message.TryGetIntParameter(0, out var number);
        Log.Information("The game says that it saved plate {Number}", number);
        this.plateMaker.OnSaved(number - 1);
    }

    private void OnUpdate(IFramework framework)
    {
        if (Environment.TickCount64 < this.nextUpdate)
            return;
        this.nextUpdate = Environment.TickCount64 + 100;
        this.plateMaker.Update();
        this.runner.Update();
        this.prices.Update();
    }

    private void ToggleMainUi() => this.mainWindow.Toggle();

    private void OnCommand(string command, string arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments))
            this.mainWindow.Toggle();
        else if (arguments.Trim().Equals("stop", StringComparison.OrdinalIgnoreCase))
            this.runner.Stop();
        else
            this.mainWindow.OpenWith(arguments);
    }
}
