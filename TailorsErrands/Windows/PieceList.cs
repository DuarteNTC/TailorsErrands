using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Lumina.Excel.Sheets;
using TailorsErrands.Looks;
using TailorsErrands.Owned;

namespace TailorsErrands.Windows;

/// <summary>Everything about the pieces of a look: names, icons, tags, dyes, and whether the player has them.</summary>
public sealed class PieceList(Stage stage, Func<ItemTags> createTags)
{
    /// <summary>For a piece the character can not wear.</summary>
    public const string ForOthers = "Not for your character's race or sex";

    private const string PutBack = "Put back";

    private readonly Dictionary<(PieceKind Kind, uint Id), (string Name, uint Icon)> shown = [];
    private Task<ItemTags>? tags;

    /// <summary>Null while it is not known what the player has.</summary>
    public Belongings? Belongings { get; set; }

    /// <summary>Race and sex of the character, null while nobody is logged in.</summary>
    public Wearer? Wearer { get; set; }

    // Reading the tags takes a moment, so it happens in the background and only once the window is used.
    public void LoadTags() => this.tags ??= Task.Run(this.CreateTags);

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
    public bool Fits(LookPiece piece)
        => this.Wearer is not { } wearer || piece.Kind != PieceKind.Gear || !Plugin.DataManager.GetExcelSheet<Item>().TryGetRow(piece.Id, out var item)
            || item.EquipRestriction.ValueNullable is not { } who || Wardrobe.Fits(who, wearer);

    public Tags TagsOf(PieceKind kind, uint id) => this.tags is { IsCompletedSuccessfully: true } tags ? tags.Result.Of(kind, id) : default;

    /// <summary>The mark in front of where a piece is.</summary>
    public static string MarkOf(Having having) => having switch
    {
        Having.Ready => "mark-good-small",
        Having.Missing => "mark-none-small",
        _ => "mark-elsewhere-small",
    };

    /// <summary>For the words that say where a piece is.</summary>
    public static Vector4 ColourOf(Having having) => having switch
    {
        Having.Ready => Ink.Good,
        Having.Missing => Ink.Soft,
        _ => Ink.Dark,
    };

    private (Having Having, string Where) Owned(LookPiece piece) => this.Owned(piece.Kind, piece.Id);

    private (Having Having, string Where) Owned(PieceKind kind, uint id)
        => this.Belongings!.Of(kind, id, this.tags is { IsCompletedSuccessfully: true } tags ? tags.Result.UnlockItem(kind, id) : 0);

    /// <param name="removed">Lists the pieces the player removed from the look, instead of those it is made of.</param>
    /// <returns>Whether the player removed a piece or put one back.</returns>
    public bool Draw(Look look, bool removed)
    {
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

    // The whole piece reacts, the cross only shows what will happen.
    private bool DrawCross(float left, float top, float end, float bottom)
    {
        const float Side = 38;
        var (clicked, hovered, _) = stage.Area("remove", left, top, end - left, bottom - top);
        if (hovered)
            stage.Glow(new Vector2(left, top + 2), new Vector2(end, bottom), 9);
        stage.Wide(hovered ? "purple-lit-small" : "purple-small", end - Side - 4, top + 14, Side, Side / 2);
        stage.Part("close-lit-small", end - Side, top + 18);
        return clicked;
    }

    /// <returns>Where the next piece starts.</returns>
    private float DrawPiece(LookPiece piece, float x, float y, float end)
    {
        const float Side = 48, Line = 24;
        var (name, icon) = this.Shown(piece);
        stage.Icon(icon, x + 4, y + 9, Side);

        var left = x + Side + 18;
        var baseline = y + 25;
        var room = end - left;
        stage.Write(stage.Fit(name, Style.Status, room), Style.Status, Ink.Dark, left, baseline);
        if (piece.Kind == PieceKind.Unknown)
        {
            baseline += Line;
            stage.Write("Not found in the game", Style.Detail, Ink.Warning, left, baseline);
        }
        else if (this.Belongings != null)
        {
            var (having, where) = this.Owned(piece);
            stage.Part(MarkOf(having), left - 1, baseline + 5);
            foreach (var line in stage.Wrap(where, Style.Detail, room - 30))
            {
                baseline += Line;
                stage.Write(line, Style.Detail, ColourOf(having), left + 29, baseline);
            }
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
