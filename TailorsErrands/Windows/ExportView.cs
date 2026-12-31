using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Utility;
using TailorsErrands.Looks;

namespace TailorsErrands.Windows;

/// <summary>Gives a look to others: as text for a friend, and line by line for Eorzea Collection, which has no way for a program to hand something in.</summary>
/// <param name="dyeName">The English name of a row in the Stain sheet.</param>
public sealed class ExportView(Stage stage, Func<uint, string> dyeName)
{
    private const float Left = 578, Right = 1040;

    // The order and the words of the site.
    private static readonly (Spot Spot, string Name)[] Places =
    [
        (Spot.Head, "Head"), (Spot.Body, "Body"), (Spot.Hands, "Hands"), (Spot.Legs, "Legs"), (Spot.Feet, "Feet"), (Spot.MainHand, "Weapon"), (Spot.OffHand, "Offhand"),
        (Spot.Ears, "Earrings"), (Spot.Neck, "Necklace"), (Spot.Wrists, "Bracelets"), (Spot.LeftRing, "Left ring"), (Spot.RightRing, "Right ring"),
        (Spot.FashionAccessory, "Fashion"), (Spot.Facewear, "Facewear"),
    ];

    private readonly HashSet<string> copied = []; // what the player took already, to keep track while filling the form
    private Look? open;

    public bool IsOpen(Look look) => this.open == look;

    public void Open(Look look)
    {
        this.open = look;
        this.copied.Clear();
    }

    /// <summary>The line above the page.</summary>
    public void DrawHeading(float x, float middle)
    {
        if (stage.Button("‹ Look", true, ref x, middle))
            this.open = null;
        stage.Write("Export this look", Style.Title, Ink.Dark, x + 10, middle + 7);
    }

    public void Draw(Look look)
    {
        const string Text = "text";
        var x = Left;
        stage.Write("For a friend", Style.Title, Ink.Dark, Left + 4, 338);
        stage.Write("Send them the text. They copy it and press Paste.", Style.Detail, Ink.Soft, Left + 4, 362);
        if (stage.Button("Copy as text", true, ref x, 392))
            Copy(Text, LookText.Write(LookView.TitleOf(look), look.Own ? string.Empty : look.Author, look.Kept(), dyeName));
        if (this.copied.Contains(Text))
        {
            stage.Part("mark-good-small", x + 4, 380);
            stage.Write("Copied", Style.Detail, Ink.Good, x + 36, 398);
        }

        stage.Wide("line", Left + 2, 421, Right - Left - 8, 30);
        stage.Write("For Eorzea Collection", Style.Title, Ink.Dark, Left + 4, 458);
        stage.Write("Click a line to copy it, then paste it into the form of the site.", Style.Detail, Ink.Soft, Left + 4, 482);
        x = Left;
        if (stage.Button("Open Eorzea Collection", false, ref x, 512))
            Util.OpenLink(MainWindow.Site);

        ImGui.SetCursorScreenPos(stage.At(Left, 544));
        using var list = ImRaii.Child($"export {look.Added.Ticks}", new Vector2(Right - Left, 366) * stage.Scale);
        if (!list)
            return;
        var start = stage.From(ImGui.GetCursorScreenPos());
        var end = start.X + Right - Left - (ImGui.GetScrollMaxY() > 0 ? 18 : 6);
        var y = start.Y;
        Line("Name", "title", LookView.TitleOf(look), []);
        if (look.Own && look.Author.Length > 0)
            Line("Inspired by", "author", look.Author, []);
        var pieces = Spots.Of(look.Kept()).ToList();
        foreach (var (spot, name) in Places)
        {
            foreach (var (piece, _) in pieces.Where(piece => piece.Spot == spot))
                Line(name, name, piece.Name, piece.Dyes.Any(dye => dye != 0) ? piece.Dyes : []);
        }

        foreach (var (piece, i) in pieces.Where(piece => piece.Spot == null).Select((piece, i) => (piece.Piece, i)))
            Line("Other", $"other {i}", piece.Name, []);
        ImGui.SetCursorScreenPos(stage.At(start.X, start.Y));
        ImGui.Dummy(new Vector2(1, (y - start.Y) * stage.Scale));

        void Line(string label, string key, string words, IReadOnlyList<uint> dyes)
        {
            const float Words = 96, Height = 30;
            stage.Write(label, Style.Detail, Ink.Soft, start.X + 6, y + 20);
            Entry(key, words, start.X + Words, end - start.X - Words, Ink.Dark);
            y += Height;
            if (dyes.Count > 0)
            {
                var at = start.X + Words;
                foreach (var (dye, channel) in dyes.Select((dye, channel) => (dye, channel)))
                {
                    var name = dye == 0 ? "Undyed" : dyeName(dye);
                    at += Entry($"{key} {channel}", name, at, MathF.Min(stage.WidthOf(name, Style.Detail) + 42, end - at), Ink.Soft) + 4;
                }

                y += Height;
            }

            y += 4;
        }

        float Entry(string key, string words, float from, float width, Vector4 colour)
        {
            var (clicked, hovered, _) = stage.Area(key, from, y, width, 28);
            if (hovered)
                stage.Glow(new Vector2(from, y), new Vector2(from + width, y + 28), 7);
            if (clicked)
                Copy(key, words);
            var done = this.copied.Contains(key);
            stage.Write(stage.Fit(words, Style.Detail, width - 38), Style.Detail, done ? Ink.Good : colour, from + 8, y + 20);
            if (done)
                stage.Part("mark-good-small", from + width - 27, y + 1.5f);
            if (hovered)
                stage.Tooltip(done ? $"{words}\nCopied" : $"{words}\nClick to copy");
            return width;
        }

        void Copy(string key, string words)
        {
            ImGui.SetClipboardText(words);
            this.copied.Add(key);
        }
    }
}
