using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Utility;
using TailorsErrands.Pages;
using TailorsErrands.Windows;

namespace TailorsErrands.Gallery;

/// <summary>The settings: which design the window has, its colours and its size, and what else the player can decide.</summary>
internal sealed class Menu(Easel easel, Configuration configuration, WindowFrame frame, IReadOnlyList<(string Name, float Scale)> sizes)
{
    public const string Id = "menu";

    private const float Left = 844, Width = 350, Top = 48, X = Left + 14, End = Left + Width - 14, Row = 34;

    public bool IsOpen { get; private set; }

    private Palette Ink => easel.Ink;

    public void Draw() => this.IsOpen = easel.Pop(Id, Left, Top, Width, 0, this.Ink.Pane, this.DrawAll);

    private float DrawAll()
    {
        const float Half = (End - X - 10) / 2;
        var y = Top + 12f;
        easel.Write("Layout", Font.Bold13, this.Ink.Text4, X, y + 9);
        y += 28;
        if (this.DrawLayout("The book", X, y, Half, false, DrawBook))
        {
            frame.Layout = Layout.Book;
            ImGui.CloseCurrentPopup();
        }

        this.DrawLayout("Gallery and route", X + Half + 10, y, Half, true, this.DrawMap);
        y += 74 + 24 + 10;
        this.DrawColours(y + (Row / 2));
        y += Row + 6;
        easel.Across(Left + 1, y, Width - 2);

        y += 13;
        easel.Write("Size", Font.Bold13, this.Ink.Text4, X, y + 9);
        var now = sizes.Select(size => size.Scale).ToList().FindIndex(scale => MathF.Abs(frame.Scale - scale) < 0.005f);
        if (easel.Segment([.. sizes.Select(size => size.Name)], now, X, y + 24, 28, width: End - X).Clicked is { } size)
            frame.Keep(sizes[size].Scale);
        y += 24 + 28 + 10;
        easel.Across(Left + 1, y, Width - 2);

        y += 6;
        if (this.DrawSwitch("Market board prices from Universalis", frame.ShowsPrices, y))
            frame.ShowsPrices = !frame.ShowsPrices;
        y = easel.Paragraph("Looks up what pieces cost on the website Universalis. It is told the pieces and your world, not who you are.", Font.Text13, this.Ink.Text3, X, y + Row, End - 46) + 8;
        if (this.DrawSwitch("Lock position and size", frame.IsLocked, y))
            frame.IsLocked = !frame.IsLocked;
        y += Row + 6;
        easel.Across(Left + 1, y, Width - 2);

        y += 6;
        if (this.DrawRow("Open Eorzea Collection", y))
            Util.OpenLink(Session.Site);
        easel.Icon(Sketch.Out, End - 8, y + (Row / 2), 16, this.Ink.Text3);
        return y + Row + 8;
    }

    private bool DrawRow(string words, float y)
    {
        var (clicked, hovered, _) = easel.Area(words, Left + 4, y, Width - 8, Row);
        if (hovered)
            easel.Box(Left + 4, y, Width - 8, Row, 5, this.Ink.Field);
        easel.Write(words, Font.Bold15, this.Ink.Text, X, y + (Row / 2));
        return clicked;
    }

    private bool DrawSwitch(string words, bool isOn, float y)
    {
        var clicked = this.DrawRow(words, y);
        easel.Switch(isOn, End - 32, y + (Row / 2));
        return clicked;
    }

    private void DrawColours(float middle)
    {
        easel.Write("Colours", Font.Bold15, this.Ink.Text, X, middle);
        var x = End - 9 - ((Palette.All.Count - 1) * 18);
        foreach (var (i, (name, sample, _)) in Palette.All.Index())
        {
            var (clicked, hovered, _) = easel.Area($"colours {name}", x - 9, middle - 10, 18, 20);
            easel.Circle(x, middle, 5, sample);
            if (i == configuration.GalleryColours || hovered)
                easel.Ring(x, middle, 8, i == configuration.GalleryColours ? this.Ink.Text : this.Ink.Text4, 1.5f);
            if (hovered)
                easel.Tooltip(name);
            if (clicked)
            {
                configuration.GalleryColours = i;
                configuration.Save();
            }

            x += 18;
        }
    }

    private bool DrawLayout(string name, float x, float y, float width, bool isOn, Action<float, float> draw)
    {
        const float Height = 74;
        var (clicked, hovered, _) = easel.Area(name, x, y, width, Height + 24);
        easel.Box(x, y, width, Height, 5, this.Ink.Page);
        draw(x + ((width - 150) / 2), y + 2);
        easel.Frame(x, y, width, Height, 5, isOn ? this.Ink.Accent : hovered ? this.Ink.Text3 : this.Ink.Edge, isOn ? 2 : 1);
        easel.Write(name, isOn ? Font.Bold14 : Font.Text14, isOn || hovered ? this.Ink.Text : this.Ink.Text3, x, y + Height + 14);
        return clicked;
    }

    // The book in its own colours, 150 by 70.
    private void DrawBook(float x, float y)
    {
        Vector4 page = DyeBox.Rgb(0xE9B995), cover = DyeBox.Rgb(0x5B2D57), card = DyeBox.Rgb(0xC48E6E), edge = DyeBox.Rgb(0x8C5A44);
        easel.Box(x + 10, y + 4, 130, 62, 9, cover);
        easel.Box(x + 16, y + 10, 118, 50, 3, page);
        Card(x + 23, y + 17, 34, 36);
        for (var i = 0; i < 6; i++)
            Card(x + 65 + (i % 3 * 20), y + 17 + (i / 3 * 19), 16, 15);

        void Card(float left, float top, float width, float height)
        {
            easel.Box(left, top, width, height, 2, card);
            easel.Frame(left, top, width, height, 2, edge, 1.5f);
        }
    }

    // Three pieces of cloth with a thread.
    private void DrawMap(float x, float y)
    {
        var map = new Cloth(easel, x, y, 150, 70);
        map.Isle(new Isle(30, 28, 22, 18), 3, Progress.On);
        map.Isle(new Isle(82, 44, 24, 18), 5, Progress.On);
        map.Isle(new Isle(128, 24, 18, 16), 8, Progress.On);
        Curve[] thread = [new(new(30, 28), new(54, 20), new(60, 50), new(82, 44)), new(new(82, 44), new(104, 38), new(110, 20), new(128, 24))];
        easel.Thread(thread, new Vector2(x, y), 9, this.Ink.Page);
        easel.Thread(thread, new Vector2(x, y), 3, this.Ink.Text);
    }
}
