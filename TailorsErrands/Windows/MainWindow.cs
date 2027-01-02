using System;
using System.Diagnostics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using TailorsErrands.Pages;

namespace TailorsErrands.Windows;

/// <summary>The window. What is in it is drawn by the design the player chose.</summary>
public sealed class MainWindow : Window
{
    // The page draws what a window normally has. The wheel turns pages and zooms the character.
    private const ImGuiWindowFlags Bare = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse
        | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize;

    private readonly Session session;
    private readonly WindowFrame frame;
    private readonly IDesign book;
    private readonly IDesign gallery;
    private IDesign design; // the one of this frame, even if the player just chose the other one
    private IDisposable? style;

    private readonly long prepareUntil = Environment.TickCount64 + 60_000; // whatever goes wrong, it does not go on forever
    private bool prepared;
    private long opened;
    private bool seen;

    public MainWindow(Session session, WindowFrame frame, IDesign book, IDesign gallery)
        : base("Tailor's Errands###TailorsErrandsMain", Bare)
    {
        (this.session, this.frame, this.book, this.gallery, this.design) = (session, frame, book, gallery, book);
        this.SizeCondition = ImGuiCond.Always;
        this.AllowBackgroundBlur = false; // it would blur the corners the window does not have
    }

    private IDesign Chosen => this.frame.Layout == Layout.Book ? this.book : this.gallery;

    /// <summary>Makes way while the game asks about a glamour plate, because our window is always in front of those of the game.</summary>
    public override bool DrawConditions() => !this.session.Plates.IsAsked;

    // This runs in every frame, also while the window is closed. The pictures and letters take a moment to make, and the player should not have to wait for them.
    public override void PreOpenCheck()
    {
        if (!this.prepared && Environment.TickCount64 <= this.prepareUntil)
            this.prepared = this.Chosen.Prepare(this.frame.Fit(this.Chosen));
    }

    public override void PreDraw()
    {
        this.design = this.Chosen;
        this.frame.Begin(this.design);
        this.Size = this.design.Size * this.frame.Scale / ImGuiHelpers.GlobalScale;

        // Clicks next to the outline of the window belong to the game.
        var free = !ImGui.IsMouseDown(ImGuiMouseButton.Left) && !ImGui.IsMouseDown(ImGuiMouseButton.Right) && !this.design.Covers(ImGui.GetMousePos());
        this.Flags = free ? Bare | ImGuiWindowFlags.NoMouseInputs : Bare;
        this.style = this.design.Style(this.frame.Scale);
    }

    public override void PostDraw() => this.style?.Dispose();

    public override void OnOpen()
    {
        this.opened = Stopwatch.GetTimestamp();
        this.session.Pieces.Load(this.session.Looks);
    }

    public void OpenWith(string text)
    {
        this.IsOpen = true;
        this.session.Import(text);
    }

    public override void Draw()
    {
        this.session.Update();
        if (!this.design.Begin(this.frame.Scale, this.frame.IsChanging))
            return;
        if (!this.seen)
            Plugin.Log.Information("The window was there {Time:0} ms after it was opened", Stopwatch.GetElapsedTime(this.opened).TotalMilliseconds);
        this.seen = true;
        this.design.Draw();
        if (this.frame.IsClosing)
            this.IsOpen = this.frame.IsClosing = false;
    }
}
