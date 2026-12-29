using System.Collections.Generic;

namespace TailorsErrands.Looks;

/// <summary>One piece as the page lists it, all by name. An empty dye is an undyed channel.</summary>
public sealed record PagePiece(string Slot, string Name, IReadOnlyList<string> Dyes);

/// <summary>A look as read from its page, before anything is matched to the game.</summary>
public sealed record LookPage(string Title, string Author, IReadOnlyList<PagePiece> Pieces);
