using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Utility;
using TailorsErrands.Looks;
using TailorsErrands.Pages;

namespace TailorsErrands.Windows;

/// <summary>Gives a look to others. Takes the place of the pieces next to the card.</summary>
public sealed class ExportView(Stage stage, ExportDesk export)
{
    private const float Left = 578, Right = 1040;

    /// <summary>The line above the page.</summary>
    public void DrawHeading(float x, float middle)
    {
        if (stage.Button("‹ Look", true, ref x, middle))
            export.Close();
        stage.Write("Export this look", Style.Title, Ink.Dark, x + 10, middle + 7);
    }

    public void Draw(Look look)
    {
        var x = Left;
        stage.Write("For a friend", Style.Title, Ink.Dark, Left + 4, 338);
        stage.Write("Send them the text. They copy it and press Paste.", Style.Detail, Ink.Soft, Left + 4, 362);
        if (stage.Button("Copy as text", true, ref x, 392))
            export.CopyText(look);
        if (export.IsCopied(ExportDesk.ForFriend))
        {
            stage.Part("mark-good-small", x + 4, 380);
            stage.Write("Copied", Style.Detail, Ink.Good, x + 36, 398);
        }

        stage.Wide("line", Left + 2, 421, Right - Left - 8, 30);
        stage.Write("For Eorzea Collection", Style.Title, Ink.Dark, Left + 4, 458);
        stage.Write("Click a line to copy it, then paste it into the form of the site.", Style.Detail, Ink.Soft, Left + 4, 482);
        x = Left;
        if (stage.Button("Open Eorzea Collection", false, ref x, 512))
            Util.OpenLink(Session.Site);

        ImGui.SetCursorScreenPos(stage.At(Left, 544));
        using var list = ImRaii.Child($"export {look.Added.Ticks}", new Vector2(Right - Left, 366) * stage.Scale);
        if (!list)
            return;
        var start = stage.From(ImGui.GetCursorScreenPos());
        var end = start.X + Right - Left - (ImGui.GetScrollMaxY() > 0 ? 18 : 6);
        var y = start.Y;
        foreach (var line in export.LinesFor(look))
            Line(line.Label, line.Key, line.Words, line.Dyes);
        ImGui.SetCursorScreenPos(stage.At(start.X, start.Y));
        ImGui.Dummy(new Vector2(1, (y - start.Y) * stage.Scale));

        void Line(string label, string key, string words, IReadOnlyList<(string Key, string Name)> dyes)
        {
            const float Words = 96, Height = 30;
            stage.Write(label, Style.Detail, Ink.Soft, start.X + 6, y + 20);
            Entry(key, words, start.X + Words, end - start.X - Words, Ink.Dark);
            y += Height;
            if (dyes.Count > 0)
            {
                var at = start.X + Words;
                foreach (var (dye, name) in dyes)
                    at += Entry(dye, name, at, MathF.Min(stage.WidthOf(name, Style.Detail) + 42, end - at), Ink.Soft) + 4;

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
                export.Copy(key, words);
            var done = export.IsCopied(key);
            stage.Write(stage.Fit(words, Style.Detail, width - 38), Style.Detail, done ? Ink.Good : colour, from + 8, y + 20);
            if (done)
                stage.Part("mark-good-small", from + width - 27, y + 1.5f);
            if (hovered)
                stage.Tooltip(done ? $"{words}\nCopied" : $"{words}\nClick to copy");
            return width;
        }
    }
}
