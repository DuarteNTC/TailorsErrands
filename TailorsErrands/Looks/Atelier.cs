using System;
using System.Collections.Generic;
using System.Linq;

namespace TailorsErrands.Looks;

/// <summary>A piece somebody has on: its place, what it is, and its dyes.</summary>
public readonly record struct WornPiece(Spot Spot, PieceKind Kind, uint Id, uint FirstDye, uint SecondDye);

/// <summary>Where the player makes looks of their own, piece by piece. Knows nothing about the window.</summary>
/// <param name="nameOf">The English name of a piece, which is what looks are saved with.</param>
public sealed class Atelier(Func<PieceKind, uint, string> nameOf)
{
    private readonly Stack<List<LookPiece>> before = [];

    /// <summary>Everything there is to wear, once it was read.</summary>
    public Wardrobe? Wardrobe { get; set; }

    /// <summary>What is being made. It is never one from somewhere else, but it can be a copy of one.</summary>
    public Look Look { get; private set; } = New();

    /// <summary>The look from somewhere else that this is still an exact copy of. Null once something was changed.</summary>
    public Look? CopyOf { get; private set; }

    /// <summary>The look with other pieces than before.</summary>
    public event Action<Look>? Changed;

    public bool CanUndo => this.before.Count > 0;

    /// <summary>Begins a new look with nothing on.</summary>
    public void Begin() => this.Take(New());

    /// <summary>Goes on with a look. One from somewhere else stays as it is: then a copy is changed.</summary>
    public void Open(Look look)
    {
        if (look == this.Look || look == this.CopyOf)
            return;
        this.Take(look.Own ? look : new Look { Title = look.Title, Author = look.Author, Own = true, Added = DateTime.UtcNow, Pieces = [.. look.Kept().Select(piece => With(piece))] });
        this.CopyOf = look.Own ? null : look;
    }

    public LookPiece? At(Spot spot) => Spots.Of(this.Look.Kept()).FirstOrDefault(placed => placed.Spot == spot).Piece;

    /// <summary>Puts a piece on, or takes it off if it is on already. It gets the dyes of the piece before it, so that several can be tried in the same colours.</summary>
    /// <returns>What had to go because it is covered now.</returns>
    public IReadOnlyList<LookPiece> Wear(Spot spot, Garment garment)
    {
        var there = this.At(spot);
        if (there?.Kind == garment.Kind && there.Id == garment.Id)
        {
            this.TakeOff(spot);
            return [];
        }

        var covered = this.Look.Kept().Where(piece => piece != there && this.Excludes(garment, piece)).ToList();
        var dyes = Enumerable.Range(0, garment.Channels).Select(channel => there?.Dyes.ElementAtOrDefault(channel) ?? 0);
        // Nothing of the same kind waits among the removed ones, or putting it back would make two of them.
        var others = this.Look.Pieces.Except(covered).Where(piece => piece != there && !(piece.Removed && piece.Slot == garment.Slot));
        this.Change([.. others, this.Make(spot, garment, dyes)]);
        return covered;
    }

    public void TakeOff(Spot spot)
    {
        if (this.At(spot) is { } there)
            this.Change(this.Look.Pieces.Where(piece => piece != there));
    }

    /// <param name="dye">Row in the Stain sheet, 0 takes the colour off.</param>
    public void Dye(Spot spot, int channel, uint dye)
    {
        if (this.At(spot) is not { } there || channel >= this.ChannelsOf(there) || there.Dyes.ElementAtOrDefault(channel) == dye)
            return;
        var dyes = Enumerable.Range(0, this.ChannelsOf(there)).Select(at => at == channel ? dye : there.Dyes.ElementAtOrDefault(at)).ToList();
        this.Change(this.Look.Pieces.Select(piece => piece == there ? With(piece, dyes) : piece));
    }

    /// <summary>Puts on what somebody wears, instead of what the look had.</summary>
    public void Copy(IEnumerable<WornPiece> worn)
    {
        var pieces = new List<LookPiece>();
        foreach (var piece in worn)
        {
            if (this.Wardrobe?.Find(piece.Kind, piece.Id) is { } garment)
                pieces.Add(this.Make(piece.Spot, garment, new[] { piece.FirstDye, piece.SecondDye }.Take(garment.Channels)));
        }

        if (pieces.Count > 0)
            this.Change(pieces);
    }

    public void Undo()
    {
        if (!this.before.TryPop(out var pieces))
            return;
        this.Look.Pieces = pieces;
        this.Changed?.Invoke(this.Look);
    }

    public int ChannelsOf(LookPiece piece) => this.Wardrobe?.Find(piece.Kind, piece.Id)?.Channels ?? piece.Dyes.Count;

    private static Look New() => new() { Own = true, Added = DateTime.UtcNow };

    /// <summary>A copy. Pieces are not changed in place, so that a step back finds them the way they were.</summary>
    private static LookPiece With(LookPiece piece, List<uint>? dyes = null) => new()
    {
        Kind = piece.Kind,
        Slot = piece.Slot,
        Id = piece.Id,
        Name = piece.Name,
        Dyes = dyes ?? [.. piece.Dyes],
        UnknownDyes = dyes == null ? [.. piece.UnknownDyes] : [],
        LeftHand = piece.LeftHand,
        Removed = piece.Removed,
    };

    private LookPiece Make(Spot spot, Garment garment, IEnumerable<uint> dyes) => new()
    {
        Kind = garment.Kind,
        Slot = garment.Slot,
        Id = garment.Id,
        Name = nameOf(garment.Kind, garment.Id),
        Dyes = [.. dyes],
        LeftHand = spot == Spot.LeftRing,
    };

    private bool Excludes(Garment garment, LookPiece piece) => this.Wardrobe?.Find(piece.Kind, piece.Id) is { } other && this.Wardrobe.Exclude(garment, other);

    private void Take(Look look)
    {
        foreach (var (piece, spot) in Spots.Of(look.Kept()).ToList())
            piece.LeftHand = spot == Spot.LeftRing; // from here on each ring says it, or one would change hands when the other goes
        this.Look = look;
        this.CopyOf = null;
        this.before.Clear();
    }

    private void Change(IEnumerable<LookPiece> pieces)
    {
        var next = pieces.OrderBy(piece => piece.Slot).ThenBy(piece => piece.LeftHand).ToList();
        this.before.Push(this.Look.Pieces);
        this.CopyOf = null;
        this.Look.Pieces = next;
        this.Changed?.Invoke(this.Look);
    }
}
