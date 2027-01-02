using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using TailorsErrands.Errands;
using TailorsErrands.Looks;
using TailorsErrands.Pages;
using TailorsErrands.Ways;

namespace TailorsErrands.Gallery;

/// <summary>The errands for a look: as a route of thread between pieces of cloth, and next to it as a list.</summary>
internal sealed class RoutePage(Easel easel, Session session, WayBook book, Guidepost guidepost, RunPage runs)
{
    private const float Left = 250, Top = 90, Width = 560, Bottom = 696, Lists = 824;
    private const int OnePage = 6;

    // Where the cloth lies, for one piece and for more. The thread goes around clockwise.
    private static readonly Isle[][] Places =
    [
        [new(280, 250, 160, 136)],
        [new(150, 170, 112, 94), new(408, 350, 112, 94)],
        [new(140, 130, 106, 90), new(424, 210, 106, 90), new(200, 410, 106, 90)],
        [new(140, 130, 104, 88), new(420, 140, 104, 88), new(418, 396, 104, 88), new(140, 386, 104, 88)],
        [new(122, 112, 100, 84), new(416, 104, 104, 84), new(462, 372, 82, 74), new(280, 396, 78, 74), new(98, 372, 82, 74)],
        [new(140, 80, 100, 58), new(420, 84, 100, 58), new(420, 262, 100, 58), new(420, 442, 100, 58), new(140, 438, 100, 58), new(140, 258, 100, 58)],
    ];

    private readonly ErrandPlan plan = session.Plan;
    private readonly PieceFacts pieces = session.Pieces;

    private (Look? Look, int Page) opened;
    private Errand? pointed; // under the mouse, on the map or in the list
    private Errand? pointedNext;
    private Errand? scrollTo;

    // What the player clicked in this frame.
    private (LookPiece Piece, uint Item)? asked;
    private Gain? taken;

    /// <summary>A piece of cloth on the map.</summary>
    private sealed class Spot(string key, string title, string about, Thing thing, bool isNever)
    {
        public string Key => key;

        public string Title => title;

        public string About { get; set; } = about;

        public Thing Thing => thing;

        /// <summary>Nothing of it can be done at any time soon.</summary>
        public bool IsNever => isNever;

        public List<Errand> Errands { get; } = [];
    }

    private Palette Ink => easel.Ink;

    /// <summary>Where the pieces of cloth lie on a map.</summary>
    public static IReadOnlyList<Isle> PlacesFor(int many) => Places[Math.Clamp(many, 1, Places.Length) - 1];

    /// <param name="craft">Draws the button for a glamour plate in the middle of a place.</param>
    public void Draw(Look look, Action<float, float> craft)
    {
        this.plan.Plan(look);
        if (this.opened.Look != look)
            this.opened = (look, 0);
        (this.asked, this.taken, this.pointedNext) = (null, null, null);
        easel.Box(Left, Top, Width, Bottom - Top, 0, this.Ink.Page);
        if (this.plan.Trouble is { Length: > 0 } trouble)
        {
            this.DrawTrouble(trouble);
            return;
        }

        if (this.plan.Errands.Count == 0)
        {
            this.DrawDone(craft);
            return;
        }

        var shop = this.plan.Errands.Where(errand => errand.Turn == Turn.Now).ToList() is [{ Way.IsMarket: true } only] && only.Gains.Any(gain => gain.World != 0) ? only : null;
        if (shop != null)
            runs.DrawWorlds(new Cloth(easel, Left, Top + 26, Width, 540), shop, pieces);
        else
            this.DrawMap();
        this.DrawMoney();
        easel.Down(Left + Width, Top, Bottom - Top);
        easel.List($"errands {look.Added.Ticks}", Lists, Top, 1240 - Lists, Bottom - Top, this.DrawList);
        this.pointed = this.pointedNext;

        if (this.asked is { } about)
            session.Trail.Open(look, about.Piece, about.Item);
        if (this.taken is not { } gain)
            return;
        this.plan.Use(gain);
        session.Configuration.Save();
    }

    // ---- The map

    private void DrawTrouble(string trouble)
    {
        easel.Box(Left + Width, Top, 1240 - Left - Width, Bottom - Top, 0, this.Ink.Page);
        const float Middle = (Left + 1240) / 2;
        if (!book.Failed && book.Finder == null)
            easel.Spinner(Middle, 350, 44);
        else
            easel.Thing(pieces.Belongings == null ? Thing.House : Thing.Scroll, Middle, 340, 92, this.Ink.Page);
        easel.Paragraph(trouble, Font.Text16, this.Ink.Text2, Middle - 210, 404, Middle + 210, true);
    }

    private void DrawDone(Action<float, float> craft)
    {
        const float Middle = (Left + 1240) / 2;
        easel.Box(Left + Width, Top, 1240 - Left - Width, Bottom - Top, 0, this.Ink.Page);
        var map = new Cloth(easel, Middle - 280, Top + 8, 560, 420);
        map.Isle(new Isle(280, 205, 210, 165), 41, Progress.On);
        Vector2[] knots = [new(130, 250), new(300, 90), new(440, 230), new(250, 320)];
        map.Thread(new Curve(knots[0], new(110, 110), new(230, 60), knots[1]), true);
        map.Thread(new Curve(knots[1], new(380, 50), new(480, 130), knots[2]), true);
        map.Thread(new Curve(knots[2], new(410, 330), new(300, 340), knots[3]), true);
        map.Thread(new Curve(knots[3], new(200, 340), new(140, 320), knots[0]), true);
        map.Put(Thing.Raccoon, 290, 206, 1.5f, this.Ink.Page, map.ColourAt(290));
        foreach (var knot in knots)
            map.Knot(knot, string.Empty, Progress.Done);
        easel.Centred("There is nothing left to get for this look.", Font.Bold20, this.Ink.Text, Middle, 534);
        easel.Centred(this.plan.End, Font.Text15, this.Ink.Text3, Middle, 560);
        craft(Middle, 582);
        if (this.plan.UnseenDyes is { Length: > 0 } unseen)
            easel.Paragraph(unseen, Font.Text14, this.Ink.Text3, Middle - 240, 632, Middle + 240, true);
    }

    private void DrawMap()
    {
        var spots = this.Group();
        var pages = (spots.Count + OnePage - 1) / OnePage;
        var page = Math.Min(this.opened.Page, pages - 1);
        var shown = spots.Skip(page * OnePage).Take(OnePage).ToList();
        var isles = PlacesFor(shown.Count);
        var map = new Cloth(easel, Left, Top + 12, Width, 540);
        foreach (var (i, spot) in shown.Index())
            map.Isle(isles[i], SeedOf(spot.Title), StateOf(spot), spot.Errands.Contains(this.pointed!));

        var words = shown.Select((spot, i) => map.RoomFor(isles[i].X, isles[i].Y + isles[i].Down + 12, spot.Title, spot.About, RoomAt(i))).ToList();
        var inTheWay = words.Concat(isles.Take(shown.Count).Select(RoomOfThing)).ToList();

        // The knots, in the order of their errands.
        var knots = this.Knots(shown, isles);
        Curve? longest = null, next = null;
        for (var i = 1; i < knots.Count; i++)
        {
            if (this.plan.NumberOf(knots[i].Errand) != this.plan.NumberOf(knots[i - 1].Errand) + 1)
                continue; // the one between them is on another page
            var curve = Between(map, knots[i - 1].At, knots[i].At, inTheWay);
            var isSewn = knots[i].Errand.Turn == Turn.Now;
            map.Thread(curve, isSewn);
            if (curve.Length < 120 || !isSewn)
                continue;
            if (longest == null)
                longest = curve;
            else
                next ??= curve;
        }

        if (shown.Count == 1 && knots.Count > 0)
        {
            longest = new Curve(new(62, 470), new(20, 330), new(40, 160), knots[0].At);
            map.Thread(longest.Value, knots[0].Errand.Turn == Turn.Now);
            map.Put(Thing.Spool, 66, 476, 0.95f, turn: 10);
        }

        foreach (var (i, spot) in shown.Index())
            map.Put(spot.Thing, isles[i], StateOf(spot), 0.8f * MathF.Min(1.3f, MathF.Min(isles[i].Across / 104, isles[i].Down / 84)), new Vector2(0, -4));
        if (longest is { } sewn)
        {
            var place = Cloth.FreeOn(sewn, 20, inTheWay) ?? 0.5f;
            map.Put(Thing.Needle, sewn.On(place).X, sewn.On(place).Y, 0.95f, turn: sewn.TurnAt(place));
        }

        if (next is { } other && Cloth.FreeOn(other, 30, inTheWay) is { } free)
            map.Put(Thing.Spool, other.On(free).X, other.On(free).Y, 0.72f, turn: 8);

        foreach (var (errand, at) in knots)
        {
            var number = this.plan.NumberOf(errand);
            using var id = ImRaii.PushId(number);
            var (clicked, hovered, _) = easel.Area("knot", Left + at.X - 20, Top + 12 + at.Y - 20, 40, 40);
            map.Knot(at, $"{number}", errand.Turn == Turn.Later ? Progress.Off : number == 1 ? Progress.Now : Progress.On, lit: errand == this.pointed);
            if (hovered)
            {
                this.pointedNext = errand;
                easel.Tooltip($"{errand.Title}\n{string.Join("\n", errand.Gains.Take(8).Select(gain => this.plan.Shown(gain).Name))}");
            }

            if (clicked)
                this.scrollTo = errand;
        }

        foreach (var (i, spot) in shown.Index())
            map.Label(isles[i].X, isles[i].Y + isles[i].Down + 12, spot.Title, spot.About, RoomAt(i));
        if (pages > 1)
            this.DrawPages(page, pages);

        float RoomAt(int number) => shown.Count == 5 && number > 1 ? 168 : 200; // three in a row
    }

    private void DrawPages(int page, int pages)
    {
        const float End = Left + Width - 10, Y = Top + 8;
        if (easel.IconButton("next places", Sketch.Right, End - 26, Y, 26, "More places", works: page < pages - 1))
            this.opened.Page = page + 1;
        var start = easel.AtRight($"{page + 1} / {pages}", Font.Text14, this.Ink.Text3, End - 30, Y + 13);
        if (easel.IconButton("places before", Sketch.Left, start - 30, Y, 26, "The places before", works: page > 0))
            this.opened.Page = page - 1;
    }

    /// <summary>Puts errands that lead to the same place together.</summary>
    private List<Spot> Group()
    {
        var spots = new List<Spot>();
        foreach (var errand in this.plan.Errands)
        {
            var isNever = errand.Turn > Turn.Later;
            var name = HomePage.ShortName(errand);
            var (key, title) = errand switch
            {
                { Way.IsMarket: true } => ("market", "Market board"),
                { Kind: ErrandKind.Fetch } => ("retainer", "Summoning bell"),
                { Kind: ErrandKind.Swap } => ("swap", "You have it already"),
                { Way.Duty: not 0 } => ($"duty {errand.Way.Duty}", errand.Title),
                { Place.Zone: { Length: > 0 } zone } => (zone, zone),
                _ => (errand.Title, name),
            };
            var spot = spots.Find(known => known.Key == key && known.IsNever == isNever);
            if (spot == null)
                spots.Add(spot = new Spot(key, title, isNever ? ErrandPlan.HeadingFor(errand.Turn) : About(errand, name), ThingFor(errand), isNever));
            else if (!isNever && errand.Place != null && !spot.About.Contains(name, StringComparison.Ordinal))
                spot.About += $", {name}";
            spot.Errands.Add(errand);
        }

        return [.. spots.OrderBy(spot => spot.IsNever)];

        string About(Errand errand, string name) => errand switch
        {
            { Way.IsMarket: true } => string.Join(", ", errand.Gains.Where(gain => gain.World != 0).Select(gain => session.Runs.NameOf(gain.World)).Distinct()),
            { Way.Duty: not 0 } => errand.Notes.FirstOrDefault() ?? string.Empty,
            { Place: not null } => name,
            _ => errand.Kind == ErrandKind.Get && errand.Notes.Count > 0 ? errand.Notes[0] : errand.Gains.Count > 0 ? this.plan.Shown(errand.Gains[0]).Name : string.Empty,
        };
    }

    /// <summary>Each errand that can be done has a knot at the edge of its cloth, on the side where the thread comes from and goes to.</summary>
    private List<(Errand Errand, Vector2 At)> Knots(List<Spot> shown, IReadOnlyList<Isle> isles)
    {
        const float Least = 0.85f, Below = MathF.PI / 2, Words = 0.95f; // the name is below the cloth, so the thread stays out of there
        var errands = shown.SelectMany((spot, i) => spot.IsNever ? [] : spot.Errands.Select(errand => (Errand: errand, Isle: i))).OrderBy(one => this.plan.NumberOf(one.Errand)).ToList();
        var angles = new float[errands.Count];
        for (var i = 0; i < errands.Count; i++)
        {
            var here = isles[errands[i].Isle].Middle;
            var way = Vector2.Zero;
            foreach (var other in (ReadOnlySpan<int>)[i - 1, i + 1])
            {
                if (other >= 0 && other < errands.Count && errands[other].Isle != errands[i].Isle)
                    way += Vector2.Normalize(isles[errands[other].Isle].Middle - here);
            }

            var angle = way.Length() < 0.1f ? (here.X < 300 ? -0.6f : MathF.PI + 0.6f) : MathF.Atan2(way.Y, way.X);
            if (MathF.Abs(angle - Below) < Words)
                angle = MathF.Abs(angle - Below) < 0.15f ? Below + (here.X < 280 ? -Words : Words) : Below + (MathF.Sign(angle - Below) * Words);
            angles[i] = angle;
        }

        foreach (var group in errands.Select((one, i) => (one.Isle, Number: i)).GroupBy(one => one.Isle))
        {
            // Not on top of each other.
            var sorted = group.Select(one => one.Number).OrderBy(number => angles[number]).ToList();
            var least = MathF.Min(Least, (MathF.Tau - (2 * Words)) / sorted.Count);
            for (var round = 0; round < 12; round++)
            {
                for (var i = 1; i < sorted.Count; i++)
                {
                    if (least - (angles[sorted[i]] - angles[sorted[i - 1]]) is > 0 and var lack)
                    {
                        angles[sorted[i - 1]] -= lack / 2;
                        angles[sorted[i]] += lack / 2;
                    }
                }
            }
        }

        return [.. errands.Select((one, i) => (one.Errand, Vector2.Clamp(isles[one.Isle].Edge(angles[i]), new Vector2(26, 16), new Vector2(Width - 26, 530))))];
    }

    /// <summary>The thread does not cover what a piece of cloth stands for.</summary>
    internal static Vector4 RoomOfThing(Isle isle) => new(isle.X - 14, isle.Y - 18, isle.X + 14, isle.Y + 14);

    // It swings to the outside of the map, where there is more room.
    internal static Curve Between(Cloth map, Vector2 from, Vector2 to, IReadOnlyList<Vector4> words)
    {
        var outside = ((from + to) / 2) - new Vector2(280, 264);
        var way = to - from;
        return map.Around(from, to, Vector2.Dot(new Vector2(-way.Y, way.X), outside) >= 0 ? 0.16f : -0.16f, words);
    }

    private static Progress StateOf(Spot spot) => spot.IsNever ? Progress.Never : spot.Errands.TrueForAll(errand => errand.Turn == Turn.Later) ? Progress.Off : Progress.On;

    // The same place always has the same shape.
    private static int SeedOf(string title) => title.Aggregate(17, (sum, letter) => unchecked((sum * 31) + letter)) & 0xFFFF;

    internal static Thing ThingFor(Errand errand) => errand.Kind switch
    {
        ErrandKind.Swap => Thing.Hanger,
        ErrandKind.Fetch => Thing.Bell,
        ErrandKind.Open or ErrandKind.Unlock => Thing.Chest,
        _ when errand.Way == null => Thing.Form,
        _ => ThingFor(errand.Way, errand.Gains.Count > 0 && errand.Gains.All(gain => gain.For.All(piece => piece.Dyes.Count > 0 && piece.Id != gain.Item)) && errand.Title.Contains("dye", StringComparison.OrdinalIgnoreCase)),
    };

    internal static Thing ThingFor(Way way, bool isDye = false) => way.Container != 0 ? Thing.Chest : isDye ? Thing.Scissors : way.Kind switch
    {
        WayKind.MarketBoard => Thing.Board,
        WayKind.Craft => Thing.Needle,
        WayKind.Quest or WayKind.Levequest or WayKind.Achievement or WayKind.Event or WayKind.PvpSeries => Thing.Scroll,
        WayKind.Duty or WayKind.DeepDungeon or WayKind.FieldOperation => Thing.Gate,
        WayKind.Treasure => Thing.Chest,
        WayKind.Venture or WayKind.Voyage => Thing.Bell,
        WayKind.Vendor or WayKind.GrandCompany or WayKind.Exchange or WayKind.Upgrade or WayKind.OnlineStore => Thing.Bag,
        _ => Thing.Form,
    };

    private void DrawMoney()
    {
        const float Y = Bottom - 24;
        var x = Left + 16;
        if (this.plan.Gil > 0)
        {
            easel.Icon(Sketch.Coin, x + 8, Y, 16, this.Ink.Gold);
            var words = $"{this.plan.Gil:N0} gil in all, you have {book.Judge!.CountOf(Price.Gil):N0}";
            easel.Write(words, Font.Text14, this.Ink.Text2, x + 23, Y);
            x += easel.WidthOf(words, Font.Text14) + 40;
        }

        const string Then = "Once you have everything, craft the plate.";
        if (Left + Width - 16 - easel.WidthOf(Then, Font.Text14) > x)
            easel.AtRight(Then, Font.Text14, this.Ink.Text4, Left + Width - 16, Y);
    }

    // ---- The list

    private float DrawList(float x, float y, float end)
    {
        y += 10;
        if (this.plan.NeverRead is { Length: > 0 } never)
            y = easel.Said(new State(new Sign(Mark.Wait), never, Tone.Soft), x, y, end, wraps: true) + 6;
        var first = true;
        foreach (var (i, errand) in this.plan.Errands.Index())
        {
            using var id = ImRaii.PushId(i);
            if (i == 0 || this.plan.Errands[i - 1].Turn != errand.Turn)
            {
                easel.Write(ErrandPlan.HeadingFor(errand.Turn), Font.Bold14, this.Ink.Text3, x, y + 11);
                y += 26;
            }

            y = this.DrawErrand(errand, first && errand.Turn == Turn.Now, x, y, end) + 7;
            first = false;
        }

        if (this.plan.UnseenDyes is { Length: > 0 } unseen)
            y = easel.Said(new State(new Sign(Mark.Wait), unseen, Tone.Soft), x, y + 2, end, wraps: true) + 4;
        return easel.Paragraph(this.plan.End, Font.Text14, this.Ink.Text3, x, y + 2, end) + 10;
    }

    /// <returns>Where its card ends.</returns>
    private float DrawErrand(Errand errand, bool isNext, float x, float y, float end)
    {
        var bottom = y;
        easel.Behind(
            () =>
            {
                bottom = errand.Gains.Count == 1 ? this.DrawSingle(errand, isNext, x, y, end) : this.DrawMany(errand, isNext, x, y, end);
                var hovered = ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem) && ImGui.IsMouseHoveringRect(easel.At(x, y), easel.At(end, bottom));
                if (hovered)
                    this.pointedNext = errand;
                return hovered;
            },
            hovered => easel.Card(x, y, end - x, bottom - y, isNext || errand == this.pointed ? this.Ink.Accent : this.Ink.Line, hovered && errand.Gains.Count == 1 && CanAsk(errand, errand.Gains[0]) ? this.Ink.Field : null, 5));
        if (this.scrollTo == errand)
        {
            ImGui.SetScrollFromPosY(easel.At(0, (y + bottom) / 2).Y - ImGui.GetWindowPos().Y);
            this.scrollTo = null;
        }

        return bottom;
    }

    private void DrawNumber(Errand errand, bool isNext, float x, float middle)
    {
        var number = this.plan.NumberOf(errand);
        if (number == 0)
        {
            easel.Sign(new Sign(Mark.Missing), x + 12, middle, 24);
            return;
        }

        var later = errand.Turn == Turn.Later;
        easel.Circle(x + 12, middle, 12, later ? this.Ink.Field : isNext ? this.Ink.Text : this.Ink.Thread((number - 1) / 5f));
        easel.Centred($"{number}", Font.Bold14, later ? this.Ink.Bad : this.Ink.Page, x + 12, middle);
    }

    /// <summary>What the plugin does for the player comes first, then what the game helps with.</summary>
    /// <returns>Where the words next to them have to end, and how many there are.</returns>
    private (float End, int Many) DrawButtons(Errand errand, float end, float y)
    {
        const float Height = 24, Step = 28;
        var buttons = new List<(string Label, Role Role, string Tooltip, bool Works, Action Press)>();
        if (session.Runs.LabelFor(errand) is { Length: > 0 } run)
            buttons.Add((run, Role.Primary, session.Runs.ExplanationOf(errand), !session.Runs.IsWorking, () => session.Runs.Ask(this.plan.Look!, errand)));
        if (errand is { Kind: ErrandKind.Swap, Gains: [var only] })
            buttons.Add(("Use it", Role.Primary, "Puts this one into the look instead.\nThe dyes stay as they are.", true, () => this.taken = only));
        if (errand.Way is { } way && guidepost.ButtonFor(way, errand.Place, errand.Turn is Turn.Closed or Turn.Never ? Reach.Closed : book.Judge!.ReachOf(way)) is ({ Length: > 0 } label, var press))
            buttons.Add((label, Role.Normal, string.Empty, true, press));
        if (buttons.Count == 0)
            return (end, 0);
        var width = buttons.Max(button => easel.WidthOfButton(button.Label));
        foreach (var (i, button) in buttons.Index())
        {
            if (easel.Button(button.Label, button.Role, end - width, y + (i * Step), width, Height, works: button.Works, tooltip: button.Tooltip))
                button.Press();
        }

        return (end - width - 8, buttons.Count);
    }

    private static bool CanAsk(Errand errand, Gain gain) => errand.Kind != ErrandKind.Swap && gain.For[0].Kind != PieceKind.Unknown;

    private float DrawSingle(Errand errand, bool isNext, float x, float y, float end)
    {
        const float AirX = 10, AirY = 6, Side = 38;
        var gain = errand.Gains[0];
        var (name, icon) = this.plan.Shown(gain);
        var (right, many) = this.DrawButtons(errand, end - AirX, y + AirY + (errand.Gains.Count > 0 ? 1 : 0));
        float words = x + AirX + 34 + Side + AirX, line = y + AirY;
        easel.Item(icon, x + AirX + 34, y + AirY + 1, Side);
        this.DrawNumber(errand, isNext, x + AirX, y + AirY + 1 + (Side / 2));
        easel.Line(errand.Title, Font.Bold15, errand.Turn is Turn.Closed or Turn.Never ? this.Ink.Text2 : this.Ink.Text, words, line + 9, EndAt(line));
        line += 19;

        // The price goes next to the name, if it is only gil and there is enough of it.
        var costs = errand.Costs.ToList();
        if (costs is [{ Price.Item: Price.Gil, IsEnough: true } cost])
        {
            name += $", {book.Finder!.InWords(cost.Price)}";
            costs.Clear();
        }
        else if (ErrandPlan.IsFree(errand, gain))
        {
            name += ", free";
        }

        Row(name, this.Ink.Text2);
        line = this.DrawDetails(errand, costs, words, line, EndAt);
        var bottom = MathF.Max(line + AirY, MathF.Max(y + Side + (2 * AirY) + 2, y + (2 * AirY) + (many * 28) - 2));
        if (CanAsk(errand, gain) && easel.Area("gain", x, y, end - x, bottom - y).Clicked)
            this.asked = (gain.For[0], gain.Item);
        return bottom;

        void Row(string text, Vector4 colour)
        {
            easel.Line(text, Font.Text13, colour, words, line + 8, EndAt(line));
            line += 17;
        }

        // The lines below the buttons are longer.
        float EndAt(float at) => many > 0 && at < y + AirY + (many * 28) - 2 ? right : end - AirX;
    }

    private float DrawMany(Errand errand, bool isNext, float x, float y, float end)
    {
        const float AirX = 10, AirY = 8, Side = 32, Step = 38;
        var (right, many) = this.DrawButtons(errand, end - AirX, y + AirY);
        float words = x + AirX + 34, line = y + AirY;
        this.DrawNumber(errand, isNext, x + AirX, line + 13);
        easel.Line(errand.Title, Font.Bold15, errand.Turn is Turn.Closed or Turn.Never ? this.Ink.Text2 : this.Ink.Text, words, line + 9, EndAt(line));
        line = this.DrawDetails(errand, null, words, line + 19, EndAt);
        line = MathF.Max(line + 6, y + AirY + MathF.Max(30, many * 28) + 4);
        foreach (var (i, gain) in errand.Gains.Index())
        {
            using var id = ImRaii.PushId(i);
            var stop = end - AirX;
            if (errand.Kind == ErrandKind.Swap)
            {
                var width = easel.WidthOfButton("Use it");
                if (easel.Button("Use it", Role.Primary, stop - width, line + 4, width, 24))
                    this.taken = gain;
                stop -= width + 8;
            }
            else if (gain.Prices is [var price])
            {
                easel.Item(pieces.Shown(PieceKind.Gear, price.Item).Icon, stop - 18, line + 7, 18);
                stop = easel.AtRight(Words.Number(price.Count), Font.Text14, this.Ink.Text2, stop - 23, line + 16) - 8;
            }
            else if (ErrandPlan.IsFree(errand, gain))
            {
                stop = easel.AtRight("free", Font.Text14, this.Ink.Text3, stop, line + 16) - 8;
            }

            if (CanAsk(errand, gain))
            {
                var (clicked, hovered, _) = easel.Area("gain", x + 4, line - 3, end - x - 8, Step);
                if (hovered)
                    easel.Box(x + 4, line - 3, end - x - 8, Step, 4, this.Ink.Field);
                if (clicked)
                    this.asked = (gain.For[0], gain.Item);
            }

            var (name, icon) = this.plan.Shown(gain);
            var about = this.plan.About(gain);
            easel.Item(icon, x + AirX, line, Side);
            easel.Line(name, Font.Bold14, this.Ink.Text, x + AirX + Side + 9, about.Length > 0 ? line + 8 : line + 16, stop);
            easel.Line(about, Font.Text13, this.Ink.Text3, x + AirX + Side + 9, line + 25, stop);
            line += Step;
        }

        if (errand.Costs.Count > 0)
        {
            easel.Across(x + AirX, line, end - x - (2 * AirX));
            line += 6;
            foreach (var cost in errand.Costs)
                line = easel.Said(this.plan.StateOf(errand, cost), x + AirX, line, end - AirX) + 3;
        }

        return line + AirY - 2;

        float EndAt(float at) => many > 0 && at < y + AirY + (many * 28) - 2 ? right : end - AirX;
    }

    /// <summary>Where it is, what it costs and what has to be done before, a line each.</summary>
    /// <param name="costs">Null if they are written somewhere else.</param>
    /// <param name="endAt">The right end of a line that starts at a height.</param>
    /// <returns>The end of the last one.</returns>
    private float DrawDetails(Errand errand, List<Cost>? costs, float x, float y, Func<float, float> endAt)
    {
        const float Step = 17;
        if (costs != null)
            Row(this.plan.About(errand.Gains[0]), this.Ink.Text3);
        Row(ErrandPlan.PlaceOf(errand), this.Ink.Text4);
        foreach (var note in errand.Notes)
            Row(note, this.Ink.Text4);
        if (errand.Way is { IsMarket: true, IsSoldOut: false })
        {
            foreach (var isKnown in errand.Gains.Select(gain => gain.Prices.Count > 0).Distinct())
                Row(guidepost.AboutPrices(isKnown, errand.Gains.Count > 1), this.Ink.Text4);
        }

        foreach (var cost in costs ?? [])
            Say(this.plan.StateOf(errand, cost));
        Row(this.plan.MaterialsOf(errand), this.Ink.Text3);
        foreach (var need in errand.Needs)
        {
            var state = guidepost.StateOf(need);
            var from = y;
            Say(state);
            if (Guidepost.ExplanationOf(need, state) is { Length: > 0 } explanation && easel.Points(x, from, endAt(from) - x, Step))
                easel.Tooltip(explanation);
            Quests(guidepost.QuestsFor(need, state));
        }

        if (errand.Way != null)
            Quests(guidepost.QuestsTo(errand.Way));
        return y;

        void Row(string text, Vector4 colour)
        {
            if (text.Length == 0)
                return;
            easel.Line(text, Font.Text13, colour, x, y + 8, endAt(y));
            y += Step;
        }

        void Say(State state) => Row(state.Words, state.Tone == Tone.Plain ? this.Ink.Text3 : this.Ink.Of(state.Tone));

        // A click shows the next one on the map.
        void Quests((string Words, Location? Place) quests)
        {
            if (string.IsNullOrEmpty(quests.Words))
                return;
            var hovered = false;
            if (quests.Place != null)
            {
                (var clicked, hovered, _) = easel.Area($"quest {quests.Words}", x, y, endAt(y) - x, Step);
                if (clicked)
                    guidepost.ShowOnMap(quests.Place);
            }

            Row(quests.Words, hovered ? this.Ink.Accent : this.Ink.Text3);
        }
    }
}
