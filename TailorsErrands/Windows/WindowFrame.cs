using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace TailorsErrands.Windows;

/// <summary>What the player does with the window itself: its design, its size, where it is, and closing it.</summary>
public sealed class WindowFrame(Configuration configuration)
{
    private float? pulledFrom; // how far the mouse was from the corner of the window when it took hold of it

    /// <summary>Pixels on the screen for one pixel of the design. 0 until it is known.</summary>
    public float Scale { get; private set; }

    /// <summary>The player pulls at the corner.</summary>
    public bool IsChanging => this.pulledFrom != null;

    public bool IsMoving { get; private set; }

    /// <summary>The player pressed the cross.</summary>
    public bool IsClosing { get; set; }

    public Layout Layout
    {
        get => configuration.Layout;
        set
        {
            if (configuration.Layout == value)
                return;
            configuration.Layout = value;
            configuration.Save();
            this.Scale = 0;
            this.pulledFrom = null;
        }
    }

    public bool IsLocked
    {
        get => configuration.Locked;
        set
        {
            configuration.Locked = value;
            configuration.Save();
        }
    }

    public bool ShowsPrices
    {
        get => configuration.MarketPrices;
        set
        {
            configuration.MarketPrices = value;
            configuration.Save();
        }
    }

    private float Kept
    {
        get => this.Layout == Layout.Book ? configuration.WindowScale : configuration.GalleryScale;
        set
        {
            if (this.Layout == Layout.Book)
                configuration.WindowScale = value;
            else
                configuration.GalleryScale = value;
        }
    }

    /// <summary>Finds the size the player chose. Until they do, it is one that suits the screen.</summary>
    public float Fit(IDesign design)
    {
        var screen = ImGui.GetMainViewport().Size;
        var largest = MathF.Max(design.Smallest, MathF.Min(screen.X / design.Size.X, screen.Y / design.Size.Y));
        var wanted = this.Scale > 0 ? this.Scale : this.Kept > 0 ? this.Kept : design.ScaleFor(largest);
        return Math.Clamp(wanted, design.Smallest, MathF.Max(largest, 1));
    }

    /// <summary>Call it in every frame, before drawing.</summary>
    public void Begin(IDesign design) => this.Scale = this.Fit(design);

    public void Keep(float scale)
    {
        this.Scale = this.Kept = scale;
        configuration.Save();
    }

    /// <summary>Changes the size while the player holds the corner. Call it in every frame.</summary>
    /// <param name="size">Of the window, for a scale of 1.</param>
    public void Pull(bool held, Vector2 size)
    {
        var reach = (ImGui.GetMousePos() - ImGui.GetWindowPos()) / size;
        if (held)
        {
            this.pulledFrom ??= ((reach.X + reach.Y) / 2) - this.Scale;
            this.Scale = ((reach.X + reach.Y) / 2) - this.pulledFrom.Value;
        }
        else if (this.pulledFrom != null)
        {
            this.pulledFrom = null;
            this.Keep(this.Scale);
        }
    }

    /// <summary>Moves the window with the mouse. Call it in every frame.</summary>
    /// <param name="free">The mouse is over a place to take the window.</param>
    public void Move(bool free)
    {
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
            this.IsMoving = false;
        else if (ImGui.IsMouseClicked(ImGuiMouseButton.Left) && free && !this.IsLocked)
            this.IsMoving = true;
        if (this.IsMoving)
            ImGui.SetWindowPos(ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta);
    }
}
