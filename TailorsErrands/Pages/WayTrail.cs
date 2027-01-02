using System;
using System.Collections.Generic;
using System.Linq;
using TailorsErrands.Looks;
using TailorsErrands.Owned;
using TailorsErrands.Ways;

namespace TailorsErrands.Pages;

/// <summary>The page about how to get a piece: what it is about, and everything else the player went on to from there.</summary>
public sealed class WayTrail(PieceFacts pieces, WayBook book, EnglishNames names)
{
    private readonly List<uint> trail = []; // items the player went on to from the piece, such as the coffer it comes in
    private int start; // how many of them were there when the page opened
    private Look? open;
    private LookPiece? piece;
    private List<uint> alike = [];
    private (uint Item, int Dyes, Belongings? With, bool Ready) alikeFor;

    /// <summary>The piece of the look.</summary>
    public LookPiece Piece => this.piece!;

    /// <summary>The page is about the piece, and not about something it comes in.</summary>
    public bool IsPiece => this.trail.Count == 0 || this.trail[^1] == pieces.ItemOf(this.Piece.Kind, this.Piece.Id);

    /// <summary>The way back leads to the look.</summary>
    public bool IsStart => this.trail.Count <= this.start;

    /// <summary>What the page is about.</summary>
    public uint Item => this.trail.Count > 0 ? this.trail[^1] : pieces.ItemOf(this.Piece.Kind, this.Piece.Id);

    public (string Name, uint Icon) Shown => this.IsPiece ? pieces.Shown(this.Piece) : pieces.Shown(PieceKind.Gear, this.Item);

    /// <summary>Whether the player has what the page is about. Null while that is not known.</summary>
    public State? State => (this.IsPiece ? pieces.Find(this.Piece) : pieces.Find(PieceKind.Gear, this.Item)) is { } known
        ? new State(PieceFacts.MarkOf(known.Having), known.Having == Having.Missing ? "You do not have it" : known.Where, PieceFacts.ToneOf(known.Having)) : null;

    /// <summary>The player has another piece that looks the same, which is easier than any way.</summary>
    public bool OwnsLike => this.IsPiece && pieces.OwnedLike(this.Piece) != 0 && pieces.Find(this.Piece) is { Having: Having.Missing };

    /// <summary>More about it in a sentence, or empty.</summary>
    public string About
    {
        get
        {
            if (!this.IsPiece)
                return book.Finder!.About(this.Item) is { Length: > 0 } about ? $"\"{about}\"" : string.Empty;
            return this.Piece.Kind != PieceKind.Gear && this.Item != 0 && pieces.Shown(PieceKind.Gear, this.Item).Name is var unlock && !unlock.Equals(this.Shown.Name, StringComparison.OrdinalIgnoreCase)
                ? $"You unlock it with the item \"{unlock}\"." : string.Empty;
        }
    }

    /// <summary>Pieces that look the same, those the player has first.</summary>
    public IReadOnlyList<uint> Alike
    {
        get
        {
            // Sorting them takes the ways to all of them, so it is not done in every frame.
            var dyes = PieceFacts.DyesOf(this.Piece);
            var wanted = (this.Piece.Kind == PieceKind.Gear ? this.Piece.Id : 0, dyes, pieces.Belongings, book.Finder != null);
            if (this.alikeFor == wanted)
                return this.alike;
            this.alikeFor = wanted;
            return this.alike = book.Finder == null || wanted.Item1 == 0 ? [] :
            [
                .. book.Finder.LikeIt(this.Piece.Id).Where(pieces.Fits)
                    .OrderByDescending(other => PieceFacts.ChannelsOf(other) >= dyes)
                    .ThenByDescending(other => pieces.Find(PieceKind.Gear, other)?.Having ?? Having.Missing)
                    .ThenBy(other => book.Of(other) is [var best, ..] ? (best.Prospect, best.Minutes) : ((Prospect)int.MaxValue, 0)),
            ];
        }
    }

    public bool IsOpen(Look look) => this.open == look && look.Kept().Contains(this.piece);

    /// <param name="item">Something else to start with, such as the coffer the piece comes in. The way back still leads to the look, because that is where the player was.</param>
    public void Open(Look look, LookPiece piece, uint item = 0)
    {
        (this.open, this.piece) = (look, piece);
        this.trail.Clear();
        if (item != 0 && item != pieces.ItemOf(piece.Kind, piece.Id))
            this.trail.Add(item);
        this.start = this.trail.Count;
        var ways = book.Of(pieces.ItemOf(piece.Kind, piece.Id)).Select(option => $"{option.Way.Short} ({option.Reach})");
        Plugin.Log.Information("How to get {Piece}: {Ways}", piece.Name, string.Join("; ", ways));
    }

    /// <summary>To the page about something else, or back to it if the player was there already. Otherwise two things that lead to each other would make a way back without an end.</summary>
    public void GoOn(uint item)
    {
        var at = this.trail.IndexOf(item);
        if (at >= 0)
            this.trail.RemoveRange(at + 1, this.trail.Count - at - 1);
        else if (this.start == 0 && item == pieces.ItemOf(this.Piece.Kind, this.Piece.Id))
            this.trail.Clear();
        else
            this.trail.Add(item);
    }

    /// <summary>To what the player came from, or to the look.</summary>
    public void Back()
    {
        if (this.IsStart)
            this.open = null;
        else
            this.trail.RemoveAt(this.trail.Count - 1);
    }

    /// <summary>Puts another piece into the look. The dyes stay as they are.</summary>
    public void Use(uint item)
    {
        (this.Piece.Id, this.Piece.Name) = (item, names.Of(PieceKind.Gear, item));
        this.open = null; // back to the look, where it is now
    }

    /// <summary>What is wrong with another piece that looks the same. Empty if nothing is.</summary>
    public string LackOf(uint other)
    {
        var channels = PieceFacts.ChannelsOf(other);
        return channels >= PieceFacts.DyesOf(this.Piece) ? string.Empty : channels == 0 ? "Can not be dyed" : "Takes only one dye";
    }

    /// <summary>The same as a way for somebody who did something else instead, one condition each.</summary>
    public static List<string> InsteadOf(Option option) => option.Reach != Reach.Locked ? []
        : [.. option.Others.Select(other => string.Join(", ", other.Needs.Except(option.Way.Needs).Select(need => need.Missing))).Where(words => words.Length > 0).Distinct()];
}
