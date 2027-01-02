using System;
using System.Collections.Generic;
using System.Linq;
using TailorsErrands.Looks;

namespace TailorsErrands.Pages;

/// <summary>How a look is called, and the search through all of them.</summary>
public sealed class LookWords(PieceFacts pieces)
{
    /// <summary>What the player searches for.</summary>
    public string Search = string.Empty;

    public static string TitleOf(Look look) => look.Title.Length > 0 ? look.Title : $"Look of {look.Added.ToLocalTime():g}";

    public static string AuthorOf(Look look) => look.Own ? "Made by you" : look.Author.Length > 0 ? look.Author : look.Link.Length > 0 ? "Unknown author" : "From a friend";

    /// <summary>Everything about a look in a few lines, for a tooltip.</summary>
    public string About(Look look)
    {
        var (all, have, ready) = pieces.Count(look);
        var author = AuthorOf(look);
        var owned = pieces.Belongings == null ? "" : have == all ? "\nYou have every piece." : $"\nYou have {have} of {all} pieces.";
        var by = look.Author.Length == 0 ? author : look.Own ? $"{author}, after a look by {look.Author}" : $"by {author}";
        return $"{TitleOf(look)}\n{by}{owned}{(ready > 0 ? $"\n{ready} can go on a glamour plate right away." : "")}";
    }

    public static string Hint(int looks) => looks < 2 ? "Search by name, author or piece" : $"Search your {looks} looks by name, author or piece";

    /// <summary>The looks that have the words of the search in their name, their author or a piece.</summary>
    public IEnumerable<Look> Find(IEnumerable<Look> looks)
    {
        var text = this.Search.Trim();
        return text.Length == 0 ? looks : looks.Where(look => Has(look.Title) || Has(look.Author) || look.Kept().Any(piece => Has(piece.Name) || Has(pieces.Shown(piece).Name)));

        bool Has(string where) => where.Contains(text, StringComparison.OrdinalIgnoreCase);
    }
}
