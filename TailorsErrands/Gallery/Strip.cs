using System;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using TailorsErrands.Looks;
using TailorsErrands.Pages;

namespace TailorsErrands.Gallery;

/// <summary>The faces of all looks at the bottom of a page, to get from one to another.</summary>
internal sealed class Strip(Easel easel, Session session, Portraits portraits)
{
    public const float Top = 696;

    private const float Left = 14, Side = 46, Step = Side + 9;

    private int first; // the one at the left end
    private Look? open;

    private Palette Ink => easel.Ink;

    public void Draw()
    {
        const string ShowAll = "Show all";
        easel.Box(0, Top, 1240, 760 - Top, 6, this.Ink.Bar, ImDrawFlags.RoundCornersBottom);
        easel.Across(0, Top, 1240);
        var looks = session.Looks;
        var right = 1226 - easel.WidthOfButton(ShowAll);
        if (easel.Button(ShowAll, Role.Normal, right, Top + 18))
            session.GoHome();
        right = easel.AtRight(looks.Count == 1 ? "1 look" : $"{looks.Count} looks", Font.Text14, this.Ink.Text3, right - 9, Top + 32) - 12;

        // The last place is for a new one. The wheel shows the others if there are too many.
        var room = Math.Max(1, (int)((right - Left + 9) / Step) - 1);
        if (easel.Points(0, Top, right, 64) && ImGui.GetIO().MouseWheel is not 0 and var wheel)
            this.first -= MathF.Sign(wheel);
        if (session.Open != this.open)
        {
            this.open = session.Open;
            if (this.open != null && looks.IndexOf(this.open) is >= 0 and var at)
                this.first = Math.Clamp(this.first, at - room + 1, at);
        }

        this.first = Math.Clamp(this.first, 0, Math.Max(0, looks.Count - room));
        var x = Left;
        for (var i = this.first; i < looks.Count && i < this.first + room; i++)
        {
            using var id = ImRaii.PushId(i);
            this.DrawFace(looks[i], x);
            x += Step;
        }

        var (clicked, hovered, _) = easel.Area("new look", x, Top + 9, Side, Side);
        easel.Dashed(x, Top + 9, Side, Side, 4, hovered ? this.Ink.Accent : this.Ink.Edge);
        easel.Icon(Sketch.Scissors, x + (Side / 2), Top + 9 + (Side / 2), 18, hovered ? this.Ink.Text : this.Ink.Text3);
        if (hovered)
            easel.Tooltip("Make a look of your own");
        if (!clicked)
            return;
        session.Atelier.Begin();
        session.GoToAtelier();
    }

    private void DrawFace(Look look, float x)
    {
        const float Y = Top + 9;
        var isOpen = look == session.Open && !session.ShowStores;
        var (clicked, hovered, _) = easel.Area("face", x, Y, Side, Side);
        var strength = isOpen || hovered ? 1 : 0.78f;
        if (portraits.Find(look, easel.Scale) is { } portrait)
            easel.Picture(portrait.Face, x, Y, Side, Side, 4, strength);
        else
            easel.Item(IconOf(look), x, Y, Side);
        var (all, have, _) = session.Pieces.Count(look);
        if (session.Pieces.Belongings != null && all > 0)
        {
            easel.Box(x, Y + Side - 4, Side, 4, 4, this.Ink.Page with { W = 0.55f }, ImDrawFlags.RoundCornersBottom);
            if (have > 0)
                easel.Box(x, Y + Side - 4, Side * have / all, 4, 4, this.Ink.Accent with { W = strength }, have == all ? ImDrawFlags.RoundCornersBottom : ImDrawFlags.RoundCornersBottomLeft);
        }

        if (isOpen)
            easel.Frame(x - 2, Y - 2, Side + 4, Side + 4, 5, this.Ink.Accent, 2);
        else if (hovered)
            easel.Frame(x - 1, Y - 1, Side + 2, Side + 2, 5, this.Ink.Text3, 1);
        if (hovered)
            easel.Tooltip(session.Words.About(look));
        if (!clicked)
            return;
        session.Open = look;
        session.ShowStores = session.InAtelier = false;
    }

    // The body says the most about an outfit.
    private uint IconOf(Look look)
    {
        LookPiece? shown = null;
        foreach (var piece in look.Kept())
        {
            if (shown == null || piece.Slot == Slot.Body)
                shown = piece;
        }

        return shown == null ? 0 : session.Pieces.Shown(shown).Icon;
    }
}
