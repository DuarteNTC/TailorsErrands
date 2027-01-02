using System.Numerics;
using Dalamud.Utility;
using TailorsErrands.Looks;
using TailorsErrands.Pages;

namespace TailorsErrands.Gallery;

/// <summary>Gives a look to others: as text for a friend, and line by line for Eorzea Collection.</summary>
internal sealed class ExportPage(Easel easel, ExportDesk export)
{
    private const float Left = 250, Top = 90, Side = 550;

    private Palette Ink => easel.Ink;

    public void Draw(Look look)
    {
        easel.Box(Left, Top, Side - Left, Strip.Top - Top, 0, this.Ink.Page);
        easel.Down(Side, Top, Strip.Top - Top);
        this.DrawFriend(look);
        this.DrawSite(look);
    }

    private void DrawFriend(Look look)
    {
        const float X = Left + 22;
        easel.Thing(Thing.Hanger, X + 48, Top + 72, 96, this.Ink.Page);
        easel.Write("For a friend", Font.Bold22, this.Ink.Text, X, Top + 142);
        var y = easel.Paragraph("Send them the text. They copy it and press Paste.", Font.Text15, this.Ink.Text3, X, Top + 163, Side - 22) + 14;
        if (easel.Button("Copy as text", Role.Primary, X, y, height: 34, font: Font.Bold15))
            export.CopyText(look);
        if (export.IsCopied(ExportDesk.ForFriend))
            easel.Said(new State(new Sign(Mark.Good), "Copied", Tone.Good), X, y + 42, Side - 22);
    }

    private void DrawSite(Look look)
    {
        const float X = Side + 21, End = 1220;
        const string Open = "Open Eorzea Collection";
        easel.Thing(Thing.Scroll, X + 27, Top + 46, 54, this.Ink.Window);
        easel.Write("For Eorzea Collection", Font.Bold22, this.Ink.Text, X + 66, Top + 34);
        var button = End - easel.WidthOfButton(Open, hasIcon: true);
        easel.Line("Click a line to copy it, then paste it into the form of the site.", Font.Text15, this.Ink.Text3, X + 66, Top + 60, button - 10);
        if (easel.Button(Open, Role.Normal, button, Top + 30, height: 32, icon: Sketch.Out))
            Util.OpenLink(Session.Site);
        easel.Across(X, Top + 86, End - X);
        easel.List($"export {look.Added.Ticks}", X, Top + 94, 1240 - X, Strip.Top - Top - 94, (x, y, _) =>
        {
            y += 6;
            foreach (var line in export.LinesFor(look))
                y = this.DrawLine(line, x, y, End) + 7;
            return y + 7;
        });
    }

    private float DrawLine(ExportDesk.Line line, float x, float y, float end)
    {
        const float Words = 80, Gap = 6;
        easel.Line(line.Label, Font.Text14, this.Ink.Text3, x, y + 15, x + Words - 4);

        // The dyes are at the right end, as far as the name of the piece leaves room for them.
        var widths = 0f;
        foreach (var (_, name) in line.Dyes)
            widths += Gap + WidthOf(name);
        var right = end - widths;
        this.DrawEntry(line.Key, line.Words, x + Words, y, right - x - Words, this.Ink.Text);
        foreach (var (key, name) in line.Dyes)
        {
            this.DrawEntry(key, name, right + Gap, y, WidthOf(name), this.Ink.Text2);
            right += Gap + WidthOf(name);
        }

        return y + 30;

        float WidthOf(string name) => easel.WidthOf(name, Font.Text15) + 41;
    }

    private void DrawEntry(string key, string words, float x, float y, float width, Vector4 colour)
    {
        var (clicked, hovered, _) = easel.Area(key, x, y, width, 30);
        var isCopied = export.IsCopied(key);
        easel.Box(x, y, width, 30, 4, hovered ? this.Ink.Field : this.Ink.Pane);
        easel.Write(easel.Fit(words, Font.Text15, width - 41), Font.Text15, isCopied ? this.Ink.Good : colour, x + 10, y + 15);
        if (isCopied)
            easel.Icon(Sketch.Check, x + width - 17, y + 15, 15, this.Ink.Good, 2.6f);
        if (hovered)
            easel.Tooltip(isCopied ? $"{words}\nCopied" : $"{words}\nClick to copy");
        if (clicked)
            export.Copy(key, words);
    }
}
