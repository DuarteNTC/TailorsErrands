using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Lumina.Excel.Sheets;
using TailorsErrands.Errands;
using TailorsErrands.Looks;
using TailorsErrands.Owned;
using TailorsErrands.Plates;
using TailorsErrands.Ways;

namespace TailorsErrands.Windows;

/// <summary>Everything about the pieces of a look: names, icons, tags, dyes, whether the player has them, and the best way to get those that are missing.</summary>
public sealed class PieceList(Stage stage, Func<ItemTags> createTags, WayBook book)
{
    /// <summary>For a piece the character can not wear.</summary>
    public const string ForOthers = "Not for your character's race or sex";

    private const string PutBack = "Put back", Arrow = "›", Ask = $"How to get it {Arrow}";
    private const float Side = 48, WordsLeft = Side + 18; // of the icon of a piece, and where the words next to it start

    private readonly Dictionary<(PieceKind Kind, uint Id), (string Name, uint Icon)> shown = [];
    private readonly Dictionary<(uint Item, int Dyes), uint> alike = []; // what the player has that looks like a piece
    private Task<ItemTags>? tags;

    /// <summary>Null while it is not known what the player has.</summary>
    public Belongings? Belongings
    {
        get;
        set
        {
            field = value;
            this.alike.Clear();
        }
    }

    /// <summary>Race and sex of the character, null while nobody is logged in.</summary>
    public Wearer? Wearer { get; set; }

    /// <summary>Reads what the game tells about its items. That takes a moment, so it happens in the background and only once the window is used.</summary>
    /// <param name="looks">What the player is going to open.</param>
    public void Load(IEnumerable<Look> looks)
    {
        this.tags ??= Task.Run(this.CreateTags);
        var gear = looks.Select(look => look.Kept().Where(piece => piece.Kind == PieceKind.Gear).Select(piece => piece.Id).ToList()).ToList();
        book.Load(finder =>
        {
            try
            {
                Planner.Practise(finder, gear);
            }
            catch (Exception ex)
            {
                Plugin.Log.Warning(ex, "Could not plan ahead");
            }
        });
    }

    /// <summary>How many pieces a look has, how many of them the player has, and how many can go on a glamour plate right away.</summary>
    public (int All, int Have, int Ready) Count(Look look)
    {
        var known = look.Kept().Where(piece => piece.Kind != PieceKind.Unknown).ToList();
        return this.Belongings == null
            ? (known.Count, 0, 0)
            : (known.Count, known.Count(piece => this.Owned(piece).Having > Having.Missing), known.Count(piece => this.Owned(piece).Having == Having.Ready));
    }

    /// <summary>Null while it is not known what the player has.</summary>
    public (Having Having, string Where)? Find(LookPiece piece) => this.Find(piece.Kind, piece.Id);

    public (Having Having, string Where)? Find(PieceKind kind, uint id) => this.Belongings == null ? null : this.Owned(kind, id);

    /// <summary>Whether the character can wear it. The game does not show it on others.</summary>
    public bool Fits(LookPiece piece) => piece.Kind != PieceKind.Gear || this.Fits(piece.Id);

    /// <param name="gear">Row in the Item sheet.</param>
    public bool Fits(uint gear)
        => this.Wearer is not { } wearer || Plugin.DataManager.GetExcelSheet<Item>().GetRowOrDefault(gear)?.EquipRestriction.ValueNullable is not { } who || Wardrobe.Fits(who, wearer);

    /// <summary>The item to look for: the piece itself, or the one that unlocks it. 0 if there is none, or it is not known yet.</summary>
    public uint ItemOf(PieceKind kind, uint id) => kind switch
    {
        PieceKind.Gear => id,
        PieceKind.Unknown => 0,
        _ => this.tags is { IsCompletedSuccessfully: true } tags ? tags.Result.UnlockItem(kind, id) : 0,
    };

    /// <summary>How many dyes another piece has to take to look like this one: up to the last one that is used.</summary>
    public static int DyesOf(LookPiece piece) => Math.Min(piece.Dyes.FindLastIndex(dye => dye != 0) + 1, ChannelsOf(piece.Id));

    /// <summary>How many dyes a piece can take.</summary>
    public static int ChannelsOf(uint gear) => Plugin.DataManager.GetExcelSheet<Item>().GetRowOrDefault(gear)?.DyeCount ?? 0;

    /// <summary>Another piece the player has, that looks the same and takes the same dyes. 0 if there is none.</summary>
    public uint OwnedLike(LookPiece piece)
    {
        if (this.Belongings == null || piece.Kind != PieceKind.Gear || book.Finder is not { } finder)
            return 0;
        var dyes = DyesOf(piece);
        if (this.alike.TryGetValue((piece.Id, dyes), out var known))
            return known;
        return this.alike[(piece.Id, dyes)] = this.Alike(finder, piece)
            .Select(other => (Item: other, this.Owned(PieceKind.Gear, other).Having))
            .Where(other => other.Having > Having.Missing).OrderByDescending(other => other.Having).FirstOrDefault().Item;
    }

    /// <summary>The pieces of a look, with everything the errands for them depend on.</summary>
    /// <param name="unseen">Whether the player has a piece whose colours the game does not tell at this moment.</param>
    public List<Wanted> WantedFor(Look look, out bool unseen)
    {
        var wanted = new List<Wanted>();
        unseen = false;
        foreach (var piece in look.Kept())
        {
            var mine = this.Find(piece) is { Having: > Having.Missing } ? piece.Id : 0;
            var like = mine == 0 ? this.OwnedLike(piece) : 0;
            var excuse = piece.Kind == PieceKind.Unknown ? "Not found in the game" : this.Fits(piece) ? string.Empty : ForOthers;
            wanted.Add(new Wanted(piece, this.ItemOf(piece.Kind, piece.Id), like, piece.Kind == PieceKind.Gear && book.Finder is { } finder ? [.. this.Alike(finder, piece)] : [], this.ToDye(piece, mine + like, ref unseen), excuse));
        }

        return wanted;
    }

    // Other pieces that would do for this one.
    private IEnumerable<uint> Alike(WayFinder finder, LookPiece piece)
    {
        var dyes = DyesOf(piece);
        return finder.LikeIt(piece.Id).Where(other => ChannelsOf(other) >= dyes && this.Fits(other));
    }

    /// <param name="mine">What the player has for it already, 0 for nothing.</param>
    /// <returns>For each colour it still needs, the dyes that make it.</returns>
    private List<IReadOnlyList<uint>> ToDye(LookPiece piece, uint mine, ref bool unseen)
    {
        if (piece.Kind != PieceKind.Gear || piece.Dyes.TrueForAll(dye => dye == 0))
            return [];
        var toDye = PlatePlan.ToDye(piece, default, ChannelsOf(mine == 0 ? piece.Id : mine));
        if (mine != 0)
        {
            // The copy that needs the fewest is the one to use.
            var (known, hasUnseen) = this.Belongings!.ColoursOf(mine);
            var best = known.Select(colours => PlatePlan.ToDye(piece, colours, ChannelsOf(mine))).MinBy(some => some.Count);
            if (hasUnseen && best is not { Count: 0 })
            {
                unseen = true;
                return [];
            }

            toDye = best ?? toDye;
        }

        var stains = Plugin.DataManager.GetExcelSheet<Stain>();
        return [.. toDye.Where(dye => dye.Dye != 0 && stains.HasRow(dye.Dye)).Select(dye => PlatePlan.DyesFor(stains.GetRow(dye.Dye)))];
    }

    public Tags TagsOf(PieceKind kind, uint id) => this.tags is { IsCompletedSuccessfully: true } tags ? tags.Result.Of(kind, id) : default;

    /// <summary>The mark in front of where a piece is.</summary>
    public static Sign MarkOf(Having having) => new(having switch
    {
        Having.Ready => "mark-good",
        Having.Missing => "mark-none",
        _ => "mark-elsewhere",
    });

    /// <summary>For the words that say where a piece is.</summary>
    public static Vector4 ColourOf(Having having) => having switch
    {
        Having.Ready => Ink.Good,
        Having.Missing => Ink.Soft,
        _ => Ink.Dark,
    };

    private (Having Having, string Where) Owned(LookPiece piece) => this.Owned(piece.Kind, piece.Id);

    private (Having Having, string Where) Owned(PieceKind kind, uint id)
        => this.Belongings!.Of(kind, id, this.ItemOf(kind, id));

    /// <summary>Writes where a piece is, or how to get it.</summary>
    /// <param name="like">Another piece the player has that looks the same, or 0.</param>
    /// <param name="cut">There is only room for one line.</param>
    /// <returns>The next line.</returns>
    public float DrawState(PieceKind kind, uint id, uint like, float x, float baseline, float end, bool cut = false)
    {
        var (sign, words, colour) = this.StateOf(kind, id, like);
        return stage.Signed(sign, cut ? stage.Fit(words, Style.Detail, end - x - 30) : words, colour, x, baseline, end);
    }

    /// <summary>The best way to get something the player does not have, in a few words. Empty while it is not known.</summary>
    public string HowToGet(PieceKind kind, uint id) => this.Belongings == null || book.Finder == null ? string.Empty : this.StateOf(kind, id, 0).Words;

    private (Sign Sign, string Words, Vector4 Colour) StateOf(PieceKind kind, uint id, uint like)
    {
        var (having, where) = this.Owned(kind, id);
        if (having > Having.Missing || (like == 0 && book.Finder == null))
            return (MarkOf(having), where, ColourOf(having));
        if (like != 0)
            return (MarkOf(Having.WithYou), $"You have {this.Shown(PieceKind.Gear, like).Name}, which looks the same", Ink.Dark);
        var item = this.ItemOf(kind, id);
        var options = book.Of(item);
        if (options.Count == 0)
            return (MarkOf(Having.Missing), book.Finder!.IsGone(item) ? "Nobody can get it any more" : "No known way to get it", Ink.Soft);
        if (options.Select(option => option.Way.Container).FirstOrDefault(container => container != 0 && this.Owned(PieceKind.Gear, container).Having > Having.Missing) is not 0 and var container)
            return (MarkOf(Having.WithYou), $"Comes in the {this.Shown(PieceKind.Gear, container).Name} you have", Ink.Dark);
        var best = options[0];
        if (best.Reach == Reach.Closed)
            return (MarkOf(Having.Missing), book.Judge!.ClosedBy(best.Way), Ink.Soft);
        var others = options.Count(option => option.Reach != Reach.Closed) - 1;
        var more = others switch { 0 => string.Empty, 1 => ", or\u00A01\u00A0other\u00A0way", _ => $", or\u00A0{others}\u00A0other\u00A0ways" }; // no new line inside of it
        return (SignOf(best.Way), book.InShort(best) + more, best.Reach == Reach.Open ? Ink.Dark : Ink.Soft);
    }

    public static Sign SignOf(Way way) => new(string.Empty, way.Icon, way.Container != 0);

    /// <param name="removed">Lists the pieces the player removed from the look, instead of those it is made of.</param>
    /// <param name="asked">The piece the player wants to know more about, or null.</param>
    /// <returns>Whether the player removed a piece or put one back.</returns>
    public bool Draw(Look look, bool removed, out LookPiece? asked)
    {
        asked = null;
        const float Left = 578, Top = 364, Width = 462, Height = 546;
        ImGui.SetCursorScreenPos(stage.At(Left, Top));
        using var list = ImRaii.Child($"{(removed ? "removed" : "pieces")} {look.Added.Ticks}", new Vector2(Width, Height) * stage.Scale); // each scrolls for itself
        if (!list)
            return false;
        var start = stage.From(ImGui.GetCursorScreenPos());
        var end = start.X + Width - (ImGui.GetScrollMaxY() > 0 ? 18 : 6);
        var y = start.Y;
        var shown = look.Pieces.Where(piece => piece.Removed == removed).ToList();
        if (shown.Count == 0)
        {
            foreach (var line in stage.Wrap(removed ? "Pieces you remove from this look wait here, in case you want them back." : "You removed every piece of this look.", Style.Field, Width - 12))
                stage.Write(line, Style.Field, Ink.Soft, start.X + 4, y += 28);
        }

        var io = ImGui.GetIO();
        var ctrl = io.KeyCtrl && ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem); // the piece under a click is active
        if (ctrl && io.MouseWheel != 0)
            ImGui.SetScrollY(ImGui.GetScrollY() - (io.MouseWheel * 5 * ImGui.GetTextLineHeight())); // ImGui does not do it while Ctrl is held

        LookPiece? clicked = null;
        for (var i = 0; i < shown.Count; i++)
        {
            using var id = ImRaii.PushId(i);
            var top = y;
            y = this.DrawPiece(shown[i], start.X, top, removed ? end - stage.WidthOfSmallButton(PutBack) - 10 : end);
            if (i < shown.Count - 1)
                stage.Wide("line", start.X + 2, y - 6, end - start.X - 2, 30);
            if (removed ? this.DrawPutBack(top, end) : ctrl && this.DrawCross(start.X, top, end, y - 3))
                clicked = shown[i];
            if (!removed && !ctrl && shown[i].Kind != PieceKind.Unknown && this.DrawAsk(shown[i], start.X, top, end, y - 3))
                asked = shown[i];
        }

        ImGui.SetCursorScreenPos(stage.At(start.X, start.Y));
        ImGui.Dummy(new Vector2(1, (y - start.Y) * stage.Scale));
        if (clicked == null)
            return false;
        clicked.Removed = !clicked.Removed;
        return true;
    }

    private bool DrawPutBack(float top, float end)
    {
        var x = end - stage.WidthOfSmallButton(PutBack);
        return stage.SmallButton(PutBack, false, ref x, top + 33);
    }

    // The whole piece reacts, the words only show what will happen.
    private bool DrawAsk(LookPiece piece, float left, float top, float end, float bottom)
    {
        var (clicked, hovered, _) = stage.Area("ask", left, top, end - left, bottom - top);
        if (hovered)
            stage.Glow(new Vector2(left, top + 2), new Vector2(end, bottom), 9);
        var taken = WordsLeft + stage.WidthOf(this.Shown(piece).Name, Style.Status) + stage.WidthOf(Ask, Style.Detail) + 20;
        var words = hovered && taken < end - left ? Ask : Arrow;
        stage.Write(words, Style.Detail, hovered ? Ink.Dark : Ink.Soft, end - 6 - stage.WidthOf(words, Style.Detail), top + 25);
        return clicked;
    }

    // The same here with the cross.
    private bool DrawCross(float left, float top, float end, float bottom)
    {
        const float Cross = 38;
        var (clicked, hovered, _) = stage.Area("remove", left, top, end - left, bottom - top);
        if (hovered)
            stage.Glow(new Vector2(left, top + 2), new Vector2(end, bottom), 9);
        stage.Wide(hovered ? "purple-lit-small" : "purple-small", end - Cross - 4, top + 14, Cross, Cross / 2);
        stage.Part("close-lit-small", end - Cross, top + 18);
        return clicked;
    }

    /// <returns>Where the next piece starts.</returns>
    private float DrawPiece(LookPiece piece, float x, float y, float end)
    {
        const float Line = 24;
        var (name, icon) = this.Shown(piece);
        stage.Icon(icon, x + 4, y + 9, Side);

        var left = x + WordsLeft;
        var baseline = y + 25;
        var room = end - left;
        stage.Write(stage.Fit(name, Style.Status, piece.Removed ? room : room - 20), Style.Status, Ink.Dark, left, baseline);
        if (piece.Kind == PieceKind.Unknown)
        {
            baseline += Line;
            stage.Write("Not found in the game", Style.Detail, Ink.Warning, left, baseline);
        }
        else if (this.Belongings != null)
        {
            baseline = this.DrawState(piece.Kind, piece.Id, this.OwnedLike(piece), left, baseline + Line, end) - Line;
        }

        if (!this.Fits(piece))
        {
            baseline += Line;
            stage.Write(stage.Fit(ForOthers, Style.Detail, room), Style.Detail, Ink.Warning, left, baseline);
        }

        baseline = this.DrawTagsAndDyes(piece, left, baseline, end);
        return Math.Max(baseline + 17, y + Side + 20);
    }

    /// <returns>The line of the last one.</returns>
    private float DrawTagsAndDyes(LookPiece piece, float left, float baseline, float end)
    {
        const float Line = 26, Gap = 12;
        var x = end + 1; // the first one starts a new line
        var (onlineStore, name, seasonal) = this.TagsOf(piece.Kind, piece.Id);
        if (onlineStore)
            Tag("Online Store", new Vector4(0.65f, 0.33f, 0.13f, 1), "Sold on the FINAL FANTASY XIV Online Store for real money.");
        if (name != null)
            Tag(seasonal ? "Seasonal event" : "Special event", new Vector4(0.36f, 0.22f, 0.52f, 1), name.Length > 0 ? $"From an event: {name}." : "From an event.");

        foreach (var dye in piece.Dyes)
        {
            if (dye == 0 || !Plugin.DataManager.GetExcelSheet<Stain>().TryGetRow(dye, out var stain))
                continue;
            var text = stain.Name.ToString().Trim();
            Place(stage.WidthOf(text, Style.Detail) + 22);
            stage.Box(x, baseline - 14, 16, 16, 4, Ink.Of(stain.Color));
            stage.Write(text, Style.Detail, Ink.Soft, x + 22, baseline);
            x += stage.WidthOf(text, Style.Detail) + 22 + Gap;
        }

        if (piece.UnknownDyes.Count == 0)
            return baseline;
        foreach (var line in stage.Wrap($"Unknown dye: {string.Join(", ", piece.UnknownDyes)}", Style.Detail, end - left))
        {
            baseline += Line;
            stage.Write(line, Style.Detail, Ink.Warning, left, baseline);
        }

        return baseline;

        // Side by side while there is room.
        void Place(float width)
        {
            if (x + width <= end)
                return;
            x = left;
            baseline += Line;
        }

        void Tag(string text, Vector4 colour, string tooltip)
        {
            var width = stage.WidthOf(text, Style.Detail) + 16;
            Place(width);
            stage.Box(x, baseline - 17, width, 23, 6, colour);
            stage.Write(text, Style.Detail, Ink.Thread, x + 8, baseline);
            if (stage.Points(x, baseline - 17, width, 23))
                stage.Tooltip(tooltip);
            x += width + Gap;
        }
    }

    private ItemTags CreateTags()
    {
        try
        {
            return createTags();
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "Could not read which items come from events and the online store");
            throw;
        }
    }

    /// <summary>Name in the player's language, and the icon.</summary>
    public (string Name, uint Icon) Shown(LookPiece piece) => piece.Kind == PieceKind.Unknown ? (piece.Name, 0) : this.Shown(piece.Kind, piece.Id, piece.Name);

    /// <param name="otherwise">The name if the game has none.</param>
    public (string Name, uint Icon) Shown(PieceKind kind, uint id, string otherwise = "")
    {
        if (this.shown.TryGetValue((kind, id), out var known))
            return known;

        var (name, icon) = kind switch
        {
            PieceKind.Gear when Plugin.DataManager.GetExcelSheet<Item>().TryGetRow(id, out var item) => (item.Name.ToString(), (uint)item.Icon),
            PieceKind.Facewear when Plugin.DataManager.GetExcelSheet<Glasses>().TryGetRow(id, out var glasses) => (glasses.Name.ToString(), (uint)glasses.Icon),
            PieceKind.FashionAccessory when Plugin.DataManager.GetExcelSheet<Ornament>().TryGetRow(id, out var ornament) => (ornament.Singular.ToString(), (uint)ornament.Icon),
            _ => (string.Empty, 0u),
        };
        return this.shown[(kind, id)] = (name.Length > 0 ? name : otherwise, icon);
    }
}
