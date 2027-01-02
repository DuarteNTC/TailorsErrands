using System;
using System.Collections.Generic;
using System.Numerics;

namespace TailorsErrands.Windows;

/// <summary>Which design the window has.</summary>
public enum Layout
{
    /// <summary>The book with the raccoon.</summary>
    Book,

    /// <summary>The looks as large pictures, and the errands as a route on a map.</summary>
    Gallery,
}

/// <summary>Draws the window in its own way. What is open and what the player changes is in the <see cref="Pages.Session"/>, so it goes on with another design.</summary>
public interface IDesign
{
    /// <summary>In pixels, for a scale of 1.</summary>
    Vector2 Size { get; }

    float Smallest { get; }

    /// <summary>The sizes to choose from.</summary>
    IReadOnlyList<(string Name, float Scale)> Sizes { get; }

    /// <summary>The scale until the player chooses one.</summary>
    /// <param name="largest">The one that just fits on the screen.</param>
    float ScaleFor(float largest);

    /// <summary>Has everything made that is needed for a scale. That happens in the background, so call it in every frame until it is done.</summary>
    /// <returns>Whether it is.</returns>
    bool Prepare(float scale);

    /// <summary>Whether there is something of the window in a place on the screen. Clicks next to it belong to the game.</summary>
    bool Covers(Vector2 screen);

    /// <summary>Sets the style for everything that ImGui draws by itself.</summary>
    /// <returns>Takes it back.</returns>
    IDisposable Style(float scale);

    /// <summary>Call it inside of the window, before drawing.</summary>
    /// <param name="changing">While the size still changes, everything is drawn with what was made for the size before.</param>
    /// <returns>False while there is nothing to draw with yet.</returns>
    bool Begin(float scale, bool changing);

    void Draw();
}
