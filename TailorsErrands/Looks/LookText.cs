using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace TailorsErrands.Looks;

/// <summary>
/// A look as text, to give to a friend: its title, who made it, and a line for each piece such as "Body: Brioso Gilet, Undyed, Snow White". All names are in
/// English, so it does not matter in which language somebody plays. No piece and no dye has a comma in its name, tools/Checks tests it.
/// </summary>
public static partial class LookText
{
    private const string Undyed = "Undyed";
    private const string By = "by ";

    /// <param name="dyeName">The English name of a row in the Stain sheet.</param>
    public static string Write(string title, string author, IEnumerable<LookPiece> pieces, Func<uint, string> dyeName)
    {
        var lines = Spots.Of(pieces).Select(placed =>
        {
            var (piece, spot) = placed;
            IEnumerable<string> dyes = piece.Dyes.Any(dye => dye != 0) ? piece.Dyes.Select(dye => dye == 0 ? Undyed : dyeName(dye).Trim()) : [];
            return $"{(spot is { } there ? Spots.NameOf(there) : "Other")}: {string.Join(", ", dyes.Prepend(piece.Name))}";
        });
        return string.Join("\n", ((IEnumerable<string>)[title, author.Length > 0 ? By + author : string.Empty]).Where(line => line.Length > 0).Concat(lines));
    }

    /// <summary>Null if the text is something else.</summary>
    public static LookPage? Read(string text)
    {
        var lines = text.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).ToList();
        var pieces = new List<PagePiece>();
        var heading = new List<string>();
        foreach (var line in lines)
        {
            if (PiecePattern().Match(line) is { Success: true } match)
            {
                var words = match.Groups[2].Value.Split(',', StringSplitOptions.TrimEntries);
                pieces.Add(new PagePiece(match.Groups[1].Value, words[0], [.. words.Skip(1).Select(EorzeaCollection.DyeName)]));
            }
            else if (pieces.Count == 0)
            {
                heading.Add(line);
            }
        }

        if (pieces.Count == 0)
            return null;
        var author = heading.Skip(1).FirstOrDefault(line => line.StartsWith(By, StringComparison.OrdinalIgnoreCase));
        return new LookPage(heading.FirstOrDefault(string.Empty), author?[By.Length..].Trim() ?? string.Empty, pieces);
    }

    [GeneratedRegex(@"^(?:[-*•]\s*)?(Main hand|Off hand|Head|Body|Hands|Legs|Feet|Ears|Neck|Wrists|Right ring|Left ring|Facewear|Fashion accessory|Other)\s*:\s*(\S.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex PiecePattern();
}
