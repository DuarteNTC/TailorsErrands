using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using TailorsErrands.Looks;
using TailorsErrands.Pages;
using TailorsErrands.Plates;

namespace TailorsErrands.Gallery;

/// <summary>Puts a look on one of the player's glamour plates: three steps on a map, then the 20 plates, then what became of it.</summary>
internal sealed class PlatePage(Easel easel, Session session)
{
    private const float Left = 250, Top = 90, Bottom = Strip.Top, Middle = (Left + 1240) / 2;

    private readonly PlateDesk plates = session.Plates;
    private readonly float[] heights = new float[3]; // of the three cards, from the frame before

    private float resultHeight; // from the frame before, too

    private Palette Ink => easel.Ink;

    public void Draw(Look look)
    {
        this.plates.Read(look);
        easel.Box(Left, Top, 1240 - Left, Bottom - Top, 0, this.Ink.Page);
        if (this.plates.Failed)
        {
            easel.Thing(Thing.Plate, Middle, 330, 92, this.Ink.Page);
            easel.Centred("Could not read your glamour plates", Font.Bold20, this.Ink.Text, Middle, 412);
            easel.Centred("The game may have been updated.", Font.Text15, this.Ink.Text3, Middle, 438);
        }
        else if (this.plates.Step != PlateStep.Idle)
        {
            this.DrawResult(look);
        }
        else if (this.plates.Game == PlateWindowState.Plates)
        {
            this.DrawPlates(look);
        }
        else
        {
            this.DrawPreparations(look);
        }
    }

    // ---- Before the plates are open

    private void DrawPreparations(Look look)
    {
        var (ready, toStore, missing) = this.plates.Sort(look);
        var now = toStore.Count > 0 ? 0 : 1;
        this.DrawSteps(now);

        const float Wide = (1240 - Left - 32 - 24) / 3, Y = Top + 208;
        var most = Bottom - 14 - Y;
        var high = MathF.Min(most, this.heights.Max());
        Card(0, now == 0, toStore.Count > 0 ? "Put these in your glamour dresser first" : missing.Count == 0 ? "Every piece is ready" : $"{ready.Count} of {ready.Count + missing.Count} pieces are ready",
            toStore.Count > 0 ? string.Empty : missing.Count == 0 ? "In your glamour dresser or armoire." : string.Empty, (x, y, end) =>
            {
                foreach (var (i, piece) in toStore.Index())
                    y = this.DrawPiece(piece, x, y + (i == 0 ? 2 : 0), end);
                if (missing.Count > 0)
                    return easel.Paragraph($"Missing: {this.plates.NamesOf(missing)}.", Font.Text14, this.Ink.Bad, x, y + 2, end);
                if (toStore.Count > 0)
                    return y;
                easel.Sign(new Sign(Mark.Good), x + 9, y + 11, 18);
                easel.Write(ready.Count == 1 ? "1 piece" : $"{ready.Count} of {ready.Count} pieces", Font.Text14, this.Ink.Good, x + 24, y + 11);
                return y + 22;
            });
        var (title, detail) = this.plates.Game switch
        {
            PlateWindowState.Closed => ("Open your glamour dresser", $"There is one in every inn room.{(toStore.Count == 0 ? " Your plates open by themselves." : string.Empty)}"),
            PlateWindowState.PlatesInTheWay => ("Close your glamour plates", "They open again next to the glamour dresser."),
            PlateWindowState.Dresser => ("Your glamour dresser is open", toStore.Count == 0 && ready.Count > 0 ? "Your plates are one click away." : string.Empty),
            _ => ("One moment...", "The game is still opening the window."),
        };
        Card(1, now == 1, title, detail, (x, y, _) =>
        {
            if (this.plates.Game != PlateWindowState.Dresser || ready.Count == 0)
                return y;
            if (easel.Button(toStore.Count == 0 ? "Show my plates" : "Go on without them", toStore.Count == 0 ? Role.Primary : Role.Normal, x, y + 6, height: 32, id: "show plates"))
                this.plates.ShowPlates();
            return y + 38;
        });
        Card(2, false, "Choose one of your 20 plates", "The game asks you before it saves.", (_, y, _) => y);

        void Card(int number, bool isNow, string title, string detail, Func<float, float, float, float> draw)
        {
            var x = Left + 16 + (number * (Wide + 12));
            easel.Card(x, Y, Wide, high, isNow ? this.Ink.Accent : null);
            easel.List($"step {number}", x + 1, Y + 1, Wide - 2, high - 2, (left, top, end) =>
            {
                var y = easel.Paragraph(title, Font.Bold16, this.Ink.Text, left + 13, top + 12, end) + 4;
                if (detail.Length > 0)
                    y = easel.Paragraph(detail, Font.Text14, this.Ink.Text3, left + 13, y, end) + 4;
                y = draw(left + 13, y, end) + 12;
                this.heights[number] = y - top + 2;
                return y;
            });
        }
    }

    private void DrawSteps(int now)
    {
        Isle[] isles = [new(170, 96, 92, 76), new(480, 96, 92, 76), new(790, 96, 92, 76)];
        Thing[] things = [Thing.Hanger, Thing.Wardrobe, Thing.Plate];
        var map = new Cloth(easel, Left + 15, Top + 4, 960, 200);
        foreach (var (i, isle) in isles.Index())
            map.Isle(isle, 91 + (i * 2), i <= now ? Progress.On : Progress.Off);
        map.Thread(new Curve(new(236, 110), new(300, 60), new(350, 60), new(416, 104)), now > 0);
        map.Thread(new Curve(new(546, 110), new(610, 150), new(660, 150), new(724, 112)), now > 1);
        foreach (var (i, isle) in isles.Index())
        {
            map.Put(things[i], isle, i <= now ? Progress.On : Progress.Off, 0.78f, new Vector2(0, -2));
            map.Knot(new Vector2(236 + (i * 310), 110), $"{i + 1}", i < now ? Progress.Done : i == now ? Progress.Now : Progress.Off);
        }
    }

    private float DrawPiece(LookPiece piece, float x, float y, float end)
    {
        const float Side = 38;
        var (name, icon) = session.Pieces.Shown(piece);
        var (where, armoireTakesIt) = this.plates.WhereIs(piece);
        easel.Item(icon, x, y, Side);
        easel.Line(name, Font.Bold15, this.Ink.Text, x + Side + 10, y + 10, end);
        easel.Line(armoireTakesIt ? $"{where}. The armoire takes it too." : where, Font.Text13, this.Ink.Text3, x + Side + 10, y + 29, end);
        return y + Side + 6;
    }

    // ---- The plates

    private void DrawPlates(Look look)
    {
        const int Columns = 5;
        const float First = Left + 14, Width = 119.2f, Height = 128, Gap = 9, Side = 910;
        easel.Write("Which plate should it go on?", Font.Bold16, this.Ink.Text, Left + 16, Top + 22);
        var used = Enumerable.Range(0, this.plates.Plates.Count).Count(this.plates.InUse);
        easel.AtRight($"{used} in use, {this.plates.Plates.Count - used} empty", Font.Text14, this.Ink.Text4, Side - 14, Top + 22);
        for (var i = 0; i < this.plates.Plates.Count; i++)
            this.DrawPlate(i, First + (i % Columns * (Width + Gap)), Top + 45 + (i / Columns * (Height + Gap)), Width, Height);

        easel.Box(Side, Top, 1240 - Side, Bottom - Top, 0, this.Ink.Window);
        easel.Down(Side, Top, Bottom - Top);
        if (this.plates.Plan is not { } plan)
            return;
        const float X = Side + 17, End = 1224;
        var (number, isDone, inUse) = (this.plates.Chosen + 1, this.plates.Chosen != null && plan.IsDone, this.plates.Chosen is { } at && this.plates.InUse(at));
        easel.Thing(Thing.Plate, X + 35, Top + 49, 70, this.Ink.Window);
        easel.Write(number == null ? "Choose a plate" : $"Plate {number}", Font.Bold22, this.Ink.Text, X + 82, Top + 42);
        easel.Line(number == null ? "Any of the 20, also one in use." : isDone ? "This look is already on it." : inUse ? "In use. This look replaces it." : "It is empty.", Font.Text15, this.Ink.Text2, X + 82, Top + 66, End);
        easel.Across(X, Top + 98, End - X);
        easel.List("remarks", X, Top + 108, 1240 - X, Bottom - 92 - Top - 108, (x, y, end) =>
        {
            foreach (var (words, tone) in this.plates.RemarksOn(look, plan))
                y = easel.Paragraph(words, Font.Text15, this.Ink.Of(tone), x, y, end) + 10;
            return y;
        });
        if (number == null)
            return;
        easel.Write("The game asks before it saves.", Font.Text14, this.Ink.Text3, X, Bottom - 74);
        if (easel.Button(inUse && !isDone ? $"Replace plate {number}" : $"Craft plate {number}", Role.Primary, X, Bottom - 52, End - X, 36, Font.Bold15, works: !isDone && plan.Pieces.Count > 0, id: "craft plate"))
            this.plates.Craft(look);
    }

    private void DrawPlate(int plate, float x, float y, float width, float height)
    {
        const float Side = 64;
        var (isChosen, inUse, face) = (this.plates.Chosen == plate, this.plates.InUse(plate), this.plates.FaceOf(plate));
        var (clicked, hovered, _) = easel.Area($"plate {plate + 1}", x, y, width, height);
        if (isChosen || inUse || hovered)
            easel.Box(x, y, width, height, 6, isChosen || hovered ? this.Ink.Field : this.Ink.Pane);
        if (isChosen)
            easel.Frame(x - 1, y - 1, width + 2, height + 2, 7, this.Ink.Accent, 2);
        else if (inUse)
            easel.Frame(x, y, width, height, 6, hovered ? this.Ink.Text4 : this.Ink.Line);
        else
            easel.Dashed(x, y, width, height, 6, hovered ? this.Ink.Text4 : this.Ink.Edge);
        easel.Write($"{plate + 1}", Font.Bold14, isChosen ? this.Ink.Accent : this.Ink.Text2, x + 10, y + 17);
        if (face != 0)
            easel.Item(session.Pieces.Shown(PieceKind.Gear, face).Icon, x + ((width - Side) / 2), y + 32, Side);
        else if (isChosen)
            easel.Thing(Thing.Hanger, x + (width / 2), y + 62, 64, this.Ink.Field);
        else
            easel.Thing(Thing.Hanger, x + (width / 2), y + 61, 0.34f, this.Ink.Lit, this.Ink.Lit, hovered ? this.Ink.Field : this.Ink.Page, 0);
        if (this.plates.HasLook(plate))
            easel.Sign(new Sign(Mark.Good), x + width - 17, y + 17, 20);
        if (hovered)
            easel.Tooltip(this.plates.DescriptionOf(plate));
        if (clicked)
            this.plates.Choose(plate);
    }

    // ---- What became of it

    private void DrawResult(Look look)
    {
        var (number, isBusy, isSaved) = (this.plates.Number, this.plates.IsBusy, this.plates.Step == PlateStep.Saved);
        var map = new Cloth(easel, Middle - 280, Top + 10, 560, 330);
        var isle = new Isle(280, 165, 150, 128);
        var state = isBusy || isSaved ? Progress.On : Progress.Off;
        map.Isle(isle, 111, state);
        map.Put(Thing.Plate, isle, state, 1.7f, new Vector2(0, -5));
        if (isBusy)
        {
            map.Thread(new Curve(new(40, 250), new(110, 290), new(150, 250), new(190, 220)), true);
            map.Put(Thing.Needle, 214, 202, 1.1f, turn: 142);
        }
        else
        {
            map.Knot(new Vector2(366, 246), string.Empty, isSaved ? Progress.Done : Progress.Bad);
        }

        var title = isBusy ? $"Working on plate {number}..." : isSaved ? $"Plate {number} is saved" : $"Plate {number} is not saved";
        var y = Top + 364f;
        var width = easel.WidthOf(title, Font.Bold24);
        if (isBusy)
            easel.Spinner(Middle - (width / 2) - 6, y, 24);
        easel.Centred(title, Font.Bold24, this.Ink.Text, isBusy ? Middle + 18 : Middle, y);
        y += 24;
        const float Room = 300; // at each side of the middle
        if (isBusy)
        {
            easel.Centred("The game asks you before it saves.", Font.Text16, this.Ink.Text3, Middle, y + 10);
            return;
        }

        const float Lowest = Bottom - 50;
        var room = Lowest - 12 - y;
        easel.List("result", Middle - Room, y, 2 * Room, this.resultHeight > 0 ? MathF.Min(room, this.resultHeight + 2) : room, (x, top, end) => // not higher, because it would take the clicks on the buttons
        {
            var first = top;
            top = DrawWords(x + 14, top, end);
            this.resultHeight = top - first;
            return top;
        });
        var buttons = MathF.Min(Lowest, y + this.resultHeight + 14);
        this.DrawAnswers(look, isSaved, buttons);

        float DrawWords(float x, float top, float end)
        {
            if (!isSaved)
            {
                // Each sentence has its own line when they do not fit on one.
                var fits = easel.WidthOf(this.plates.Problem, Font.Text16) <= end - x;
                foreach (var sentence in fits ? [this.plates.Problem] : this.plates.Problem.Replace(". ", ".\n", StringComparison.Ordinal).Split('\n'))
                    top = easel.Paragraph(sentence, Font.Text16, this.Ink.Text3, x, top, end, true);
                return top;
            }

            foreach (var (words, tone) in this.plates.Made is { } made ? this.plates.RemarksOn(look, made) : [])
                top = easel.Paragraph(words, Font.Text15, this.Ink.Of(tone), x, top, end, true) + 4;
            return top;
        }
    }

    private void DrawAnswers(Look look, bool isSaved, float y)
    {
        if (isSaved)
        {
            if (easel.Button("Done", Role.Primary, Middle - 75, y, 150, 36, Font.Bold15))
                this.plates.Close();
        }
        else if (this.plates.Game != PlateWindowState.Plates)
        {
            if (easel.Button("OK", Role.Primary, Middle - 75, y, 150, 36, Font.Bold15))
                this.plates.Reset();
        }
        else
        {
            const string Again = "Try again", Choose = "Choose a plate";
            var (first, second) = (easel.WidthOfButton(Choose, Font.Bold15), easel.WidthOfButton(Again, Font.Bold15));
            var x = Middle - ((first + 8 + second) / 2);
            if (easel.Button(Choose, Role.Normal, x, y, first, 36, Font.Bold15))
                this.plates.Reset();
            if (easel.Button(Again, Role.Primary, x + first + 8, y, second, 36, Font.Bold15))
                this.plates.TryAgain(look);
        }
    }
}
