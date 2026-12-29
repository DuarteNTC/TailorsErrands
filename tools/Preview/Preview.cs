using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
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
using TailorsErrands.Looks;
using TailorsErrands.Owned;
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

internal static unsafe class Preview
{
    private sealed class PoppedFont : IDisposable
    {
        public void Dispose() => ImGui.PopFont();
    }

    public static void Draw(string[] args)
    {
        var width = args.Length > 1 ? int.Parse(args[1]) : 520;
        var height = args.Length > 2 ? int.Parse(args[2]) : 560;
        var scale = args.Length > 3 ? float.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : 1;
        Directory.CreateDirectory(args[0]);
        var launcher = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher");
        using var settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(launcher, "launcherConfigV3.json")));
        var game = new GameData(
            Path.Combine(settings.RootElement.GetProperty("GamePath").GetString()!, "game", "sqpack"),
            new LuminaOptions { DefaultExcelLanguage = Language.English, PanicOnSheetChecksumMismatch = false });

        ImGui.CreateContext();
        var io = ImGui.GetIO();
        io.IniFilename = null;
        io.DisplaySize = new Vector2(width, height);
        io.DeltaTime = 1 / 60f;
        io.FontGlobalScale = scale; // Dalamud keeps its scale here
        StyleModelV1.DalamudStandard.Apply();
        ImGui.GetStyle().ScaleAllSizes(scale);
        var fonts = Directory.GetDirectories(Path.Combine(launcher, "dalamudAssets")).Select(d => Path.Combine(d, "UIRes")).First(d => File.Exists(Path.Combine(d, "NotoSansCJKjp-Medium.otf")));
        ushort[] icons = [0xE000, 0xF8FF, 0];
        var pin = GCHandle.Alloc(icons, GCHandleType.Pinned); // ImGui reads the range when it builds
        io.Fonts.AddFontFromFileTTF(Path.Combine(fonts, "NotoSansCJKjp-Medium.otf"), 17);
        var iconFont = io.Fonts.AddFontFromFileTTF(Path.Combine(fonts, "FontAwesome710FreeSolid.otf"), 17, null, (ushort*)pin.AddrOfPinnedObject());
        io.Fonts.Build();
        var textures = Enumerable.Range(0, io.Fonts.Textures.Size).Select(i => Renderer.Atlas(io.Fonts, i)).ToList();
        pin.Free();

        // What the window asks of Dalamud.
        Set(nameof(Plugin.DataManager), new Sheets(game));
        var wraps = new Dictionary<uint, ISharedImmediateTexture>();
        Set(nameof(Plugin.TextureProvider), Fake.Of<ITextureProvider>((method, given) => method.Name == "GetFromGameIcon" ? Icon(((GameIconLookup)given[0]!).IconId) : null));
        var font = Fake.Of<Dalamud.Interface.ManagedFontAtlas.IFontHandle>((method, _) =>
        {
            if (method.Name != "Push")
                return null;
            ImGui.PushFont(iconFont);
            return new PoppedFont();
        });
        var builder = Fake.Of<Dalamud.Interface.IUiBuilder>((method, _) => method.Name == "get_IconFontHandle" ? font : null);
        Set(nameof(Plugin.PluginInterface), Fake.Of<IDalamudPluginInterface>((method, _) => method.Name == "get_UiBuilder" ? builder : null));
        Set(nameof(Plugin.Log), Fake.Of<IPluginLog>((method, given) =>
        {
            if (method.Name is "Error" or "Warning")
                Console.WriteLine(string.Join(" ", given));
            return null;
        }));

        var saved = File.ReadAllText(Path.Combine(launcher, "pluginConfigs", "TailorsErrands.json"));
        var configuration = Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>(saved, new Newtonsoft.Json.JsonSerializerSettings { MetadataPropertyHandling = Newtonsoft.Json.MetadataPropertyHandling.Ignore })!;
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
        Belongings? now = having;
        var window = new MainWindow(configuration, new LookImporter(new LinkReader(), () => throw new NotSupportedException()), create, () => now);
        window.OnOpen();
        ((Task)typeof(MainWindow).GetField("tags", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!).Wait();

        for (var i = 0; i < configuration.Looks.Count; i++)
            Shot($"look-{i + 1}", i);
        having.NotSeen.AddRange(["armoire", "2 retainers"]);
        Shot("not-seen", 0);
        now = null;
        Shot("logged-out", 0);

        void Shot(string name, int look)
        {
            typeof(MainWindow).GetField("selected", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(window, look);
            typeof(MainWindow).GetField("nextReading", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(window, 0L);
            for (var frame = 0; frame < 6; frame++)
            {
                ImGui.NewFrame();
                ImGui.SetNextWindowPos(Vector2.Zero);
                ImGui.SetNextWindowSize(new Vector2(width, height));
                ImGui.Begin("Tailor's Errands");
                window.Draw();
                ImGui.End();
                ImGui.Render();
            }

            Renderer.Png(Path.Combine(args[0], name + ".png"), Renderer.Raster(ImGui.GetDrawData(), width, height, textures), width, height);
            Console.WriteLine(name);
        }

        ISharedImmediateTexture Icon(uint id)
        {
            if (wraps.TryGetValue(id, out var known))
                return known;
            var file = game.GetFile<TexFile>($"ui/icon/{id / 1000 * 1000:D6}/{id:D6}_hr1.tex")!;
            var pixels = (byte*)NativeMemory.Alloc((nuint)file.ImageData.Length);
            for (var i = 0; i < file.ImageData.Length; i += 4) // blue, green, red, alpha
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (file.ImageData[i + 2], file.ImageData[i + 1], file.ImageData[i], file.ImageData[i + 3]);
            textures.Add(((nint)pixels, file.Header.Width, file.Header.Height));
            var handle = new ImTextureID((nint)textures.Count);
            var wrap = Fake.Of<IDalamudTextureWrap>((method, _) => method.Name == "get_Handle" ? handle : null);
            return wraps[id] = Fake.Of<ISharedImmediateTexture>((method, _) => method.Name == "GetWrapOrEmpty" ? wrap : null);
        }

        static void Set(string service, object value) => typeof(Plugin).GetProperty(service, BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, value);
    }
}
