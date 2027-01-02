using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using TailorsErrands.Owned;
using TailorsErrands.Pages;

namespace TailorsErrands.Gallery;

/// <summary>Where the player's things are. What was read is sewn to the character, the rest only tacked on.</summary>
internal sealed class StoresPage(Easel easel, Session session)
{
    private const float Top = 44, Side = 700, Bottom = Strip.Top;

    private Palette Ink => easel.Ink;

    public void Draw()
    {
        easel.Box(0, Top, Side, Bottom - Top, 0, this.Ink.Page);
        easel.Down(Side, Top, Bottom - Top);
        this.DrawMap();
        this.DrawList();
    }

    private void DrawMap()
    {
        var map = new Cloth(easel, 0, Top + 6, Side, Bottom - Top);
        var stores = session.Stores.ToList();
        map.Isle(new Isle(350, 320, 92, 80), 21, Progress.On);

        // Everything has its place. All retainers share theirs, because there can be many.
        Draw([.. stores.Where(store => store.Storage == null)], new Isle(140, 150, 112, 96), 12, Thing.Satchel, 0.95f, new Curve(new(214, 206), new(250, 236), new(262, 262), new(286, 284)), 258, "Inventory and armoury");
        Draw([.. stores.Where(store => store.Storage == Storage.GlamourDresser)], new Isle(560, 140, 112, 94), 14, Thing.Wardrobe, 0.9f, new Curve(new(486, 196), new(450, 220), new(430, 250), new(410, 276)), 246);
        Draw([.. stores.Where(store => store.Storage == Storage.Armoire)], new Isle(590, 420, 100, 88), 18, Thing.Chest, 0.9f, new Curve(new(512, 398), new(470, 388), new(450, 370), new(426, 350)), 520);
        Draw([.. stores.Where(store => store.Storage == Storage.Saddlebag)], new Isle(345, 520, 100, 70), 23, Thing.Satchel, 0.75f, new Curve(new(345, 446), new(343, 430), new(351, 418), new(350, 400)), 596);
        Draw([.. stores.Where(store => store.Storage == Storage.Retainer)], new Isle(106, 430, 92, 86), 25, Thing.Bell, 0.9f, new Curve(new(176, 400), new(220, 388), new(246, 372), new(274, 350)), 526);
        map.Put(Thing.Form, 350, 316, 0.95f);

        void Draw(List<Store> here, Isle isle, int seed, Thing thing, float size, Curve thread, float words, string? title = null)
        {
            if (here.Count == 0)
                return;
            var current = here.Count(store => store.Freshness == Freshness.Current);
            var state = current == here.Count ? Progress.On : here.TrueForAll(store => store.Freshness == Freshness.Never) ? Progress.Never : Progress.Off;
            map.Isle(isle, seed, state);
            map.Put(thing, isle, state, size, new Vector2(0, -5));
            if (state != Progress.Never)
                map.Thread(thread, state == Progress.On);
            map.Knot(thread.A, state == Progress.Never ? "!" : "?", state == Progress.On ? Progress.Done : Progress.Off);
            map.Label(isle.X, words, title ?? (here.Count == 1 ? here[0].Title : $"{here.Count} retainers"), here.Count > 1 ? $"{current} of {here.Count} up to date" : InShort(here[0]), 200);
        }

        // Without what to do about it, which the list next to it says.
        static string InShort(Store store) => store.Freshness == Freshness.Current ? store.Words.Replace("Up to date, ", string.Empty) : store.Words.Split(". ")[0];
    }

    private void DrawList()
    {
        const float X = Side + 19, End = 1222, Buttons = Bottom - 48;
        easel.Write("Where your things are", Font.Bold20, this.Ink.Text, X, 75);
        var y = easel.Paragraph("A piece only counts once its place was read. Open what is still grey, and it joins the thread.", Font.Text14, this.Ink.Text3, X, 99, End - 20) + 10;
        easel.List("stores", X, y, 1240 - X, Buttons - 10 - y, (x, top, _) =>
        {
            foreach (var store in session.Stores)
            {
                var (at, bottom) = (top, top);
                easel.Behind(
                    () =>
                    {
                        easel.Sign(new Sign(store.Freshness switch { Freshness.Current => Mark.Good, Freshness.Earlier => Mark.Old, _ => Mark.Missing }), x + 25, at + 24, 24);
                        easel.Line(store.Title, Font.Bold16, this.Ink.Text, x + 48, at + 21, End - 12);
                        bottom = easel.Paragraph(store.Words, Font.Text14, store.Freshness == Freshness.Current ? this.Ink.Good : this.Ink.Text3, x + 48, at + 32, End - 12) + 12;
                        return 0;
                    },
                    _ => easel.Card(x, at, End - x, bottom - at, rounding: 5));
                top = bottom + 8;
            }

            return top;
        });
        if (easel.Button("Sync", Role.Primary, X, Buttons, height: 34, font: Font.Bold15, icon: Sketch.Sync, id: "sync all"))
            session.Sync();
        easel.Line("Opens your saddlebag for a moment if it was not read since you logged in.", Font.Text13, this.Ink.Text3, X + easel.WidthOfButton("Sync", Font.Bold15, true) + 12, Buttons + 17, End);
    }
}
