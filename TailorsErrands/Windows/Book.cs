using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Utility;
using TailorsErrands.Character;
using TailorsErrands.Looks;
using TailorsErrands.Owned;
using TailorsErrands.Pages;
using TailorsErrands.Ways;

namespace TailorsErrands.Windows;

/// <summary>The book with the raccoon. Its picture is design/window.png, and everything that does not change is drawn from there, see <see cref="Art"/>.</summary>
public sealed class Book : IDesign
{
    private readonly Stage stage;
    private readonly Session session;
    private readonly WindowFrame frame;
    private readonly Catalog catalog;
    private readonly LookView lookView;
    private readonly AtelierView atelier;
    private readonly RunView runs;
    private bool wantsLink;

    public Book(Stage stage, Session session, WindowFrame frame, WayBook ways, Guidepost guidepost, Figure figure, LookPictures pictures, CardPhotos photos)
    {
        (this.stage, this.session, this.frame) = (stage, session, frame);
        var (pieces, needs) = (session.Pieces, new NeedView(stage, guidepost));
        var box = new CharacterBox(stage, pieces, figure);
        this.runs = new RunView(stage, pieces, session.Runs);
        this.catalog = new Catalog(stage, pieces, session.Words, pictures, photos);
        this.lookView = new LookView(stage, session, box, new PieceList(stage, pieces), new PlateView(stage, pieces, session.Plates), new ExportView(stage, session.Export),
            new WayView(stage, session.Trail, pieces, ways, guidepost, needs, session, this.runs), new ErrandView(stage, session, ways, guidepost, needs, this.runs), this.runs);
        this.atelier = new AtelierView(stage, session.Atelier, pieces, box);
    }

    /// <summary>For the preview tool: the line of the menu that leads to the other design, on the screen.</summary>
    internal Action<string, Vector2, Vector2>? Seen { get; set; }

    public Vector2 Size => Art.Size;

    public float Smallest => 0.45f;

    public IReadOnlyList<(string Name, float Scale)> Sizes { get; } = [("Small", 0.6f), ("Medium", 0.75f), ("As large as the design", 1)];

    public float ScaleFor(float largest) => 0.72f * largest;

    public bool Prepare(float scale)
    {
        var done = this.stage.Prepare(scale);
        if (done)
            this.catalog.Prepare(this.session.Looks);
        return done;
    }

    public bool Covers(Vector2 screen) => this.stage.Covers(screen);

    public IDisposable Style(float scale)
    {
        Ink.Push(scale);
        return new Styled();
    }

    public bool Begin(float scale, bool changing) => this.stage.Begin(scale, changing);

    public void Draw()
    {
        // What the clicks below change is drawn in the next frame, so everything here is on the page it belongs to.
        var (stores, inAtelier) = (this.session.ShowStores, this.session.InAtelier);
        this.stage.Page(inAtelier && !stores);
        this.DrawMedals();
        this.DrawImport();
        this.DrawSync();
        var (notice, asking) = (this.session.Notice, this.session.Runs.IsAsking);
        using (ImRaii.Disabled(notice != null || asking))
            this.DrawPage(stores, inAtelier);
        if (notice != null)
            this.DrawNotice(notice, inAtelier && !stores ? 540 : 356);
        else if (asking)
            this.runs.DrawQuestion();
        this.DrawCorner();
        this.MoveWindow();
    }

    private void DrawPage(bool stores, bool inAtelier)
    {
        if (stores)
        {
            var x = 241f;
            if (this.stage.Button(inAtelier ? "‹ Atelier" : this.session.Open == null ? "‹ Catalog" : "‹ Look", true, ref x, 283))
                this.session.ShowStores = false;
            this.stage.Write("Where your things are", Windows.Style.Title, Ink.Dark, x + 10, 290);
            this.DrawStores();
        }
        else if (inAtelier)
        {
            var choice = this.atelier.DrawButtons();
            this.atelier.Draw();
            if (choice == AtelierView.Choice.Back)
                this.session.GoHome();
            else if (choice != AtelierView.Choice.Stay)
                this.session.LeaveAtelier(choice == AtelierView.Choice.Export);
        }
        else if (this.session.Open is { } look)
        {
            var choice = this.lookView.DrawButtons(look);
            if (this.lookView.Draw(look))
                this.session.Configuration.Save();
            if (choice == LookView.Choice.Remove)
                this.session.Remove(look);
            else if (choice == LookView.Choice.Edit)
                this.session.Edit(look);
            else if (choice == LookView.Choice.Back)
                this.session.Open = null;
        }
        else
        {
            this.catalog.DrawSearch(this.session.Looks);
            this.session.Open = this.catalog.Draw(this.session.Looks);
        }
    }

    // The ways to the two parts of the book. The one that is not open lies in the shade. The small one below is for the settings.
    private void DrawMedals()
    {
        const float Left = 95, Side = 107;
        var inAtelier = this.session.InAtelier;
        if (this.stage.PageButton("hanger", Left, 245, Side, Side, "Your looks", inAtelier))
            this.session.GoHome();
        if (this.stage.PageButton("scissors", Left, 388, Side, Side, "Atelier: make a look of your own\nfrom every piece in the game", !inAtelier))
            this.session.GoToAtelier();
        if (this.stage.PageButton("settings", 109, 689.5f, 79, 79, "Settings: another design, the size of the window and more"))
            ImGui.OpenPopup("menu");
    }

    private void DrawImport()
    {
        using var disabled = ImRaii.Disabled(this.session.IsImporting);
        if (this.wantsLink)
            ImGui.SetKeyboardFocusHere();
        this.wantsLink = false;
        var link = this.session.Link;
        var entered = this.stage.Field("##link", Windows.Style.Link, "Link of a glamour on Eorzea Collection", Ink.Link, ref link, 512, 287.5f, 191, 1050, ImGuiInputTextFlags.EnterReturnsTrue);
        this.session.Link = link;
        if (this.stage.PageButton("paste", 1097, 79, 134, 61, "Takes the link you copied, or a look a friend sent you as text,\nor a whole page copied with Ctrl+A and Ctrl+C."))
            this.session.Paste();
        if (this.stage.PageButton("import", 1250, 80, 131, 60, "Takes the link you typed in the line below."))
        {
            entered = true;
            this.wantsLink = link.Length == 0;
        }

        if (entered && link.Length > 0)
            this.session.Import(link);
    }

    // A slip of paper pinned on the page.
    private void DrawNotice(Notice notice, float left)
    {
        const float Top = 430, Width = 560, Height = 262;
        var middle = left + (Width / 2);
        // The lists on the page are windows of their own, and those are in front of what is drawn on the page. So this is one too, and as the last one it is on top.
        ImGui.SetCursorScreenPos(this.stage.At(left, Top));
        using var slip = ImRaii.Child("note", new Vector2(Width, Height) * this.stage.Scale, false, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (!slip)
            return;
        this.stage.Part("note", left, Top);
        var lines = this.stage.Wrap(notice.Words, Windows.Style.Field, 480);
        var baseline = Top + (notice.First.Length == 0 ? 142 : 116) - ((lines.Count - 1) * 14);
        foreach (var line in lines)
        {
            this.stage.Write(line, Windows.Style.Field, Ink.Dark, middle - (this.stage.WidthOf(line, Windows.Style.Field) / 2), baseline);
            baseline += 28;
        }

        if (notice.First.Length == 0)
            return;
        var width = this.stage.WidthOf(notice.First, Windows.Style.Status) + 46 + (notice.Second.Length > 0 ? this.stage.WidthOf(notice.Second, Windows.Style.Status) + 52 : 0);
        var x = middle - (width / 2);
        if (this.stage.Button(notice.First, true, ref x, Top + 206))
            this.session.Accept(notice);
        if (notice.Second.Length > 0 && this.stage.Button(notice.Second, false, ref x, Top + 206))
            this.session.Decline(notice);
    }

    private void DrawSync()
    {
        const float Left = 445.5f, Baseline = 242;
        if (this.stage.PageButton("sync", 243, 211, 132, 46, "Reads everything you own again and shows\nwhat still has to be opened. Opens your saddlebag\nfor a moment if it was not read since you logged in."))
            this.session.Sync();
        var end = this.session.ShowStores ? 1021 : this.session.InAtelier ? 1335 : this.session.Open != null ? 1021 : this.catalog.DrawPages();
        var state = this.session.SyncState;
        this.stage.Part(Stage.NameOf(state.Sign.Mark));
        var fitting = this.stage.Fit(state.Words, Windows.Style.Status, end - Left - 10);
        this.stage.Write(fitting, Windows.Style.Status, Ink.Dark, Left, Baseline);
        if (fitting != state.Words && this.stage.Points(Left, 216, end - Left - 10, 36))
            this.stage.Tooltip(state.Words);
    }

    private void DrawStores()
    {
        const float Left = 243, Top = 326, Width = 790, Row = 62;
        ImGui.SetCursorScreenPos(this.stage.At(Left, Top));
        using var list = ImRaii.Child("sources", new Vector2(Width, 584) * this.stage.Scale);
        if (!list)
            return;
        var start = this.stage.From(ImGui.GetCursorScreenPos());
        var end = start.X + Width - (ImGui.GetScrollMaxY() > 0 ? 18 : 0);
        var y = start.Y;
        foreach (var store in this.session.Stores)
        {
            if (y > start.Y)
                this.stage.Wide("line", start.X, y - 6, end - start.X, 30);
            this.stage.Part(Stage.NameOf(store.Freshness switch { Freshness.Current => Mark.Good, Freshness.Earlier => Mark.Old, _ => Mark.Missing }), start.X + 2, y + 13);
            this.stage.Write(this.stage.Fit(store.Title, Windows.Style.Title, end - start.X - 60), Windows.Style.Title, Ink.Dark, start.X + 52, y + 28);
            this.stage.Write(this.stage.Fit(store.Words, Windows.Style.Detail, end - start.X - 60), Windows.Style.Detail, store.Freshness == Freshness.Current ? Ink.Good : Ink.Soft, start.X + 52, y + 50);
            y += Row;
        }

        ImGui.SetCursorScreenPos(this.stage.At(start.X, start.Y));
        ImGui.Dummy(new Vector2(1, (y - start.Y) * this.stage.Scale));
    }

    // The cross, the corner that changes the size, and the menu.
    private void DrawCorner()
    {
        if (this.stage.PageButton("close", 1393, 55, 40, 40, string.Empty))
            this.frame.IsClosing = true;

        if (!this.frame.IsLocked)
        {
            var (_, hovered, held) = this.stage.Area("size", 1436, 912, 56, 62);
            if (hovered || held)
                ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeNwse);
            if (hovered && !held)
                this.stage.Tooltip("Pull to change the size");
            this.frame.Pull(held, this.Size);
        }

        if (ImGui.IsMouseClicked(ImGuiMouseButton.Right) && OnFrame())
            ImGui.OpenPopup("menu");
        using var padding = ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(12, 10) * this.stage.Scale);
        using var menu = ImRaii.Popup("menu");
        if (menu)
            this.DrawMenu();
    }

    private void DrawMenu()
    {
        ImGui.TextDisabled("Design");
        ImGui.MenuItem("The book", string.Empty, true);
        if (ImGui.MenuItem("Gallery and route", string.Empty, false))
            this.frame.Layout = Layout.Gallery;
        this.Seen?.Invoke("Gallery and route", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.Separator();
        ImGui.TextDisabled("Size");
        foreach (var (name, size) in this.Sizes)
        {
            if (ImGui.MenuItem(name, string.Empty, MathF.Abs(this.frame.Scale - size) < 0.005f))
                this.frame.Keep(size);
        }

        ImGui.Separator();
        if (ImGui.MenuItem("Market board prices from Universalis", string.Empty, this.frame.ShowsPrices))
            this.frame.ShowsPrices = !this.frame.ShowsPrices;
        if (ImGui.IsItemHovered())
            this.stage.Tooltip("Looks up what pieces cost on the website Universalis.\nIt is told the pieces and your world, not who you are.");
        if (ImGui.MenuItem("Lock position and size", string.Empty, this.frame.IsLocked))
            this.frame.IsLocked = !this.frame.IsLocked;
        ImGui.Separator();
        if (ImGui.MenuItem("Open Eorzea Collection"))
            Util.OpenLink(Session.Site);
    }

    // The window can be taken anywhere next to what reacts to the mouse.
    private void MoveWindow()
    {
        this.frame.Move(OnFrame());
        var mouse = this.stage.From(ImGui.GetMousePos());
        if (!this.frame.IsMoving && OnFrame() && mouse is { X: > 440 and < 940, Y: > 30 and < 145 })
            this.stage.Tooltip("Drag to move the window, right click for more");
    }

    private static bool OnFrame() => ImGui.IsWindowHovered() && !ImGui.IsAnyItemHovered();

    private sealed class Styled : IDisposable
    {
        public void Dispose() => Ink.Pop();
    }
}
