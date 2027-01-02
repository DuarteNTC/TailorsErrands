using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Lumina.Excel.Sheets;
using TailorsErrands.Errands;
using TailorsErrands.Looks;
using TailorsErrands.Owned;
using TailorsErrands.Plates;
using TailorsErrands.Ways;

namespace TailorsErrands.Pages;

/// <summary>Everything about the pieces of a look: names, icons, tags, dyes, whether the player has them, and the best way to get those that are missing.</summary>
public sealed class PieceFacts(Func<ItemTags> createTags, WayBook book)
{
    /// <summary>For a piece the character can not wear.</summary>
    public const string ForOthers = "Not for your character's race or sex";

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
        Having.Ready => Mark.Good,
        Having.Missing => Mark.Missing,
        _ => Mark.Elsewhere,
    });

    /// <summary>For the words that say where a piece is.</summary>
    public static Tone ToneOf(Having having) => having switch
    {
        Having.Ready => Tone.Good,
        Having.Missing => Tone.Soft,
        _ => Tone.Plain,
    };

    public static Sign SignOf(Way way) => new(Mark.None, way.Icon, way.Container != 0);

    private (Having Having, string Where) Owned(LookPiece piece) => this.Owned(piece.Kind, piece.Id);

    private (Having Having, string Where) Owned(PieceKind kind, uint id)
        => this.Belongings!.Of(kind, id, this.ItemOf(kind, id));

    /// <summary>The best way to get something the player does not have, in a few words. Empty while it is not known.</summary>
    public string HowToGet(PieceKind kind, uint id) => this.Belongings == null || book.Finder == null ? string.Empty : this.StateOf(kind, id, 0).Words;

    /// <summary>Where a piece is, or how to get it.</summary>
    /// <param name="like">Another piece the player has that looks the same, or 0.</param>
    public State StateOf(PieceKind kind, uint id, uint like)
    {
        var (having, where) = this.Owned(kind, id);
        if (having > Having.Missing || (like == 0 && book.Finder == null))
            return new State(MarkOf(having), where, ToneOf(having));
        if (like != 0)
            return new State(MarkOf(Having.WithYou), $"You have {this.Shown(PieceKind.Gear, like).Name}, which looks the same", Tone.Plain);
        var item = this.ItemOf(kind, id);
        var options = book.Of(item);
        if (options.Count == 0)
            return new State(MarkOf(Having.Missing), book.Finder!.IsGone(item) ? "Nobody can get it any more" : "No known way to get it", Tone.Soft);
        if (options.Select(option => option.Way.Container).FirstOrDefault(container => container != 0 && this.Owned(PieceKind.Gear, container).Having > Having.Missing) is not 0 and var container)
            return new State(MarkOf(Having.WithYou), $"Comes in the {this.Shown(PieceKind.Gear, container).Name} you have", Tone.Plain);
        var best = options[0];
        if (best.Reach == Reach.Closed)
            return new State(MarkOf(Having.Missing), book.Judge!.ClosedBy(best.Way), Tone.Soft);
        var others = options.Count(option => option.Reach != Reach.Closed) - 1;
        var more = others switch { 0 => string.Empty, 1 => ", or\u00A01\u00A0other\u00A0way", _ => $", or\u00A0{others}\u00A0other\u00A0ways" }; // no new line inside of it
        return new State(SignOf(best.Way), book.InShort(best) + more, best.Reach == Reach.Open ? Tone.Plain : Tone.Soft);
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
