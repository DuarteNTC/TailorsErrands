using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Utility;
using TailorsErrands.Character;
using TailorsErrands.Looks;
using TailorsErrands.Owned;

namespace TailorsErrands.Windows;

/// <summary>The window. Its picture is design/window.png, and everything that does not change is drawn from there, see <see cref="Art"/>.</summary>
public sealed class MainWindow : Window
{
    public const string Site = "https://ffxiv.eorzeacollection.com/glamours";
    private const float Smallest = 0.45f;

    // The page draws what a window normally has. The wheel turns pages and zooms the character.
    private const ImGuiWindowFlags Bare = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse
        | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize;

    private readonly Configuration configuration;
    private readonly LookImporter importer;
    private readonly Stage stage;
    private readonly PieceList pieces;
    private readonly PlateView plates;
    private readonly RunView runs;
    private readonly LookPictures pictures;
    private readonly Catalog catalog;
    private readonly LookView lookView;
    private readonly ExportView export;
    private readonly Atelier atelier;
    private readonly AtelierView atelierView;
    private readonly IPlayer player;

    private Belongings? belongings;
    private long nextReading;
    private bool readingFailed;
    private bool showSync;
    private string input = string.Empty;
    private Look? open; // null while the catalog is shown
    private bool inAtelier;
    private long nextClipboardCheck;
    private float scale;
    private bool moving;
    private float? pulledFrom; // how far the mouse was from the corner of the window when it took hold of it
    private bool wantsLink;

    private readonly long prepareUntil = Environment.TickCount64 + 60_000; // whatever goes wrong, it does not go on forever
    private bool prepared;
    private long opened;
    private bool seen;

    public MainWindow(Configuration configuration, LookImporter importer, Stage stage, PieceList pieces, PlateView plates, WayView ways, ErrandView errands, RunView runs, LookPictures pictures,
        CardPhotos photos, ICharacterPreview preview, IPlayer player, Func<Wardrobe> createWardrobe, EnglishNames names)
        : base("Tailor's Errands###TailorsErrandsMain", Bare)
    {
        this.configuration = configuration;
        this.importer = importer;
        this.stage = stage;
        this.pieces = pieces;
        this.plates = plates;
        this.runs = runs;
        this.pictures = pictures;
        this.catalog = new Catalog(stage, pieces, pictures, photos);
        this.export = new ExportView(stage, names.OfDye);
        var box = new CharacterBox(stage, pieces, preview);
        this.lookView = new LookView(stage, pieces, box, plates, this.export, ways, errands, runs);
        this.atelier = new Atelier(names.Of);
        this.atelier.Changed += this.OnAtelierChanged;
        this.atelierView = new AtelierView(stage, pieces, box, this.atelier, new GarmentPicker(stage, pieces), new DyePicker(stage), createWardrobe, player.Worn, configuration.Save);
        this.player = player;
        this.SizeCondition = ImGuiCond.Always;
        this.AllowBackgroundBlur = false; // it would blur the corners the window does not have
    }

    /// <summary>Makes way while the game asks about a glamour plate, because our window is always in front of those of the game.</summary>
    public override bool DrawConditions() => !this.plates.IsAsked;

    // This runs in every frame, also while the window is closed. The pictures and letters take a moment to make, and the player should not have to wait for them.
    public override void PreOpenCheck()
    {
        if (this.prepared || Environment.TickCount64 > this.prepareUntil)
            return;
        this.prepared = this.stage.Prepare(this.FittingScale());
        if (this.prepared)
            this.catalog.Prepare(this.configuration.Looks);
    }

    public override void PreDraw()
    {
        this.scale = this.FittingScale();
        this.Size = Art.Size * this.scale / ImGuiHelpers.GlobalScale;

        // Clicks next to the outline of the window belong to the game.
        var free = !ImGui.IsMouseDown(ImGuiMouseButton.Left) && !ImGui.IsMouseDown(ImGuiMouseButton.Right) && !this.stage.Covers(ImGui.GetMousePos());
        this.Flags = free ? Bare | ImGuiWindowFlags.NoMouseInputs : Bare;
        Ink.Push(this.scale);
    }

    public override void PostDraw() => Ink.Pop();

    public override void OnOpen()
    {
        this.opened = Stopwatch.GetTimestamp();
        this.pieces.Load(this.configuration.Looks);
    }

    public void OpenWith(string text)
    {
        this.IsOpen = true;
        this.importer.Take(text);
    }

    public override void Draw()
    {
        if (this.importer.Collect() is { } look)
        {
            foreach (var known in this.configuration.Looks.Where(known => look.Link.Length > 0 && known.Link == look.Link).ToList())
            {
                look.RemoveLike(known); // imported again
                this.Remove(known);
            }

            this.configuration.Looks.Insert(0, look);
            this.configuration.Save();
            this.open = look;
            this.showSync = this.inAtelier = false;
            this.input = string.Empty;
        }

        this.ReadBelongings();
        if (!this.stage.Begin(this.scale, this.pulledFrom != null))
            return;
        if (!this.seen)
            Plugin.Log.Information("The window was there {Time:0} ms after it was opened", Stopwatch.GetElapsedTime(this.opened).TotalMilliseconds);
        this.seen = true;

        // What the clicks below change is drawn in the next frame, so everything here is on the page it belongs to.
        this.showSync &= this.belongings != null;
        var (sync, atelier) = (this.showSync, this.inAtelier);
        this.stage.Page(atelier && !sync);
        this.DrawMedals();
        this.DrawImport();
        this.DrawSync();
        var note = this.importer.Busy || this.importer.Message.Length > 0 || this.importer.WaitsForPage != null || (this.configuration.Looks.Count == 0 && !this.showSync && !this.inAtelier);
        using (ImRaii.Disabled(note || this.runs.IsAsking))
            this.DrawPage(sync, atelier);
        if (note)
            this.DrawNote(atelier && !sync ? 540 : 356);
        else if (this.runs.IsAsking)
            this.runs.DrawQuestion();
        this.DrawCorner();
        this.MoveWindow();
    }

    // The size the player chose. Until they do, one that suits the screen.
    private float FittingScale()
    {
        var screen = ImGui.GetMainViewport().Size;
        var largest = MathF.Max(Smallest, MathF.Min(screen.X / Art.Size.X, screen.Y / Art.Size.Y));
        var wanted = this.scale > 0 ? this.scale : this.configuration.WindowScale > 0 ? this.configuration.WindowScale : 0.72f * largest;
        return Math.Clamp(wanted, Smallest, MathF.Max(largest, 1));
    }

    private void DrawPage(bool sync, bool atelier)
    {
        if (sync)
        {
            var x = 241f;
            if (this.stage.Button(atelier ? "‹ Atelier" : this.open == null ? "‹ Catalog" : "‹ Look", true, ref x, 283))
                this.showSync = false;
            this.stage.Write("Where your things are", Style.Title, Ink.Dark, x + 10, 290);
            this.DrawSources();
        }
        else if (atelier)
        {
            var choice = this.atelierView.DrawButtons();
            this.atelierView.Draw();
            if (choice == AtelierView.Choice.Stay)
                return;
            this.inAtelier = false;
            this.open = choice == AtelierView.Choice.Back ? null : this.atelier.CopyOf ?? this.atelier.Look;
            if (choice == AtelierView.Choice.Export)
                this.export.Open(this.atelier.Look);
        }
        else if (this.open is { } look)
        {
            var choice = this.lookView.DrawButtons(look);
            var changed = this.lookView.Draw(look);
            if (choice == LookView.Choice.Remove)
                this.Remove(look);
            if (changed || choice == LookView.Choice.Remove)
                this.configuration.Save();
            if (choice == LookView.Choice.Edit)
            {
                this.atelier.Open(look);
                this.inAtelier = true;
            }

            if (choice != LookView.Choice.Stay)
                this.open = null;
        }
        else
        {
            this.catalog.DrawSearch(this.configuration.Looks);
            this.open = this.catalog.Draw(this.configuration.Looks);
        }
    }

    private void Remove(Look look)
    {
        this.configuration.Looks.Remove(look);
        this.pictures.Delete(look.Picture);
        if (this.atelier.Look == look)
            this.atelier.Begin();
    }

    // A look belongs to the catalog from its first piece on.
    private void OnAtelierChanged(Look look)
    {
        if (look.Pieces.Count == 0)
            this.configuration.Looks.Remove(look);
        else if (!this.configuration.Looks.Contains(look))
            this.configuration.Looks.Insert(0, look);
        this.pictures.Delete(look.Picture); // the next one is taken once the player is done
        look.Picture = string.Empty;
        this.configuration.Save();
    }

    // The ways to the two parts of the book. The one that is not open lies in the shade.
    private void DrawMedals()
    {
        const float Left = 95, Side = 107;
        if (this.stage.PageButton("hanger", Left, 245, Side, Side, "Your looks", this.inAtelier))
        {
            this.inAtelier = this.showSync = false;
            this.open = null;
        }

        if (this.stage.PageButton("scissors", Left, 388, Side, Side, "Atelier: make a look of your own\nfrom every piece in the game", !this.inAtelier))
        {
            this.inAtelier = true;
            this.showSync = false;
        }
    }

    private void DrawImport()
    {
        using var disabled = ImRaii.Disabled(this.importer.Busy);
        if (this.wantsLink)
            ImGui.SetKeyboardFocusHere();
        this.wantsLink = false;
        var entered = this.stage.Field("##link", Style.Link, "Link of a glamour on Eorzea Collection", Ink.Link, ref this.input, 512, 287.5f, 191, 1050, ImGuiInputTextFlags.EnterReturnsTrue);
        if (this.stage.PageButton("paste", 1097, 79, 134, 61, "Takes the link you copied, or a look a friend sent you as text,\nor a whole page copied with Ctrl+A and Ctrl+C."))
            this.importer.Take(ImGui.GetClipboardText() ?? string.Empty);
        if (this.stage.PageButton("import", 1250, 80, 131, 60, "Takes the link you typed in the line below."))
        {
            entered = true;
            this.wantsLink = this.input.Length == 0;
        }

        if (entered && this.input.Length > 0)
            this.importer.Take(this.input);
    }

    // A slip of paper pinned on the page.
    private void DrawNote(float left)
    {
        const float Top = 430, Width = 560, Height = 262;
        var middle = left + (Width / 2);
        // The lists on the page are windows of their own, and those are in front of what is drawn on the page. So this is one too, and as the last one it is on top.
        ImGui.SetCursorScreenPos(this.stage.At(left, Top));
        using var slip = ImRaii.Child("note", new Vector2(Width, Height) * this.stage.Scale, false, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (!slip)
            return;
        this.stage.Part("note", left, Top);
        var waiting = this.importer.WaitsForPage;
        var text = this.importer.Busy ? "Reading the look..."
            : waiting != null ? $"{this.importer.Message} You can still get it: open the page, press Ctrl+A and then Ctrl+C. The look shows up here by itself."
            : this.importer.Message.Length > 0 ? this.importer.Message
            : "Find a look you like on Eorzea Collection, copy its link and press Paste. Or make one of your own.";
        var lines = this.stage.Wrap(text, Style.Field, 480);
        var baseline = Top + (this.importer.Busy ? 142 : 116) - ((lines.Count - 1) * 14);
        foreach (var line in lines)
        {
            this.stage.Write(line, Style.Field, Ink.Dark, middle - (this.stage.WidthOf(line, Style.Field) / 2), baseline);
            baseline += 28;
        }

        if (this.importer.Busy)
            return;
        var (first, second) = waiting != null ? ("Open the page", "Cancel") : this.importer.Message.Length > 0 ? ("OK", "") : ("Open Eorzea Collection", "Make my own");
        var width = this.stage.WidthOf(first, Style.Status) + 46 + (second.Length > 0 ? this.stage.WidthOf(second, Style.Status) + 52 : 0);
        var x = middle - (width / 2);
        if (this.stage.Button(first, true, ref x, Top + 206))
        {
            if (waiting != null)
                Util.OpenLink(waiting.Value.Page);
            else if (this.importer.Message.Length > 0)
                this.importer.StopWaiting();
            else
                Util.OpenLink(Site);
        }

        if (second.Length > 0 && this.stage.Button(second, false, ref x, Top + 206))
        {
            this.inAtelier = waiting == null;
            this.importer.StopWaiting();
            return;
        }

        // The clipboard is only read while the player was asked to copy the page.
        if (waiting == null || Environment.TickCount64 < this.nextClipboardCheck)
            return;
        this.nextClipboardCheck = Environment.TickCount64 + 500;
        this.importer.TakePage(ImGui.GetClipboardText() ?? string.Empty);
    }

    // Once a second is enough to follow what the player moves around.
    private void ReadBelongings()
    {
        if (this.readingFailed || Environment.TickCount64 < this.nextReading)
            return;
        this.nextReading = Environment.TickCount64 + 1000;
        try
        {
            this.belongings = this.player.Read();
            this.pieces.Belongings = this.belongings;
            this.pieces.Wearer = this.player.Wearer();
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "Could not read what the player owns");
            this.belongings = null;
            this.pieces.Belongings = null;
            this.readingFailed = true;
        }
    }

    private void DrawSync()
    {
        const float Left = 445.5f, Baseline = 242;
        if (this.stage.PageButton("sync", 243, 211, 132, 46, "Reads everything you own again and shows\nwhat still has to be opened. Opens your saddlebag\nfor a moment if it was not read since you logged in.")
            && this.belongings != null)
        {
            this.showSync = true;
            this.nextReading = 0;
            if (this.belongings.Sources.Any(source => source is { Storage: Storage.Saddlebag, Freshness: not Freshness.Current }))
                this.player.OpenSaddlebag();
        }

        var end = this.showSync ? 1021 : this.inAtelier ? 1335 : this.open != null ? 1021 : this.catalog.DrawPages();
        var (mark, state) = this.belongings switch
        {
            null when this.readingFailed => ("mark-none", "Could not read what you own. The game may have been updated."),
            null => ("mark-wait", "Log in to see what you already own."),
            { } known when known.Sources.All(source => source.Freshness == Freshness.Current) => ("mark-good", known.SyncState),
            { } known => ("mark-old", known.SyncState),
        };
        this.stage.Part(mark);
        var fitting = this.stage.Fit(state, Style.Status, end - Left - 10);
        this.stage.Write(fitting, Style.Status, Ink.Dark, Left, Baseline);
        if (fitting != state && this.stage.Points(Left, 216, end - Left - 10, 36))
            this.stage.Tooltip(state);
    }

    private void DrawSources()
    {
        const float Left = 243, Top = 326, Width = 790, Row = 62;
        ImGui.SetCursorScreenPos(this.stage.At(Left, Top));
        using var list = ImRaii.Child("sources", new Vector2(Width, 584) * this.stage.Scale);
        if (!list)
            return;
        var start = this.stage.From(ImGui.GetCursorScreenPos());
        var end = start.X + Width - (ImGui.GetScrollMaxY() > 0 ? 18 : 0);
        var y = start.Y;
        Source("Inventory, armoury chest and what you wear", Freshness.Current, "Always up to date");
        foreach (var source in this.belongings!.Sources)
        {
            var read = source.Read is { } time ? $"Read {time.ToLocalTime().ToString("MMM d, HH:mm", CultureInfo.InvariantCulture)}" : "Read before";
            Source(source.Title, source.Freshness, source.Freshness switch
            {
                Freshness.Current => $"Up to date, {source.Items} different items",
                Freshness.Earlier => $"{read}. {source.HowTo}",
                _ => $"Never read. {source.HowTo}",
            });
        }

        ImGui.SetCursorScreenPos(this.stage.At(start.X, start.Y));
        ImGui.Dummy(new Vector2(1, (y - start.Y) * this.stage.Scale));

        void Source(string title, Freshness freshness, string state)
        {
            if (y > start.Y)
                this.stage.Wide("line", start.X, y - 6, end - start.X, 30);
            this.stage.Part(freshness switch { Freshness.Current => "mark-good", Freshness.Earlier => "mark-old", _ => "mark-none" }, start.X + 2, y + 13);
            this.stage.Write(this.stage.Fit(title, Style.Title, end - start.X - 60), Style.Title, Ink.Dark, start.X + 52, y + 28);
            this.stage.Write(this.stage.Fit(state, Style.Detail, end - start.X - 60), Style.Detail, freshness == Freshness.Current ? Ink.Good : Ink.Soft, start.X + 52, y + 50);
            y += Row;
        }
    }

    // The cross, the corner that changes the size, and the menu.
    private void DrawCorner()
    {
        if (this.stage.PageButton("close", 1393, 55, 40, 40, string.Empty))
            this.IsOpen = false;

        if (!this.configuration.Locked)
        {
            var (_, hovered, held) = this.stage.Area("size", 1436, 912, 56, 62);
            if (hovered || held)
                ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeNwse);
            if (hovered && !held)
                this.stage.Tooltip("Pull to change the size");
            var reach = (ImGui.GetMousePos() - ImGui.GetWindowPos()) / Art.Size;
            if (held)
            {
                this.pulledFrom ??= ((reach.X + reach.Y) / 2) - this.scale;
                this.scale = ((reach.X + reach.Y) / 2) - this.pulledFrom.Value;
            }
            else if (this.pulledFrom != null)
            {
                this.pulledFrom = null;
                this.KeepSize(this.scale);
            }
        }

        if (ImGui.IsMouseClicked(ImGuiMouseButton.Right) && this.OnFrame())
            ImGui.OpenPopup("menu");
        using var padding = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(12, 10) * this.stage.Scale);
        using var menu = ImRaii.Popup("menu");
        if (!menu)
            return;
        if (ImGui.MenuItem("Open Eorzea Collection"))
            Util.OpenLink(Site);
        ImGui.Separator();
        foreach (var (name, size) in (ReadOnlySpan<(string, float)>)[("Small", 0.6f), ("Medium", 0.75f), ("As large as the design", 1)])
        {
            if (ImGui.MenuItem(name, string.Empty, MathF.Abs(this.scale - size) < 0.005f))
                this.KeepSize(size);
        }

        ImGui.Separator();
        if (ImGui.MenuItem("Market board prices from Universalis", string.Empty, this.configuration.MarketPrices))
        {
            this.configuration.MarketPrices = !this.configuration.MarketPrices;
            this.configuration.Save();
        }

        if (ImGui.IsItemHovered())
            this.stage.Tooltip("Looks up what pieces cost on the website Universalis.\nIt is told the pieces and your world, not who you are.");
        if (ImGui.MenuItem("Lock position and size", string.Empty, this.configuration.Locked))
        {
            this.configuration.Locked = !this.configuration.Locked;
            this.configuration.Save();
        }
    }

    private void KeepSize(float size)
    {
        this.scale = this.configuration.WindowScale = size;
        this.configuration.Save();
    }

    // The window can be taken anywhere next to what reacts to the mouse.
    private void MoveWindow()
    {
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
            this.moving = false;
        else if (ImGui.IsMouseClicked(ImGuiMouseButton.Left) && this.OnFrame() && !this.configuration.Locked)
            this.moving = true;
        if (this.moving)
            ImGui.SetWindowPos(ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta);

        var mouse = this.stage.From(ImGui.GetMousePos());
        if (!this.moving && this.OnFrame() && mouse is { X: > 440 and < 940, Y: > 30 and < 145 })
            this.stage.Tooltip("Drag to move the window, right click for more");
    }

    private bool OnFrame() => ImGui.IsWindowHovered() && !ImGui.IsAnyItemHovered();
}
