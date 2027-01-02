using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Style;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Lumina;
using Lumina.Data;
using Lumina.Data.Files;
using Lumina.Excel;
using TailorsErrands;
using TailorsErrands.Automation;
using TailorsErrands.Character;
using TailorsErrands.Gallery;
using TailorsErrands.Looks;
using TailorsErrands.Owned;
using TailorsErrands.Pages;
using TailorsErrands.Plates;
using TailorsErrands.Ways;
using TailorsErrands.Windows;

/// <summary>Stands in for a service of Dalamud: answers what it is told to, and nothing for the rest.</summary>
public class Fake : DispatchProxy
{
    private Func<MethodInfo, object?[], object?> answer = (_, _) => null;

    public static T Of<T>(Func<MethodInfo, object?[], object?> answer)
        where T : class
    {
        var fake = Create<T, Fake>();
        ((Fake)(object)fake).answer = answer;
        return fake;
    }

    protected override object? Invoke(MethodInfo? method, object?[]? args)
        => this.answer(method!, args ?? []) ?? (method!.ReturnType is { IsValueType: true } type && type != typeof(void) ? Activator.CreateInstance(type) : null);
}

/// <summary>The game data. Not a <see cref="Fake"/>, because .NET cannot make one of methods with these type rules.</summary>
internal sealed class Sheets(GameData game) : IDataManager
{
    public Dalamud.Game.ClientLanguage Language => Dalamud.Game.ClientLanguage.English;

    public GameData GameData => game;

    public ExcelModule Excel => game.Excel;

    public bool HasModifiedGameDataFiles => false;

    public ExcelSheet<T> GetExcelSheet<T>(Dalamud.Game.ClientLanguage? language = null, string? name = null)
        where T : struct, IExcelRow<T> => game.GetExcelSheet<T>(Lumina.Data.Language.English, name)!;

    public SubrowExcelSheet<T> GetSubrowExcelSheet<T>(Dalamud.Game.ClientLanguage? language = null, string? name = null)
        where T : struct, IExcelSubrow<T> => game.GetSubrowExcelSheet<T>(Lumina.Data.Language.English, name)!;

    public FileResource? GetFile(string path) => game.GetFile(path);

    public T? GetFile<T>(string path)
        where T : FileResource => game.GetFile<T>(path);

    public Task<T> GetFileAsync<T>(string path, CancellationToken cancellationToken)
        where T : FileResource => Task.FromResult(game.GetFile<T>(path)!);

    public bool FileExists(string path) => game.FileExists(path);
}

/// <summary>The letters of a design in one size.</summary>
internal sealed unsafe class Letters(float scale, IReadOnlyList<Face> faces) : ILettering
{
    private static readonly GCHandle Ranges = GCHandle.Alloc(Lettering.Ranges, GCHandleType.Pinned);

    // Where the font wants two letters closer together.
    private static readonly Func<ImFontConfigPtr, IEnumerable<(char Left, char Right, float Distance)>> Pairs = typeof(SafeFontConfig).Assembly
        .GetType("Dalamud.Interface.ManagedFontAtlas.Internals.TrueTypeUtils")!.GetMethod("ExtractHorizontalPairAdjustments")!.CreateDelegate<Func<ImFontConfigPtr, IEnumerable<(char, char, float)>>>();

    // The way Dalamud does it, so a text takes as much room as in the game.
    private readonly ImFontPtr[] fonts = faces.Select(face =>
    {
        using var stream = typeof(Lettering).Assembly.GetManifestResourceStream(face.File)!;
        var config = Lettering.Config(face, scale).Raw;
        config.FontData = ImGui.MemAlloc((nuint)stream.Length); // ImGui gives it back
        config.FontDataSize = (int)stream.Length;
        config.GlyphRanges = (ushort*)Ranges.AddrOfPinnedObject();
        stream.ReadExactly(new Span<byte>(config.FontData, config.FontDataSize));
        var font = ImGui.GetIO().Fonts.AddFont(config);
        foreach (var (left, right, distance) in Pairs(config).Where(pair => Lettering.Covers($"{pair.Left}{pair.Right}")))
            font.AddKerningPair(left, right, distance * config.SizePixels);
        return font;
    }).ToArray();

    public bool Want(float wanted) => true;

    public IDisposable Push(int face)
    {
        ImGui.PushFont(this.fonts[face]);
        return new Pushed();
    }

    private sealed class Pushed : IDisposable
    {
        public void Dispose() => ImGui.PopFont();
    }
}

/// <summary>A clipboard of its own, so that the one of the computer keeps what is in it.</summary>
internal static unsafe class Clipboard
{
    private static byte* text = Keep(string.Empty);

    public static void Use(ImGuiIOPtr io)
    {
        io.GetClipboardTextFn = (delegate* unmanaged[Cdecl]<void*, byte*>)&Get;
        io.SetClipboardTextFn = (delegate* unmanaged[Cdecl]<void*, byte*, void>)&Set;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte* Get(void* user) => text;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Set(void* user, byte* next)
    {
        var copy = Keep(Marshal.PtrToStringUTF8((nint)next) ?? string.Empty);
        Marshal.FreeCoTaskMem((nint)text);
        text = copy;
    }

    private static byte* Keep(string words) => (byte*)Marshal.StringToCoTaskMemUTF8(words);
}

internal static unsafe class Preview
{
    private static readonly string[] SolidParts = [.. from name in (string[])["cream", "cream-lit", "purple", "purple-lit", "mark-good", "mark-none", "mark-old", "mark-wait", "mark-elsewhere"] from size in (string[])["", "-small"] select name + size];

    public static void Draw(string[] args)
    {
        var scale = args.Length > 1 ? float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : 1;
        string[] starts = args.Length > 2 ? args[2].TrimStart('-').Split(',') : [string.Empty];
        var others = args.Length > 2 && args[2].StartsWith('-');
        var inGallery = starts.All(start => start.StartsWith("g-", StringComparison.Ordinal)) && !others; // the scenes of the other design
        var (design, corner) = inGallery ? (Easel.Size, Vector2.Zero) : (Art.Size, Art.Corner);
        int width = (int)MathF.Ceiling(design.X * scale), height = (int)MathF.Ceiling(design.Y * scale);
        var draws = args[0] != "none";
        if (draws)
            Directory.CreateDirectory(args[0]);
        var launcher = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher");
        using var settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(launcher, "launcherConfigV3.json")));
        var game = new GameData(
            Path.Combine(settings.RootElement.GetProperty("GamePath").GetString()!, "game", "sqpack"),
            new LuminaOptions { DefaultExcelLanguage = Language.English, PanicOnSheetChecksumMismatch = false });

        ImGui.CreateContext();
        var io = ImGui.GetIO();
        io.IniFilename = null;
        Clipboard.Use(io);
        io.DisplaySize = new Vector2(Math.Max(width, 1920), Math.Max(height, 1080));
        io.DeltaTime = 1 / 60f;
        StyleModelV1.DalamudStandard.Apply();
        var fonts = Directory.GetDirectories(Path.Combine(launcher, "dalamudAssets")).Select(d => Path.Combine(d, "UIRes")).First(d => File.Exists(Path.Combine(d, "NotoSansCJKjp-Medium.otf")));
        ushort[] letters = [0x20, 0xFF, 0x2010, 0x2044, 0x3040, 0x30FF, 0x4E00, 0x9FFF, 0];
        var pin = GCHandle.Alloc(letters, GCHandleType.Pinned); // ImGui reads the range when it builds
        io.Fonts.AddFontFromFileTTF(Path.Combine(fonts, "NotoSansCJKjp-Medium.otf"), 17, null, (ushort*)pin.AddrOfPinnedObject());
        var lettering = new Letters(scale, Lettering.Book);
        var galleryLettering = new Letters(scale, Easel.Faces);
        io.Fonts.Build();
        var textures = Enumerable.Range(0, io.Fonts.Textures.Size).Select(i => Renderer.Atlas(io.Fonts, i)).ToList();
        var overlaps = new Overlaps(io.Fonts);
        pin.Free();

        // What the window asks of Dalamud.
        var data = new Sheets(game);
        Set(nameof(Plugin.DataManager), data);
        var gameTextures = new Dictionary<string, ISharedImmediateTexture>();
        var textureProvider = Fake.Of<ITextureProvider>((method, given) => method.Name switch
        {
            "GetFromGameIcon" => Icon(((GameIconLookup)given[0]!).IconId),
            "GetFromGame" => FromGame((string)given[0]!),
            "CreateFromRawAsync" => Task.FromResult(Copy((RawImageSpecification)given[0]!, (ReadOnlyMemory<byte>)given[1]!)),
            _ => null,
        });
        Set(nameof(Plugin.TextureProvider), textureProvider);
        var log = Fake.Of<IPluginLog>((method, given) =>
        {
            if (method.Name is "Error" or "Warning")
                Console.WriteLine(string.Join(" ", given));
            return null;
        });
        Set(nameof(Plugin.Log), log);
        var saves = 0; // nothing is written
        Set(nameof(Plugin.PluginInterface), Fake.Of<IDalamudPluginInterface>((method, _) => method.Name == "SavePluginConfig" ? saves++ : null));

        var saved = File.ReadAllText(Path.Combine(launcher, "pluginConfigs", "TailorsErrands.json"));
        var configuration = Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>(saved)!;
        configuration.Layout = inGallery ? Layout.Gallery : Layout.Book;
        configuration.WindowScale = configuration.GalleryScale = scale;
        configuration.GalleryColours = 0;

        // What the clicks below try needs a look with many pieces first, wherever the player has it by now.
        configuration.Looks.Sort((a, b) => (GearIn(b), b.Added).CompareTo((GearIn(a), a.Added)));
        configuration.Looks.ForEach(look => look.Pieces.ForEach(piece => piece.Removed = false));
        static int GearIn(Look look) => look.Pieces.Count(piece => piece.Kind == PieceKind.Gear);
        var create = typeof(Plugin).GetMethod("CreateTags", BindingFlags.NonPublic | BindingFlags.Static)!.CreateDelegate<Func<ItemTags>>();

        // One of each: ready, in several places, with a retainer, missing.
        var having = new Belongings();
        var gear = configuration.Looks.SelectMany(look => look.Pieces.Where(piece => piece.Kind == PieceKind.Gear).Select((piece, at) => (piece.Id, at % 5))).ToList();
        foreach (var (item, at) in gear)
        {
            if (at == 0)
                having.Add(item, new Place(Storage.GlamourDresser));
            if (at == 1)
                having.Add(item, new Place(Storage.ArmouryChest));
            if (at is 1 or 3)
                having.Add(item, new Place(Storage.Retainer, "Seamstress"));
        }

        having.Add(44262, new Place(Storage.Inventory)); // unlocks the Rose-colored Spectacles
        Sources((Storage.GlamourDresser, "", Freshness.Current), (Storage.Armoire, "", Freshness.Current), (Storage.Saddlebag, "", Freshness.Current), (Storage.Retainer, "Seamstress", Freshness.Current), (Storage.Retainer, "Weaver", Freshness.Current));
        Belongings? now = having;
        (ImTextureID, Vector2)? character = null;
        string? problem = null;
        var camera = new PreviewCamera();
        var preview = Fake.Of<ICharacterPreview>((method, _) => method.Name switch { "Show" => character, "get_Problem" => problem, "get_Camera" => camera, _ => null });
        var pictures = new LookPictures(Path.Combine(launcher, "pluginConfigs", "TailorsErrands", "looks")); // only read in here
        var art = new Art(textureProvider, log);
        var photos = new CardPhotos(textureProvider, data, log);
        var stage = new Stage(art, lettering);
        var createFinder = typeof(Plugin).GetMethod("CreateWayFinder", BindingFlags.NonPublic | BindingFlags.Static)!.CreateDelegate<Func<WayFinder>>();
        List<WornPiece> worn = [];
        Wearer? wearer = new Wearer(8, 1);
        Func<Need, bool?> has = Pretend;
        var level = 90u;
        var gil = 1_203_000u;
        var player = Fake.Of<IPlayer>((method, given) => method.Name switch
        {
            "Read" => now,
            "Wearer" => wearer,
            "Worn" => worn,
            "Has" => has((Need)given[0]!),
            "CountOf" => CountOf((uint)given[0]!),
            "get_Level" => level,
            _ => null,
        });
        var market = new PretendMarket { Knows = Priced };
        var book = new WayBook(createFinder, player, market);
        var pieces = new PieceFacts(create, book);
        var names = new EnglishNames(data);
        var shown = string.Empty; // the last window of the game that was asked for
        var guidepost = new Guidepost(book, Fake.Of<IGuide>((method, given) => shown = $"{method.Name} {given[0]}"));
        var ways = new WayTrail(pieces, book, names);
        var me = new PretendAdventurer();
        var board = new PretendBoard(me);
        var traveller = new PretendTraveller(me, board);
        var helper = new PretendHelper(me);
        var shopper = new PretendShopper(me);
        var quests = new PretendQuests(me);
        var purses = Purses.Read(game);
        var moment = 0L;
        var runner = new Runner(() => moment, _ => { }, _ => { });
        var crew = new Crew(me, traveller, board, helper, shopper, quests, market, duty => DutyFacts.Read(game, duty), world => data.GetExcelSheet<Lumina.Excel.Sheets.World>().GetRow(world).Name.ToString(), item => purses.TryGetValue(item, out var purse) ? purse : null, _ => { }, _ => { }, _ => { });
        var runs = new RunDesk(pieces, book, runner, crew, configuration);
        var createMatcher = typeof(Plugin).GetMethod("CreateMatcher", BindingFlags.NonPublic | BindingFlags.Static)!.CreateDelegate<Func<LookMatcher>>();
        var importer = new LookImporter(new LinkReader(), createMatcher);
        var pretend = new PretendPlates();
        var maker = Plugin.CreatePlateMaker(pretend);
        var plates = new PlateDesk(pieces, maker, item => item % 2 == 0);
        var createWardrobe = typeof(Plugin).GetMethod("CreateWardrobe", BindingFlags.NonPublic | BindingFlags.Static)!.CreateDelegate<Func<Wardrobe>>();
        var session = new Session(configuration, importer, pieces, new ErrandPlan(pieces, book, names), ways, runs, plates, pictures, player, createWardrobe, names);
        var frame = new WindowFrame(configuration);
        var figure = new Figure(preview);
        var bound = new Book(stage, session, frame, book, guidepost, figure, pictures, photos);
        var shelf = new Shelf(textureProvider, log);
        var portraits = new Portraits(textureProvider, data, pictures, log);
        var easel = new Easel(shelf, galleryLettering);
        var places = new Places(easel);
        bound.Seen = stage.Seen = places.See;
        var window = new MainWindow(session, frame, bound, new GalleryDesign(easel, portraits, session, frame, book, guidepost, figure));
        window.OnOpen();
        ((Task)typeof(PieceFacts).GetField("tags", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(pieces)!).Wait();
        while (book.Finder == null && !book.Failed)
            Thread.Sleep(10);

        var looks = configuration.Looks.ToList();
        if (inGallery)
        {
            new GalleryScenes
            {
                Places = places, Session = session, Configuration = configuration, Looks = looks, Book = book, Names = names, Data = data, Market = market, Importer = importer, Frame = frame,
                Runner = runner, Me = me, Board = board, Traveller = traveller, Helper = helper, Shopper = shopper, Quests = quests, Plates = pretend, Maker = maker, Having = having, Worn = worn, Camera = camera,
                Shot = Shot, Click = Click, Draw = Frame, Type = Type, Point = Point, Sources = Sources, IsWanted = IsWanted,
                Know = (things, can, high, money) => (now, has, level, gil) = (things, can ?? Pretend, high, money),
                Wear = look => character = look != null && pictures.Find(look) is { } photo ? (Load(photo).Handle, Vector2.One) : null,
                Hinder = words => problem = words,
                BeSomebody = who => wearer = who,
                Pass = times =>
                {
                    for (var i = 0; i < times; i++, moment += 100)
                    {
                        helper.Tick();
                        traveller.Tick();
                        shopper.Tick();
                        quests.Tick();
                        runner.Update();
                    }
                },
                Asked = () => shown,
                Saves = () => saves,
            }.Run();
            return;
        }

        TrySettings();
        Shot("catalog", -1);
        Shot("hover-card", -1, new Vector2(640, 450));
        Shot("hover-paste", -1, new Vector2(1160, 110));
        Shot("hover-scissors", -1, new Vector2(148, 441));
        for (var i = 0; i < looks.Count; i++)
        {
            Dress(i);
            Shot($"look-{i + 1}", i, i == 0 ? new Vector2(400, 600) : null);
        }

        DrawWays();
        DrawErrands();
        DrawRuns();
        RemovePieces();
        MoveCharacter();
        DrawPlates();
        DrawAtelier();

        character = null;
        Shot("dressing", 0);
        problem = "Your character shows up here outside of duties, cutscenes and group pose.";
        Shot("no-character", 0);

        var photosBefore = looks.Select(look => look.Picture).ToList();
        looks.ForEach(look => look.Picture = string.Empty);
        Shot("catalog-new", -1);
        looks.Zip(photosBefore).ToList().ForEach(pair => pair.First.Picture = pair.Second);
        configuration.Looks.Insert(0, new Look { Title = "The Extraordinarily Long Name of a Glamour", Author = "Somebody With A Very Long Name", Pieces = looks[0].Pieces, Picture = looks[1].Picture });
        configuration.Looks.Insert(1, new Look { Title = "雪の国の仕立て屋", Author = "お針子さん", Pieces = looks[1].Pieces, Picture = looks[0].Picture });
        configuration.Looks.Insert(2, new Look { Pieces = looks[2].Pieces.Take(1).ToList() });
        Shot("nine-1", -1);
        Page(1);
        Shot("nine-2", -1);
        Page(0);
        configuration.Looks.RemoveRange(0, 3);

        Sources((Storage.GlamourDresser, "", Freshness.Current), (Storage.Armoire, "", Freshness.Earlier), (Storage.Saddlebag, "", Freshness.Never), (Storage.Retainer, "Seamstress", Freshness.Earlier));
        Shot("sync-old", -1);
        session.ShowStores = true;
        Shot("sync-list", -1);
        session.ShowStores = false;
        now = null;
        Shot("logged-out", -1);

        now = having;
        importer.Take("something else");
        Shot("note-message", -1);
        Shot("note-look", 0);
        Click(new Vector2(636, 636)); // OK, in front of the list of pieces
        if (importer.Message.Length > 0)
            throw new InvalidOperationException("The note does not go away");
        var waits = typeof(LookImporter).GetProperty("WaitsForPage")!;
        waits.SetValue(importer, EorzeaCollection.ReadLink("https://ffxiv.eorzeacollection.com/glamour/1/a-look"));
        typeof(LookImporter).GetProperty("Message")!.SetValue(importer, "Eorzea Collection only lets browsers read this page.");
        ImGui.SetClipboardText(string.Empty);
        Shot("note-page", -1);
        importer.StopWaiting();
        configuration.Looks.Clear();
        Shot("first-use", -1);

        void Dress(int look) => character = pictures.Find(looks[look]) is { } photo ? (Load(photo).Handle, Vector2.One) : null;

        // Somebody in the middle of the story, who is good with a needle and has not opened their achievements.
        const string KnightshopperHelperWords = "Knightshopper has to allow it first: type /knightshopper, open its settings and add TailorsErrands under IPC.";
        static bool? Pretend(Need need) => need.Kind switch
        {
            NeedKind.Achievement => null,
            NeedKind.Event or NeedKind.Book or NeedKind.Series => false,
            NeedKind.Quest => need.Id % 3 != 0,
            NeedKind.Duty => need.Id % 4 != 0,
            NeedKind.Level => need.Id % 1000 < 90,
            _ => true,
        };

        // Many things are cheaper on another world, some are only sold there, and some nowhere.
        static Quote? Priced(uint item)
        {
            var dice = item * 7919 % 97;
            uint price = 900 + (dice * dice * 60), near = 57 + (dice % 8 is 1 or 4 or 5 ? 0 : dice % 3 * 8);
            var seen = DateTime.UtcNow.AddMinutes(-Math.Pow(dice, 2.2));
            Listing here = new(price * (1 + (dice % 4)), 63, seen), away = new(price, near, seen), far = new(price / 3, 406, seen);
            return dice % 10 == 9 ? new Quote(null, null, dice % 4 == 1 ? null : far) : new Quote(dice % 7 == 3 ? null : here, away, away);
        }

        // Some of every currency, and what is in the bags.
        uint CountOf(uint item)
            => item == Price.Gil ? gil : data.GetExcelSheet<Lumina.Excel.Sheets.Item>().GetRowOrDefault(item) is { ItemUICategory.RowId: 100, StackSize: var most } && gil > 0 ? Math.Min(most / 4, 100_000) : now?.CountOf(item) ?? 0;

        // What is left to do, for each look of the player and somebody who has nothing for it. Then for somebody who has some of it, and what the clicks do.
        void DrawErrands()
        {
            const string FirstOne = "errands-";
            if (!IsWanted(FirstOne))
                return;
            Vector2 tab = new(740, 338), list = new(800, 640), back = new(290, 283), button = new(989, 422), gain = new(720, 477);
            var nothing = new Belongings();
            nothing.Sources.AddRange(having.Sources);
            now = nothing;
            (has, level) = (need => need.Kind is not (NeedKind.Event or NeedKind.Series), 100);
            foreach (var (i, look) in looks.Index())
            {
                Dress(i);
                Open(look);
                Shot($"errands-{i + 1}", -2);
                Scroll(-100);
                Shot($"errands-{i + 1}-end", -2);
            }

            // Early in the story and with little money.
            (has, level, gil) = (need => need.Kind switch { NeedKind.Quest => need.Id < 66000, NeedKind.QuestOpen => true, NeedKind.Achievement => null, NeedKind.Zone => need.Id < 500, _ => false }, 60, 0);
            Dress(0);
            Open(looks[0]);
            Shot("errands-early", -2);
            Scroll(-6);
            Shot("errands-early-more", -2);
            (has, level, gil) = (Pretend, 90, 1_203_000);
            now = having;
            Shot("errands-some", -2);
            Scroll(-100);
            Shot("errands-some-end", -2);
            var before = having.Sources.ToList();
            Sources((Storage.GlamourDresser, "", Freshness.Current), (Storage.Armoire, "", Freshness.Never), (Storage.Saddlebag, "", Freshness.Never), (Storage.Retainer, "Seamstress", Freshness.Earlier));
            Scroll(100);
            Shot("errands-unread", -2);
            having.Sources.Clear();
            having.Sources.AddRange(before);
            now = null;
            Shot("errands-logged-out", -2);

            // From an errand to the map, and to the page about what it brings.
            now = nothing;
            (has, level) = (need => need.Kind is not (NeedKind.Event or NeedKind.Series), 100);
            Open(looks[0]);
            Scroll(100);
            Press("Map");
            Same("the button of an errand", "ShowOnMap Varsarudh, Old Sharlayan (11.8, 9.9)", shown);
            Shot("errands-hover", -2, gain);
            Click(gain);
            Same("what it brings", true, ways.IsOpen(looks[0]));
            Shot("errands-gain", -2);
            Click(back);
            shown = string.Empty;
            Press("Map");
            Same("back to the errands", "ShowOnMap Varsarudh, Old Sharlayan (11.8, 9.9)", shown);

            // Somebody who has everything, in some way.
            var glasses = looks.SelectMany(look => look.Pieces).First(piece => piece.Kind == PieceKind.Facewear);
            var almost = new Look { Title = "Almost there", Pieces = [Gear(26461), Gear(33069), Gear(45048), glasses] };
            var other = book.Finder!.LikeIt(26461).First();
            now = new Belongings();
            now.Sources.AddRange(having.Sources);
            now.Add(other, new Place(Storage.GlamourDresser));
            now.Add(book.Of(33069).First(option => option.Way.Container != 0).Way.Container, new Place(Storage.Inventory));
            now.Add(45048, new Place(Storage.Retainer, "Seamstress"));
            now.Add(44262, new Place(Storage.Inventory));
            configuration.Looks.Add(almost);
            Open(almost);
            Shot("errands-almost", -2);
            Scroll(-100);
            Shot("errands-almost-end", -2);
            Scroll(100);
            saves = 0;
            Click(new Vector2(995, 459));
            Same("the one the player has", other, almost.Pieces[0].Id);
            Same("its name", names.Of(PieceKind.Gear, other), almost.Pieces[0].Name);
            Same("the look is saved", 1, saves);
            Shot("errands-almost-less", -2);
            now = new Belongings();
            now.Sources.AddRange(having.Sources);
            almost.Pieces.ForEach(piece => now.Add(piece.Id, new Place(Storage.GlamourDresser)));
            now.AddUnlocked(PieceKind.Facewear, glasses.Id);
            Shot("errands-none", -2);

            // Pieces that are only on the market board, with their prices and without.
            now = new Belongings();
            now.Sources.AddRange(having.Sources);
            var prices = market.Knows;
            var traded = data.GetExcelSheet<Lumina.Excel.Sheets.Item>().Where(WayFinder.IsPiece).Select(item => item.RowId)
                .Where(item => book.Finder!.Of(item) is [{ Kind: WayKind.MarketBoard }] && !book.Finder.LikeIt(item).Any()).Where((_, i) => i % 9 == 4).Take(8).ToList();
            var bought = new Look { Title = "Only for gil", Pieces = [.. traded.Select(Gear)] };
            configuration.Looks.Add(bought);
            Open(bought);
            Shot("errands-market", -2);
            Scroll(-100);
            Shot("errands-market-end", -2);
            Scroll(100);
            session.Open = bought;
            Click(new Vector2(630, 338));
            Shot("errands-market-list", -2);
            foreach (var (state, name) in new[] { (MarketState.Asking, "asking"), (MarketState.Silent, "silent"), (MarketState.Ready, "unknown"), (MarketState.Off, "off") })
            {
                (market.Knows, market.State) = (item => state == MarketState.Ready && item == traded[0] ? prices(item) : null, state);
                market.Version++;
                Click(tab);
                Shot($"errands-market-{name}", -2);
                ways.Open(bought, bought.Pieces[1]);
                Shot($"errands-market-{name}-one", -2);
                Click(back);
            }

            (market.Knows, market.State) = (prices, MarketState.Ready);
            market.Version++;
            configuration.Looks.Remove(bought);
            session.Open = almost;

            // Before everything is read, and when that is not possible.
            var reading = typeof(WayBook).GetField("finder", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var done = reading.GetValue(book);
            reading.SetValue(book, new TaskCompletionSource<WayFinder>().Task);
            Shot("errands-reading", -2);
            reading.SetValue(book, Task.FromException<WayFinder>(new IOException()));
            Shot("errands-failed", -2);
            reading.SetValue(book, done);
            configuration.Looks.Remove(almost);
            (has, level, now) = (Pretend, 90, having);

            LookPiece Gear(uint item) => new() { Kind = PieceKind.Gear, Id = item, Name = names.Of(PieceKind.Gear, item) };

            void Open(Look look)
            {
                session.Open = look;
                Click(tab);
            }

            void Scroll(float steps)
            {
                Point(list);
                io.MouseWheel = steps;
                Frame();
                Frame();
            }
        }

        // An errand that the plugin runs: what it asks before, and how it goes.
        void DrawRuns()
        {
            const string FirstOne = "run-";
            if (!IsWanted(FirstOne))
                return;
            Vector2 tab = new(740, 338), button = new(1005, 422), back = new(290, 283), start = new(578, 764);
            var nothing = new Belongings();
            nothing.Sources.AddRange(having.Sources);
            (has, level, now) = (need => need.Kind is not (NeedKind.Event or NeedKind.Series), 100, nothing);
            Dress(0);

            var traded = data.GetExcelSheet<Lumina.Excel.Sheets.Item>().Where(WayFinder.IsPiece).Select(item => item.RowId)
                .Where(item => book.Finder!.Of(item) is [{ Kind: WayKind.MarketBoard }] && !book.Finder.LikeIt(item).Any()).Where((_, i) => i % 9 == 4).Take(8).ToList();
            var bought = new Look { Title = "Only for gil", Pieces = [.. traded.Select(Gear)] };
            configuration.Looks.Add(bought);
            session.Open = bought;
            Click(tab);
            Shot("run-buy-button", -2, button);
            Click(button);
            Shot("run-buy-ask", -2);
            Same("it asks first", true, runs.IsAsking && !runner.IsWorking);
            traveller.IsThere = board.IsNear = false;
            Shot("run-buy-obstacle", -2);
            Press("Buy");
            Same("nothing starts while something is in the way", false, runner.IsWorking);
            traveller.IsThere = true;
            Press("Cancel");
            Same("the player does not want to", false, runs.IsAsking);
            Click(button);
            Press("choice 2"); // up to 25% more
            Press($"pick {runs.Question!.Picks[1].Item}");
            Shot("run-buy-chosen", -2, Middle("choice 1"));
            Same("what the player left out", "True False True", string.Join(" ", runs.Question!.Picks.Select(pick => pick.IsOn)));
            Press($"pick {runs.Question!.Picks[1].Item}");
            Press("Buy");
            Same("the errand runs", "Working Shopping on the market board", $"{runner.State} {runner.Job?.Title}");
            Same("what the player chose the last time", 25, configuration.ExtraCost);
            Shot("run-buy-begins", -2);
            var goals = runner.Job!.Goals;
            (goals[0].Got, goals[0].Note, goals[1].IsNext) = (goals[0].Count, "Bought for 672,480 gil", true);
            traveller.GoToWorld(65);
            runner.Update();
            Shot("run-buy-going", -2);
            Click(back);
            Same("no way back while it runs", true, runs.IsOpen(bought));
            (goals[1].IsNext, goals[1].Note) = (false, "It costs 48,300 gil now. You agreed to 37,425 gil.");
            Click(new Vector2(630, 881));
            Same("the player stops it", "Stopped You stopped it.", $"{runner.State} {runner.Problem}");
            Shot("run-buy-stopped", -2);
            Click(new Vector2(610, 881));
            Same("back to the errands", "False Idle", $"{runs.IsOpen(bought)} {runner.State}");
            configuration.Looks.Remove(bought);

            // Duties, for somebody at level 100 and then for others.
            var dropped = data.GetExcelSheet<Lumina.Excel.Sheets.Item>().Where(WayFinder.IsPiece).Select(item => item.RowId)
                .Where(item => book.Finder!.Of(item) is [{ Duty: not 0 and var duty, Kind: WayKind.Duty }, ..] && DutyFacts.Read(game, duty) is { HasNpcs: true }).Where((_, i) => i % 400 == 7).Take(5).ToList();
            var fought = new Look { Title = "Only for the brave", Pieces = [.. dropped.Select(Gear)] };
            configuration.Looks.Add(fought);
            session.Open = fought;
            Click(tab);
            Shot("run-duty-buttons", -2);
            Click(button);
            Shot("run-duty-ask", -2);
            Click(new Vector2(560, 638)); // alone
            Shot("run-duty-alone", -2);
            (me.Level, me.Party) = (75, 3);
            Shot("run-duty-party", -2);
            me.Level = 0;
            Shot("run-duty-hammer", -2);
            (me.Level, me.Party) = (100, 1);
            helper.Obstacle = "AutoDuty cannot walk without the plugin MappingTheRealm or vnavmesh.";
            Shot("run-duty-obstacle", -2);
            helper.Obstacle = string.Empty;
            Click(start);
            Same("the farm runs", "Working Alone", $"{runner.State} {configuration.Company}");
            void Pass(int times)
            {
                for (var i = 0; i < times; i++, moment += 100)
                {
                    helper.Tick();
                    quests.Tick();
                    runner.Update();
                }
            }

            Pass(200);
            Shot("run-duty-runs", -2);
            var other = new Look { Title = "Another one", Pieces = fought.Pieces };
            configuration.Looks.Add(other);
            session.Open = other;
            Click(tab);
            Shot("run-busy", -2, button);
            Click(button);
            Same("one errand at a time", false, runs.IsAsking);
            configuration.Looks.Remove(other);
            session.Open = fought;
            helper.Loot = _ => [runner.Job!.Goals[0].Item];
            Pass(200);
            Same("the farm is done", "Done", runner.State.ToString());
            Shot("run-duty-done", -2);
            Click(new Vector2(610, 881));
            Same("back to the errands again", false, runs.IsOpen(fought));
            helper.Unknown.UnionWith(Enumerable.Range(0, 3000).Select(i => (uint)i));
            runs.Forget();
            Shot("run-duty-unknown", -2);
            helper.Unknown.Clear();
            runs.Forget();
            configuration.Looks.Remove(fought);

            // Somebody who sells things, and the quests they want first.
            var emperor = new Look { Title = "For the Emperor", Pieces = [.. GalleryScenes.Emperors(data).Select(Gear)] };
            configuration.Looks.Add(emperor);
            session.Open = emperor;
            Click(tab);
            Shot("run-visit-button", -2);
            Press("run");
            Press($"pick {runs.Question!.Picks[0].Item}");
            Shot("run-visit-ask", -2);
            shopper.Obstacle = KnightshopperHelperWords;
            Shot("run-visit-obstacle", -2);
            shopper.Obstacle = string.Empty;
            Press("Start");
            Same("only what is chosen", 3, runner.Job!.Goals.Count);
            Shot("run-visit-runs", -2);
            Press("Stop");
            Press("OK");
            has = need => need.Kind is not (NeedKind.Event or NeedKind.Series or NeedKind.Quest);
            ways.Open(emperor, emperor.Pieces[0]);
            Shot("run-quests-button", -2);
            Press("run");
            Shot("run-quests-ask", -2);
            Press("Start");
            Same("the quests begin", true, runner.Job is QuestRun);
            Pass(5);
            Shot("run-quests-runs", -2);
            Press("Stop");
            Press("OK");
            Same("back to the page it was on", true, ways.IsOpen(emperor));
            configuration.Looks.Remove(emperor);

            LookPiece Gear(uint item) => new() { Kind = PieceKind.Gear, Id = item, Name = names.Of(PieceKind.Gear, item) };
            (has, level, now) = (Pretend, 90, having);
        }

        // The page about a piece, for each kind of way.
        void DrawWays()
        {
            const string FirstOne = "ways-";
            if (!IsWanted(FirstOne))
                return;
            Dress(0);
            Vector2 back = new(290, 283), first = new(800, 390);
            uint[] some = [13775, 11784, 33953, 22762, 26461, 29387, 20507, 41586, 33069, 32649, 43288, 38224, 45048, 41582, 47926, 41579, 52413, 40108, 40347, 4245, 30176];
            var many = new Look { Title = "Some of each", Pieces = [.. some.Select(item => new LookPiece { Kind = PieceKind.Gear, Id = item, Name = names.Of(PieceKind.Gear, item), Dyes = [1, 0] })] };
            many.Pieces.Add(looks.SelectMany(look => look.Pieces).First(piece => piece.Kind == PieceKind.Facewear));
            configuration.Looks.Add(many);
            Shot("ways-list", configuration.Looks.Count - 1, first);
            foreach (var piece in many.Pieces)
            {
                ways.Open(many, piece);
                Shot($"ways-{piece.Id}", -2);
            }

            // To the coffer, on to what it is traded for, and back again step by step.
            many.Pieces.RemoveAll(piece => piece.Id != 33069);
            Click(first);
            Shot("ways-coffer-hover", -2, new Vector2(800, 430));
            Click(new Vector2(800, 430));
            Shot("ways-coffer", -2);
            Press("Map");
            Same("the button for the map", "ShowOnMap Enie, The Firmament (12.1, 14.0)", shown);
            Click(back);
            Same("one step back", true, ways.IsOpen(many));
            Click(back);
            Same("back to the look", false, ways.IsOpen(many));

            // Another piece that looks the same, first from the store and then one the player has.
            saves = 0;
            Click(first);
            Click(new Vector2(995, 518));
            Same("the one that looks the same", "25359 Boltfiend's Swallowtail", $"{many.Pieces[0].Id} {many.Pieces[0].Name}");
            Same("it is saved", 1, saves);
            Same("back to the look with it", false, ways.IsOpen(many));

            // What the player has can be better than any way: another piece that looks the same, and the coffer a piece comes in.
            var finder = book.Finder!;
            var coffer = book.Of(33069)[0].Way.Container;
            now = new Belongings();
            now.Add(finder.LikeIt(26461).First(), new Place(Storage.GlamourDresser));
            now.Add(coffer, new Place(Storage.Inventory));
            var gone = data.GetExcelSheet<Lumina.Excel.Sheets.Item>().First(item => WayFinder.IsPiece(item) && finder.IsGone(item.RowId)).RowId;
            some = [26461, 33069, gone, finder.LikeIt(40108).First(), 32649];
            many.Pieces = [.. some.Select(item => new LookPiece { Kind = PieceKind.Gear, Id = item, Name = names.Of(PieceKind.Gear, item) })];
            Shot("ways-instead", -2);
            foreach (var piece in many.Pieces.Take(4))
            {
                ways.Open(many, piece);
                Shot($"ways-instead-{piece.Id}", -2);
            }

            // Before everything is read, and when that is not possible.
            var reading = typeof(WayBook).GetField("finder", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var done = reading.GetValue(book);
            reading.SetValue(book, new TaskCompletionSource<WayFinder>().Task);
            Shot("ways-reading", -2);
            reading.SetValue(book, Task.FromException<WayFinder>(new IOException()));
            Shot("ways-failed", -2);
            Click(back);
            Shot("ways-reading-list", -2);
            reading.SetValue(book, done);
            now = having;
            configuration.Looks.Remove(many);
        }

        static void Same(string what, object wanted, object actual)
        {
            if (!wanted.Equals(actual))
                throw new InvalidOperationException($"{what}: {actual}, expected {wanted}");
        }

        // Takes pieces out of a look and puts them back by clicking, with rows of the same height and more of them than fit. Then what it looks like.
        void RemovePieces()
        {
            const string FirstOne = "pieces-";
            if (!IsWanted(FirstOne))
                return;
            Vector2 kept = new(630, 338), removed = new(860, 338), second = new(800, 466), last = new(800, 880), putBack = new(990, 397); // the first two are tabs
            var many = new Look { Pieces = [.. Enumerable.Range(0, 14).Select(number => new LookPiece { Name = $"Piece {number}" })] };
            saves = 0;
            session.Open = many;
            Click(second);
            Expect("a click without Ctrl", "", 0);
            Click(second, true);
            Expect("a click with Ctrl", "1", 1);
            Click(second, true);
            Expect("the piece that moved up", "1 2", 2);
            Click(last, true, -20);
            Expect("the last piece, reached with the wheel", "1 2 13", 3);
            Click(removed);
            Click(putBack, true);
            Expect("Put back", "2 13", 4);
            Click(new Vector2(300, 283)); // to the catalog
            session.Open = many;
            Click(second, true, 20);
            Expect("opened again, it lists what it is made of", "1 2 13", 5);

            var look = looks[0];
            Dress(0);
            io.KeyCtrl = true;
            Shot("pieces-ctrl", 0, second);
            io.KeyCtrl = false;
            look.Pieces.Index().ToList().ForEach(piece => piece.Item.Removed = piece.Index is 1 or 3);
            Shot("pieces-less", 0);
            Click(removed);
            Shot("pieces-removed", 0, putBack);
            look.Pieces.ForEach(piece => piece.Removed = false);
            Shot("pieces-removed-none", 0);
            look.Pieces.ForEach(piece => piece.Removed = true);
            Shot("pieces-removed-all", 0);
            Click(kept);
            Shot("pieces-none", 0);
            look.Pieces.ForEach(piece => piece.Removed = false);

            void Expect(string what, string places, int saved)
            {
                var actual = string.Join(" ", many.Pieces.Index().Where(piece => piece.Item.Removed).Select(piece => piece.Index));
                if (actual != places || saves != saved)
                    throw new InvalidOperationException($"{what}: removed [{actual}] and saved {saves} times, expected [{places}] and {saved}");
            }
        }

        // From one design to the other and back, each time with the settings of the one that is open.
        void TrySettings()
        {
            const string FirstOne = "settings-";
            if (!IsWanted(FirstOne))
                return;
            var medal = new Vector2(148, 729);
            Shot("settings-hover", -1, medal);
            Click(medal);
            Shot("settings-menu", -1, new Vector2(230, 800));
            Choose("Gallery and route");
            Same("the other design", Layout.Gallery, configuration.Layout);
            Point(null);
            Same("it is as large as it was the last time, or as small as it can be", MathF.Max(scale, 0.7f), frame.Scale);
            Choose("settings");
            Choose("The book");
            Same("back to the book", Layout.Book, configuration.Layout);
            Point(null);

            void Choose(string name)
            {
                Point(ImGui.GetMousePos() / scale + corner);
                var (from, to) = places.Find(name);
                Click((((from + to) / 2) / scale) + corner); // the mouse goes by the size of the book
            }
        }

        // What the mouse does with the character. The picture itself only changes in the game.
        void MoveCharacter()
        {
            const string FirstOne = "camera-";
            if (!IsWanted(FirstOne))
                return;
            Vector2 middle = new(398, 571), hat = new(398, 428), beside = new(800, 571);
            var height = 477 * scale;
            Dress(0);
            session.Open = looks[0];
            Wheel(beside, 3);
            Expect("the wheel beside the picture", 0, 1, 0, 0);
            Wheel(middle, 1);
            Expect("the wheel in the middle", 0, 1 / 1.12f, 0, 0);
            Drag(1, middle, Vector2.Zero);
            Expect("a right click", 0, 1, 0, 0);
            Wheel(hat, 6);
            var close = MathF.Pow(1.12f, -6);
            var up = 143f / 477 * (1 - close);
            Expect("the wheel on the hat", 0, close, 0, up);
            Shot("camera-close", 0, hat); // the hints would be in the way
            Drag(0, middle, new Vector2(100, 40));
            Expect("dragged with the left button", 25 * scale, close, 0, up);
            Drag(0, middle, new Vector2(500, 0));
            Expect("dragged out of the picture", 150 * scale, close, 0, up);
            Drag(1, middle, new Vector2(-50, 60));
            Expect("dragged with the right button", 150 * scale, close, 50 * scale / height * close, up + (60 * scale / height * close));
            Drag(0, beside, new Vector2(-300, 0));
            Expect("dragged into the picture", 150 * scale, close, 50 * scale / height * close, up + (60 * scale / height * close));
            io.MouseDown[0] = true;
            Wheel(middle, -30);
            io.MouseDown[0] = false;
            Frame();
            Drag(1, hat, Vector2.Zero);
            Expect("another right click", 0, 1, 0, 0);
            Shot("camera-whole", 0, hat);

            void Wheel(Vector2 place, float steps)
            {
                Point(place);
                io.MouseWheel = steps;
                Rest();
            }

            void Drag(int button, Vector2 from, Vector2 by)
            {
                Point(from);
                io.MouseDown[button] = true;
                Frame();
                Point(from + by);
                io.MouseDown[button] = false;
                Rest();
            }

            void Rest()
            {
                for (var i = 0; i < 90; i++)
                    Frame();
            }

            void Expect(string what, float degrees, float seen, float x, float y)
            {
                var ((angle, actual, place), wrong) = (camera.Now, 0.003f);
                if (MathF.Abs((angle * 180 / MathF.PI) - degrees) > 0.1f || MathF.Abs(actual - seen) > wrong || Vector2.Distance(place, new Vector2(x, y)) > wrong)
                    throw new InvalidOperationException($"{what}: turned {angle * 180 / MathF.PI:0.0}, sees {actual:0.000}, at {place:0.000}, expected {degrees:0.0}, {seen:0.000}, <{x:0.000}, {y:0.000}>");
            }
        }

        // Everything about glamour plates, with the first look and the one that has facewear.
        void DrawPlates()
        {
            const string FirstPlate = "plate-";
            if (!IsWanted(FirstPlate))
                return;
            var button = new Vector2(950, 283);
            var all = new Belongings();
            looks[0].Pieces.ForEach(piece => all.Add(piece.Id, new Place(Storage.GlamourDresser)));
            var stored = looks[0].Pieces.Select((piece, at) => new StoredPiece(Storage.GlamourDresser, (uint)at, piece.Id, default)).ToList();
            for (var plate = 0; plate < 12; plate++)
            {
                var from = looks[plate % looks.Count];
                foreach (var piece in from.Pieces.Where(piece => piece.Kind == PieceKind.Gear).Skip(plate < 8 ? 0 : 3))
                    pretend.SetSaved(plate, (int)piece.Slot, new PlateSlot(piece.Id, new Colours((byte)piece.Dyes.ElementAtOrDefault(0), (byte)piece.Dyes.ElementAtOrDefault(1))));
            }

            Dress(0);
            Shot("plate-button-missing", 0, button);
            now = all;
            Shot("plate-button", 0, button);
            pretend.InDresser.AddRange(stored);
            Page("plate-closed", PlateWindowState.Closed, null);
            Page("plate-busy", PlateWindowState.Busy, null);
            pretend.InDresser.Clear();
            now = having;
            Page("plate-store", PlateWindowState.Closed, null);
            pretend.InDresser.AddRange(stored.Where((_, at) => at % 5 == 0));
            Page("plate-store-open", PlateWindowState.Dresser, null);
            now = all;
            pretend.InDresser.Clear();
            pretend.InDresser.AddRange(stored);
            Page("plate-in-the-way", PlateWindowState.PlatesInTheWay, null);
            Page("plate-dresser", PlateWindowState.Dresser, null);
            Page("plate-choose", PlateWindowState.Plates, null, new Vector2(920, 440));
            Page("plate-done", PlateWindowState.Plates, 0);
            Page("plate-dyes", PlateWindowState.Plates, 14);
            pretend.Bag[52254] = 3;
            pretend.Bag[52255] = pretend.Bag[52256] = 1;
            Page("plate-empty", PlateWindowState.Plates, 14);
            Page("plate-used", PlateWindowState.Plates, 3, new Vector2(650, 881));
            pretend.InDresser.RemoveRange(1, 2);
            pretend.Bag.Clear();
            Page("plate-remarks", PlateWindowState.Plates, 3);
            maker.Craft(looks[0], 14);
            Page("plate-working", PlateWindowState.Plates, 14, null, true);
            Finish(false);
            Page("plate-stopped", PlateWindowState.Plates, 14, null, true);
            maker.Craft(looks[0], 13);
            Finish(false);
            Page("plate-unsaved", PlateWindowState.Dresser, 13, null, true);
            pretend.State = PlateWindowState.Plates;
            pretend.Refused.Add(looks[0].Pieces[^2].Id);
            maker.Craft(looks[0], 13);
            Finish(true);
            Page("plate-refused", PlateWindowState.Plates, 13, null, true);
            pretend.Refused.Clear();
            pretend.Bag[52254] = 2;
            maker.Craft(looks[0], 12);
            Finish(true);
            maker.OnSaved(12);
            Finish(true);
            Page("plate-saved", PlateWindowState.Plates, 12, null, true);

            // A look with facewear, complete.
            var faced = looks.FindIndex(look => look.Pieces.Any(piece => piece.Kind == PieceKind.Facewear));
            pretend.InDresser.AddRange(looks[faced].Pieces.Select((piece, at) => new StoredPiece(Storage.GlamourDresser, (uint)(at + 50), piece.Id, default)));
            pretend.Bag[52254] = 9;
            Dress(faced);
            Open(looks[faced], PlateWindowState.Plates, 15);
            Shot("plate-facewear", faced);
            maker.Reset();
            plates.Close();
            now = having;

            void Page(string name, PlateWindowState state, int? chosen, Vector2? mouse = null, bool result = false)
            {
                if (result)
                    pretend.State = state;
                else
                    Open(looks[0], state, chosen);
                plates.ReadAgain();
                Shot(name, 0, mouse);
            }

            void Open(Look look, PlateWindowState state, int? chosen)
            {
                pretend.State = state;
                plates.Open(look);
                plates.Choose(chosen);
            }

            // Until the question of the game is answered.
            void Finish(bool answer)
            {
                for (var i = 0; i < 40 && maker.Step is PlateStep.Working or PlateStep.Asking; i++)
                {
                    maker.Update();
                    if (maker.Step == PlateStep.Asking && pretend.Asks)
                        pretend.Answer(answer);
                    pretend.Tick();
                }
            }
        }

        // Makes a look by clicking, and gives it to others.
        void DrawAtelier()
        {
            const string FirstOne = "atelier-";
            if (!IsWanted(FirstOne))
                return;
            Vector2 scissors = new(148, 441), hanger = new(148, 298), search = new(1200, 345), pieceTab = new(618, 394), jobs = new(1028, 394), order = new(1116, 394), mine = new(1218, 394), dyeable = new(1320, 394);
            Vector2 undo = new(554, 283), export = new(1186, 283), done = new(1291, 283), weapon = Place(0, 0), head = Place(0, 1), body = Place(0, 2), hands = Place(0, 3), legs = Place(0, 4), feet = Place(0, 5), glasses = Place(0, 6), rightRing = Place(1, 4), leftRing = Place(1, 5), accessory = Place(1, 6);
            var atelier = session.Atelier.Atelier;
            var before = configuration.Looks.Count;
            Dress(0);
            Vector2 rope = new(1212, 992), corner = new(1440, 940); // the rope of the large raccoon hangs below the window
            if (!stage.Covers((rope - Art.Corner) * scale) || !stage.Covers((corner - Art.Corner) * scale))
                throw new InvalidOperationException("The outline of the page has a hole");
            Click(scissors);
            for (var i = 0; i < 400 && atelier.Wardrobe == null; i++, Thread.Sleep(10))
                Frame();
            if (stage.Covers((rope - Art.Corner) * scale) || !stage.Covers((corner - Art.Corner) * scale))
                throw new InvalidOperationException("The outline is not the one of the page of the atelier");
            Expect("nothing on", "", 0);
            Shot("atelier-empty", -1);
            ImGui.SetClipboardText("Not a look");
            Click(new Vector2(1160, 110)); // Paste
            Shot("atelier-note", -1);
            Click(new Vector2(820, 636)); // OK

            // Pieces and dyes.
            Click(Cell(0, 0));
            Expect("the first piece", "Zero's Luminary Mail:0:0", 1);
            Click(search);
            Type("brioso gil");
            Click(Cell(0, 0));
            Expect("one from the search", "Brioso Gilet:0:0", 1);
            Shot("atelier-search", -1, Cell(0, 0));
            Click(Dye(0, 2, 1));
            Click(Swatch(4, 0)); // Slate Grey
            Expect("the second dye", "Brioso Gilet:0:5", 1);
            Shot("atelier-dyes", -1, Swatch(3, 2));
            Click(new Vector2(740, 394)); // the first dye above the list
            Click(Swatch(3, 2)); // Chocolate Brown
            Expect("the first dye", "Brioso Gilet:19:5", 1);
            Shot("atelier-dyed", -1);
            Click(new Vector2(1026, 344));
            Expect("no dye", "Brioso Gilet:0:5", 1);
            Click(head);
            Click(Cell(0, 0));
            Expect("still searching", "Brioso Gilet:0:5", 1);
            Shot("atelier-nothing", -1);
            Click(search);
            Type("anchorite"); // instead of what was there
            Shot("atelier-clear", -1, new Vector2(1380, 347));
            Click(new Vector2(1380, 347));
            Click(Cell(3, 0));
            Expect("a piece for the head", $"{New(First(Slot.Head, at: 3))}, Brioso Gilet:0:5", 1);
            Shot("atelier-two", -1, head);
            Click(head, true);
            Expect("taken off with Ctrl", "Brioso Gilet:0:5", 1);
            Click(undo);
            Expect("a step back", $"{New(First(Slot.Head, at: 3))}, Brioso Gilet:0:5", 1);
            Click(new Vector2(927, 344));
            Expect("taken off with the button", "Brioso Gilet:0:5", 1);

            // Filters.
            Click(weapon);
            Click(jobs);
            Shot("atelier-jobs", -1, new Vector2(1141, 569));
            Click(new Vector2(1141, 569));
            Click(Cell(0, 0));
            Expect("the newest one for a samurai", $"{New(First(Slot.MainHand, 34))}, Brioso Gilet:0:5", 1);
            Shot("atelier-nobody", -1);
            Click(order);
            Click(Cell(4, 0));
            Expect("one of those with a high item level", $"{New(First(Slot.MainHand, 34, Sorting.ItemLevel, 4))}, Brioso Gilet:0:5", 1);
            Click(order);
            Click(order);
            Click(jobs);
            Click(new Vector2(1032, 445));
            Click(weapon, true);
            Click(body);
            Click(mine);
            Shot("atelier-mine", -1, Cell(1, 0));
            var owned = atelier.Wardrobe!.Find(new Wish(Slot.Body, "", 0, false, Sorting.Newest)).Where(garment => atelier.Wardrobe.Fits(garment, wearer!.Value) && having.Of(garment.Kind, garment.Id, 0).Having > Having.Missing).ToList();
            Click(Cell(1, 0));
            Expect("the second one of mine", $"{owned[1].Name}:0:5", 1);
            Click(mine);
            Click(dyeable);
            Click(Cell(2, 1), wheel: -20);
            var picked = atelier.Look.Pieces[0];
            var all = atelier.Wardrobe.Find(new Wish(Slot.Body, "", 0, true, Sorting.Newest)).FindAll(garment => atelier.Wardrobe.Fits(garment, wearer.Value));
            if (all.FindIndex(garment => garment.Id == picked.Id) is var index && (index < 50 || index % 11 != 2))
                throw new InvalidOperationException($"After the wheel it was number {index}: {picked.Name}");
            Shot("atelier-scrolled", -1);
            Click(dyeable);

            // Rings, facewear and accessories.
            Click(leftRing);
            Click(Cell(1, 0));
            Click(rightRing);
            Click(Cell(1, 0));
            Click(glasses);
            Shot("atelier-facewear", -1);
            Click(Cell(2, 1));
            Click(accessory);
            Click(Cell(9, 0));
            Shot("atelier-accessory", -1);
            var rings = Spots.Of(atelier.Look.Pieces).Where(placed => placed.Piece.Slot == Slot.Ring).Select(placed => $"{placed.Spot} {placed.Piece.Name}");
            var ring = First(Slot.Ring, at: 1).Name;
            if (string.Join(", ", rings) != $"RightRing {ring}, LeftRing {ring}")
                throw new InvalidOperationException($"The rings are {string.Join(", ", rings)}");

            // Its name, and giving it to somebody else.
            var made = atelier.Look;
            Click(new Vector2(330, 838));
            Type("Sunday Best");
            Click(body);
            Click(export);
            Shot("atelier-export", -2, new Vector2(800, 657));
            Click(new Vector2(640, 392));
            Click(new Vector2(800, 657));
            Shot("atelier-export-copied", -2);
            Click(new Vector2(640, 392));
            var text = ImGui.GetClipboardText();
            Click(new Vector2(300, 283));
            Shot("atelier-made", -2);
            Click(new Vector2(1160, 110)); // Paste
            for (var i = 0; i < 400 && importer.Busy; i++, Thread.Sleep(10))
                Frame();
            Frame();
            var friend = configuration.Looks[0];
            if (friend == made || friend.Own || friend.Title != "Sunday Best" || LookText.Write(friend.Title, friend.Author, friend.Pieces, new EnglishNames(data).OfDye) != text)
                throw new InvalidOperationException($"The text came back as {friend.Title} with {string.Join(", ", friend.Pieces.Select(piece => piece.Name))}, from {text}");
            Shot("atelier-from-friend", -2);

            // A copy of what somebody else made.
            Click(new Vector2(411, 283)); // Edit
            var best = $"{picked.Name}{string.Concat(friend.Pieces[0].Dyes.Select(dye => $":{dye}"))}"; // the wheel goes further in a larger window
            var others = $"{ring}, {ring}, Silver Half-rim Spectacles, Mizutsune Parasol";
            Expect("a copy of the look of a friend", $"{best}, {others}", 2);
            Shot("atelier-copy", -2, export);
            Click(export); // Export, which does nothing yet
            Click(done); // Done
            if (session.Open != friend || session.InAtelier)
                throw new InvalidOperationException("Without a change it does not go back to the look");
            Click(new Vector2(411, 283));
            Click(body, true);
            Expect("the copy without the body", others, 3);
            if (friend.Pieces.Count != 5 || atelier.Look == friend || made.Pieces.Count != 5)
                throw new InvalidOperationException("The look of the friend changed too");
            Click(undo);
            Expect("the copy with the body again", $"{best}, {others}", 3);

            // From the beginning, and then everything the character wears.
            Click(new Vector2(435, 283));
            Expect("a new look", "", 3);
            Shot("atelier-hover-wear", -1, new Vector2(490, 283));
            worn.AddRange([new WornPiece(Spot.Body, PieceKind.Gear, First(Slot.Body, at: 7).Id, 3, 4), new WornPiece(Spot.LeftRing, PieceKind.Gear, First(Slot.Ring).Id, 0, 0)]);
            Click(new Vector2(490, 283));
            Expect("what the character wears", $"{First(Slot.Body, at: 7).Name}:3:4, {First(Slot.Ring).Name}", 4);
            Click(undo);
            Expect("nothing on again, so it is not in the catalog", "", 3);
            now = null;
            Shot("atelier-logged-out", -1);
            now = having;
            Click(hanger);
            Shot("atelier-in-catalog", -1);

            // Another character of the same player can not wear everything.
            Click(scissors);
            Click(body);
            Click(search);
            Type("viera chestwrap");
            Click(Cell(0, 0));
            Expect("clothes of one race", "Viera Chestwrap:0:0", 4);
            wearer = new Wearer(1, 0);
            Shot("atelier-for-others", -1, body);
            Click(done); // Done
            Shot("atelier-look-for-others", -2);
            wearer = new Wearer(8, 1);
            Click(new Vector2(411, 283)); // Edit
            Click(undo);
            Expect("taken off again", "", 3);
            Click(hanger);

            // The one that is open in the atelier goes away.
            Click(new Vector2(900, 450));
            Click(new Vector2(411, 283));
            if (atelier.Look != made)
                throw new InvalidOperationException("An own look was not opened itself");
            Click(done); // Done
            Click(new Vector2(626, 283), true); // Remove
            Expect("removed", "", 2);
            if (configuration.Looks.Contains(made))
                throw new InvalidOperationException("Another look was removed");
            Click(hanger);
            configuration.Looks.RemoveRange(0, 2);

            Garment First(Slot slot, uint job = 0, Sorting sorting = Sorting.Newest, int at = 0) => atelier.Wardrobe!.Find(new Wish(slot, "", job, false, sorting)).Where(garment => atelier.Wardrobe.Fits(garment, wearer!.Value)).ElementAt(at);

            static string New(Garment garment) => garment.Name + string.Concat(Enumerable.Repeat(":0", garment.Channels));

            // What is on, and how many looks there are more than before.
            void Expect(string what, string pieces, int more)
            {
                var actual = string.Join(", ", atelier.Look.Kept().Select(piece => $"{piece.Name}{string.Concat(piece.Dyes.Select(dye => $":{dye}"))}"));
                if (actual != pieces || configuration.Looks.Count - before != more)
                {
                    Shot("atelier-wrong", -2);
                    throw new InvalidOperationException($"{what}: {actual} and {configuration.Looks.Count - before} more looks, expected {pieces} and {more}");
                }
            }
        }

        // Whether some of the pictures whose names start with this are drawn.
        bool IsNamed(string name) => starts.Any(start => name.StartsWith(start, StringComparison.Ordinal));

        bool IsWanted(string start) => IsNamed(start) ? !others : others || starts.Any(one => one.StartsWith(start, StringComparison.Ordinal));

        static Vector2 Place(int side, int row) => new(side == 0 ? 284 : 512, 364 + (row * 62));

        static Vector2 Dye(int side, int row, int channel) => new(side == 0 ? 317 : 479, 354 + (row * 62) + (channel * 19));

        void Type(string text, int backspaces = 0)
        {
            for (var i = 0; i < backspaces; i++)
            {
                io.AddKeyEvent(ImGuiKey.Backspace, true);
                Frame();
                io.AddKeyEvent(ImGuiKey.Backspace, false);
                Frame();
            }

            foreach (var letter in text)
            {
                io.AddInputCharacter(letter);
                Frame();
            }
        }

        static Vector2 Cell(int column, int row) => new(613 + (column * 73), 460 + (row * 73));

        // The shades are not in rows of the same height, so this only fits for the first ones.
        static Vector2 Swatch(int column, int row) => new(597 + (column * 41.3f), 445 + (row * 46));

        void Page(int number) => typeof(Catalog).GetField("page", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(typeof(Book).GetField("catalog", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(bound), number);

        void Sources(params (Storage Storage, string Owner, Freshness Freshness)[] sources)
        {
            having.Sources.Clear();
            foreach (var (storage, owner, freshness) in sources)
            {
                DateTime? read = freshness == Freshness.Never || owner == "Weaver" ? null : new DateTime(2026, 12, 28, 22, 0, 0, DateTimeKind.Utc);
                having.Sources.Add(new Source(storage, owner, freshness, read, 238));
            }
        }

        (Vector2 From, Vector2 To) PlaceOf(string part) => (art.Find(part).From, art.Find(part).To);

        // The mouse is in a place of the design. No look is open for -1, and whatever was opened by clicking stays open for -2.
        void Shot(string name, int look, Vector2? mouse = null)
        {
            if (IsNamed(name) == others)
                return;
            if (look > -2)
                session.Open = look < 0 ? null : configuration.Looks[look];
            var start = Environment.TickCount64;
            Point(mouse);
            foreach (var overlap in inGallery ? places.Overlaps() : overlaps.Find(ImGui.GetDrawData(), art.Texture!.Handle, [.. SolidParts.Select(PlaceOf)], PlaceOf("note")))
            {
                Console.WriteLine($"{name}, size {scale}: {overlap}");
                Environment.ExitCode = 1;
            }

            var settled = Environment.TickCount64;
            if (!draws)
                return;
            Renderer.Png(Path.Combine(args[0], name + ".png"), Renderer.Raster(ImGui.GetDrawData(), width, height, textures), width, height);
            Console.WriteLine($"{name}: {settled - start} ms, drawn in {Environment.TickCount64 - settled} ms");
        }

        // A place in the book, by its name.
        Vector2 Middle(string name, int number = 0)
        {
            var (from, to) = places.Find(name, number);
            return ((from + to) / 2 / scale) + corner;
        }

        void Press(string name, int number = 0)
        {
            Point(null);
            Click(Middle(name, number));
        }

        void Click(Vector2 place, bool ctrl = false, float wheel = 0)
        {
            io.KeyCtrl = ctrl;
            Point(place);
            io.MouseWheel = wheel;
            Frame();
            Frame(); // now the list is where the wheel left it
            io.MouseDown[0] = true;
            Frame();
            Frame();
            io.MouseDown[0] = false;
            Frame();
            io.KeyCtrl = false;
        }

        // Moves the mouse and draws until everything is there.
        void Point(Vector2? mouse)
        {
            session.ReadAgain();
            typeof(WayBook).GetField("judgeUntil", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(book, 0L);
            io.MousePos = mouse is { } place ? (place - corner) * scale : new Vector2(-1000);
            var start = Environment.TickCount64;
            for (var calm = 0; calm < 6 && Environment.TickCount64 - start < 20_000; calm++)
            {
                if (frame.Layout == Layout.Book ? !art.Settled || photos.Busy : !shelf.Settled || portraits.Busy)
                    (calm, _) = (0, Thread.Yield());
                Frame();
            }
        }

        void Frame()
        {
            ImGui.NewFrame();
            places.Clear();
            ImGui.GetBackgroundDrawList().AddRectFilledMultiColor(Vector2.Zero, new Vector2(width, height), 0xFFB08A6A, 0xFF6A9A7A, 0xFF4A6A5A, 0xFF8A7A9A);
            ImGui.SetNextWindowPos(Vector2.Zero);
            window.PreDraw();
            ImGui.SetNextWindowSize(window.Size!.Value);
            ImGui.Begin("Tailor's Errands", window.Flags);
            window.Draw();
            ImGui.End();
            window.PostDraw();
            ImGui.Render();
            camera.Follow(io.DeltaTime);
        }

        IDalamudTextureWrap Wrap((nint Pixels, int Width, int Height) picture)
        {
            ImTextureID handle;
            lock (textures)
            {
                textures.Add(picture);
                handle = new ImTextureID((nint)textures.Count);
            }

            return Fake.Of<IDalamudTextureWrap>((method, _) => method.Name switch { "get_Handle" => handle, "get_Width" => picture.Width, "get_Height" => picture.Height, _ => null });
        }

        IDalamudTextureWrap Copy(RawImageSpecification size, ReadOnlyMemory<byte> bytes)
        {
            var pixels = (byte*)NativeMemory.Alloc((nuint)bytes.Length);
            bytes.Span.CopyTo(new Span<byte>(pixels, bytes.Length));
            return Wrap(((nint)pixels, size.Width, size.Height));
        }

        IDalamudTextureWrap Load(string file)
        {
            using var stream = File.OpenRead(file);
            var picture = Pixels.ReadPng(stream);
            return Copy(RawImageSpecification.Rgba32(picture.Width, picture.Height), picture.Data);
        }

        ISharedImmediateTexture Icon(uint id)
        {
            var path = $"ui/icon/{id / 1000 * 1000:D6}/{id:D6}";
            return FromGame(game.FileExists(path + "_hr1.tex") ? path + "_hr1.tex" : path + ".tex");
        }

        ISharedImmediateTexture FromGame(string path)
        {
            if (gameTextures.TryGetValue(path, out var known))
                return known;
            var file = game.GetFile<TexFile>(path)!;
            var pixels = new byte[file.ImageData.Length];
            for (var i = 0; i < pixels.Length; i += 4) // blue, green, red, alpha
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (file.ImageData[i + 2], file.ImageData[i + 1], file.ImageData[i], file.ImageData[i + 3]);
            var wrap = Copy(RawImageSpecification.Rgba32(file.Header.Width, file.Header.Height), pixels);
            return gameTextures[path] = Fake.Of<ISharedImmediateTexture>((method, _) => method.Name.StartsWith("GetWrapOr", StringComparison.Ordinal) ? wrap : null);
        }

        static void Set(string service, object value) => typeof(Plugin).GetProperty(service, BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, value);
    }
}
