using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Utility;
using TailorsErrands.Looks;
using TailorsErrands.Pages;
using TailorsErrands.Ways;
using TailorsErrands.Windows;

namespace TailorsErrands.Gallery;

/// <summary>The looks as large pictures, and the errands as a route of thread between pieces of cloth.</summary>
internal sealed class GalleryDesign : IDesign
{
    private const float Bar = 44; // the line at the top

    private readonly Easel easel;
    private readonly Session session;
    private readonly Portraits portraits;
    private readonly WindowFrame frame;
    private readonly RunPage runs;
    private readonly HomePage home;
    private readonly OneLookPage oneLook;
    private readonly AtelierPage atelier;
    private readonly StoresPage stores;
    private readonly Strip strip;
    private readonly Menu menu;
    private bool wantsLink;

    public GalleryDesign(Easel easel, Portraits portraits, Session session, WindowFrame frame, WayBook ways, Guidepost guidepost, Figure figure)
    {
        (this.easel, this.session, this.portraits, this.frame) = (easel, session, portraits, frame);
        var doll = new Doll(easel, figure);
        this.runs = new RunPage(easel, session);
        this.home = new HomePage(easel, session, portraits);
        this.oneLook = new OneLookPage(easel, session, ways, guidepost, doll, this.runs);
        this.atelier = new AtelierPage(easel, session, doll);
        this.stores = new StoresPage(easel, session);
        this.strip = new Strip(easel, session, portraits);
        this.menu = new Menu(easel, session.Configuration, frame, this.Sizes);
    }

    public Vector2 Size => Easel.Size;

    public float Smallest => 0.7f;

    public IReadOnlyList<(string Name, float Scale)> Sizes { get; } = [("Small", 0.8f), ("Medium", 0.9f), ("As large as the design", 1)];

    private Palette Ink => this.easel.Ink;

    public float ScaleFor(float largest)
    {
        var scale = 0.72f * largest;
        return scale is > 0.95f and < 1.15f ? 1 : scale;
    }

    public bool Prepare(float scale)
    {
        var done = this.easel.Prepare(scale);
        if (done)
            this.home.Prepare(scale);
        return done;
    }

    public bool Covers(Vector2 screen) => this.easel.From(screen) is { X: >= 0, Y: >= 0 } place && place.X < this.Size.X && place.Y < this.Size.Y;

    public IDisposable Style(float scale)
    {
        var all = Palette.All;
        this.easel.Ink = all[Math.Clamp(this.session.Configuration.GalleryColours, 0, all.Count - 1)].Palette;
        return new Styled(this.Ink, scale);
    }

    public bool Begin(float scale, bool changing) => this.easel.Begin(scale, changing);

    public void Draw()
    {
        // What the clicks below change is drawn in the next frame, so everything here is on the page it belongs to.
        var (showsStores, inAtelier, open) = (this.session.ShowStores, this.session.InAtelier, this.session.Open);
        var (notice, asking) = (this.session.Notice, this.session.Runs.IsAsking);
        if (this.session.Removing is { } gone && (!this.session.Looks.Contains(gone) || showsStores || inAtelier))
            this.session.Removing = null; // the player went on with something else
        var removing = this.session.Removing;
        this.easel.Box(0, 0, this.Size.X, this.Size.Y, 6, this.Ink.Window);
        this.DrawBar(showsStores, inAtelier);
        if (open == null)
            this.oneLook.Forget();
        else
            this.home.Choose(open);

        var isEmpty = this.session.Looks.Count == 0 && !showsStores && !inAtelier;
        using (ImRaii.Disabled(asking || removing != null || notice is { Kind: not NoticeKind.Welcome }))
        {
            if (isEmpty)
                this.DrawStart();
            else if (showsStores)
                this.stores.Draw();
            else if (inAtelier)
                this.atelier.Draw();
            else if (open != null)
                this.oneLook.Draw(open);
            else
                this.home.Draw();
            if (!isEmpty && (showsStores || (!inAtelier && open != null)))
                this.strip.Draw();
        }

        if (notice is { Kind: not NoticeKind.Welcome })
            this.DrawNotice(notice);
        else if (asking)
            this.runs.DrawQuestion();
        else if (removing != null)
            this.DrawRemoval(removing);
        this.easel.Frame(0, 0, this.Size.X, this.Size.Y, 6, this.Ink.Edge);
        this.DrawCorner();
        this.menu.Draw();
        this.MoveWindow();
    }

    private void DrawBar(bool showsStores, bool inAtelier)
    {
        const float Middle = Bar / 2, Gap = 9, Y = 8;
        this.easel.Box(0, 0, this.Size.X, Bar, 6, this.Ink.Bar, ImDrawFlags.RoundCornersTop);
        this.easel.Across(0, Bar - 1, this.Size.X);
        this.easel.Thing(Thing.Raccoon, 24, Middle, 28, this.Ink.Bar);
        this.easel.Write("Tailor's Errands", Font.Bold16, this.Ink.Text, 47, Middle);
        var left = 47 + this.easel.WidthOf("Tailor's Errands", Font.Bold16) + Gap;
        var knows = this.session.Pieces.Belongings != null;
        var (clicked, end) = this.easel.Segment(["Looks", "Atelier", "Belongings"], showsStores ? 2 : inAtelier ? 1 : 0, left, Y + 1, dead: knows ? int.MaxValue : 2);
        if (!knows && this.easel.Points(end - 86, Y, 86, 28))
            this.easel.Tooltip("Log in to see where your things are.");
        if (clicked == 0)
            this.session.GoHome();
        else if (clicked == 1)
            this.session.GoToAtelier();
        else if (clicked == 2)
            this.session.ShowStores = true;

        if (this.easel.IconButton("close", Sketch.Cross, 1202, Y, 28, "Close"))
            this.frame.IsClosing = true;
        if (this.easel.IconButton("settings", Sketch.Gear, 1165, Y, 28, "Settings: another design, other colours and more", this.menu.IsOpen))
            ImGui.OpenPopup(Menu.Id);
        if (this.easel.IconButton("sync", Sketch.Sync, 1128, Y, 28, "Sync\nReads everything you own again and shows what still has to be opened. Opens your saddlebag for a moment if it was not read since you logged in.", works: knows))
            this.session.Sync();

        const float Most = 250;
        var state = this.session.SyncState;
        var words = this.easel.Fit(state.Words, Font.Text14, Most);
        var right = this.easel.AtRight(words, Font.Text14, this.Ink.Text3, 1128 - Gap, Middle);
        this.easel.Circle(right - 11, Middle, 4, state.Sign.Mark switch { Mark.Good => this.Ink.Good, Mark.Old => this.Ink.Warning, Mark.Missing => this.Ink.Bad, _ => this.Ink.Text4 });
        if (words != state.Words && this.easel.Points(right - 15, Y, 1119 - right + 15, 28))
            this.easel.Tooltip(state.Words);
        right -= 15 + Gap;
        this.easel.Down(right, 12, 20, this.Ink.Edge);
        right -= Gap + this.easel.WidthOfButton("Paste");
        var isFree = !this.session.IsImporting;
        if (this.easel.Button("Paste", Role.Primary, right, Y, works: isFree, tooltip: "Takes the link you copied, or a look a friend sent you as text,\nor a whole page copied with Ctrl+A and Ctrl+C."))
            this.session.Paste();
        right -= Gap + this.easel.WidthOfButton("Import");
        var link = this.session.Link;
        var entered = false;
        if (this.easel.Button("Import", Role.Normal, right, Y, works: isFree, tooltip: "Takes the link you typed in the line next to it."))
        {
            entered = true;
            this.wantsLink = link.Length == 0;
        }

        using var disabled = ImRaii.Disabled(!isFree);
        if (this.wantsLink && !entered)
        {
            ImGui.SetKeyboardFocusHere();
            this.wantsLink = false;
        }

        entered |= this.easel.Field("##link", Sketch.Link, "Link of a glamour on Eorzea Collection", ref link, 512, end + Gap, Y, right - end - (2 * Gap), 28, flags: ImGuiInputTextFlags.EnterReturnsTrue);
        this.session.Link = link;
        if (entered && link.Length > 0)
            this.session.Import(link);
    }

    // There is no look yet, only the places for them.
    private void DrawStart()
    {
        const int Columns = 7;
        const float Gap = 12, Wide = (1240 - 28 - ((Columns - 1) * Gap)) / Columns, High = 334;
        for (var i = 0; i < 2 * Columns; i++)
        {
            float x = 14 + (i % Columns * (Wide + Gap)), y = 60 + (i / Columns * (High + Gap));
            this.easel.Dashed(x, y, Wide, High, 4, this.Ink.Line);
            this.easel.Thing(Thing.Form, x + (Wide / 2), y + (High / 2), 0.65f, this.Ink.Field, this.Ink.Field, this.Ink.Window, 0);
        }

        const float Width = 640, Height = 398, Left = (1240 - Width) / 2, Top = Bar + ((760 - Bar - Height) / 2), Middle = 620;
        this.easel.Card(Left, Top, Width, Height, fill: this.Ink.Page, rounding: 8);
        var map = new Cloth(this.easel, Left + 40, Top + 26, 560, 190);
        map.Thread(new Curve(new(4, 148), new(80, 40), new(180, 30), new(250, 96)), true);
        map.Thread(new Curve(new(250, 96), new(300, 140), new(340, 130), new(396, 78)), true);
        map.Thread(new Curve(new(396, 78), new(440, 40), new(500, 50), new(556, 22)), false);
        map.Put(Thing.Needle, 330, 112, 1.3f, turn: -34);
        map.Put(Thing.Spool, 96, 70, 0.95f, turn: 10);
        map.Put(Thing.Scissors, 480, 90, 0.8f, turn: 20);
        this.easel.Centred("No looks yet", Font.Bold24, this.Ink.Text, Middle, Top + 246);
        this.easel.Paragraph("Find a look you like on Eorzea Collection, copy its link and press Paste. Or make one of your own.", Font.Text16, this.Ink.Text2, Middle - 220, Top + 272, Middle + 220, true);
        const string Open = "Open Eorzea Collection", Make = "Make my own";
        var (first, second) = (this.easel.WidthOfButton(Open, Font.Bold15), this.easel.WidthOfButton(Make, Font.Bold15));
        var left = Middle - ((first + 8 + second) / 2);
        if (this.easel.Button(Open, Role.Primary, left, Top + 334, first, 34, Font.Bold15))
            Util.OpenLink(Session.Site);
        if (this.easel.Button(Make, Role.Normal, left + first + 8, Top + 334, second, 34, Font.Bold15))
            this.session.GoToAtelier();
    }

    private void DrawNotice(Notice notice)
        => this.easel.Slip("notice", Bar, 470, (x, y, end) =>
        {
            if (notice.Kind == NoticeKind.Busy)
            {
                this.easel.Spinner(x + 20, y + 20, 40);
                this.easel.Write(notice.Words, Font.Bold18, this.Ink.Text, x + 54, y + 20);
                return y + 40;
            }

            var isPage = notice.Kind == NoticeKind.Page;
            y = RunPage.DrawHeading(this.easel, isPage ? Thing.Scroll : Thing.Raccoon, isPage ? "One more step" : "Nothing to import", notice.Words, x, y, end);
            if (notice.First.Length == 0)
                return y;
            y += 16;
            var (accepts, declines) = RunPage.DrawAnswers(this.easel, notice.First, notice.Second, y, end);
            if (accepts)
                this.session.Accept(notice);
            else if (declines)
                this.session.Decline(notice);
            return y + 32;
        });

    private void DrawRemoval(Look look)
        => this.easel.Slip("removal", Bar, 470, (x, y, end) =>
        {
            var about = $"\"{LookWords.TitleOf(look)}\" and its picture are deleted{(look.Link.Length > 0 ? ". You can import it again with its link." : " for good.")} Nothing changes in the game.";
            y = RunPage.DrawHeading(this.easel, Thing.Scissors, "Remove this look?", about, x, y, end, this.portraits.Find(look, this.easel.Scale)?.Face) + 16;
            var obstacle = this.session.NeededFor(look);
            if (obstacle.Length > 0)
                y = this.easel.Paragraph(obstacle, Font.Text14, this.Ink.Bad, x, y, end) + 12;
            var (removes, cancels) = RunPage.DrawAnswers(this.easel, "Remove", "Cancel", y, end, obstacle.Length == 0, Role.Danger);
            if (removes)
                this.session.Remove(look);
            if (removes || cancels)
                this.session.Removing = null;
            return y + 32;
        });

    // The corner that changes the size.
    private void DrawCorner()
    {
        if (this.frame.IsLocked)
            return;
        var (_, hovered, held) = this.easel.Area("size", 1222, 742, 18, 18);
        if (hovered || held)
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeNwse);
        if (hovered && !held)
            this.easel.Tooltip("Pull to change the size");
        this.easel.Icon(Sketch.Size, 1232, 752, 12, hovered || held ? this.Ink.Text : this.Ink.Text4);
        this.frame.Pull(held, this.Size);
    }

    // The window can be taken anywhere next to what reacts to the mouse.
    private void MoveWindow()
    {
        var isFree = ImGui.IsWindowHovered() && !ImGui.IsAnyItemHovered();
        this.frame.Move(isFree);
        if (isFree && ImGui.IsMouseClicked(ImGuiMouseButton.Right))
            ImGui.OpenPopup(Menu.Id);
    }

    /// <summary>For what ImGui draws by itself.</summary>
    private sealed class Styled : IDisposable
    {
        private readonly int colours;

        public Styled(Palette ink, float scale)
        {
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
            ImGui.PushStyleVar(ImGuiStyleVar.ChildBorderSize, 0f);
            ImGui.PushStyleVar(ImGuiStyleVar.DisabledAlpha, 1f);
            ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarSize, 8 * scale);
            (ImGuiCol What, Vector4 Colour)[] all =
            [
                (ImGuiCol.ChildBg, default), (ImGuiCol.ScrollbarBg, default), (ImGuiCol.ScrollbarGrab, ink.Lit), (ImGuiCol.ScrollbarGrabHovered, ink.Text4),
                (ImGuiCol.ScrollbarGrabActive, ink.Text3), (ImGuiCol.TextSelectedBg, ink.Accent with { W = 0.35f }), (ImGuiCol.NavHighlight, default),
            ];
            foreach (var (what, colour) in all)
                ImGui.PushStyleColor(what, colour);
            this.colours = all.Length;
        }

        public void Dispose()
        {
            ImGui.PopStyleColor(this.colours);
            ImGui.PopStyleVar(6);
        }
    }
}
