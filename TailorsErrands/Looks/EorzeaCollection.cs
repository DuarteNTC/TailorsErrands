using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TailorsErrands.Looks;

/// <summary>The link of a glamour on Eorzea Collection.</summary>
public readonly record struct LookLink(long Id, string Slug)
{
    private const string Site = "https://ffxiv.eorzeacollection.com";

    public string Page => this.Slug.Length > 0 ? $"{Site}/glamour/{this.Id}/{this.Slug}" : $"{Site}/glamour/{this.Id}";

    /// <summary>The same glamour as JSON.</summary>
    public string Data => $"{Site}/api/glamour/{this.Id}";
}

/// <summary>Reads Eorzea Collection links and pages. Uses nothing from the game, so tools/Checks can test it.</summary>
public static partial class EorzeaCollection
{
    private const string DyeMarks = "⬤◯●○";

    private static readonly string[] SectionsAfterGear = ["Inspired by", "Creator", "About this glamour", "Featured in Album", "Intended for"];

    /// <summary>The link in a text that is nothing but a link, or null.</summary>
    public static LookLink? ReadLink(string text)
    {
        var match = LinkPattern().Match(text.Trim());
        return match.Success && long.TryParse(match.Groups[1].Value, out var id) ? new LookLink(id, match.Groups[2].Value) : null;
    }

    /// <summary>Whether a copied page can be the one behind this link. A link without a title fits every page.</summary>
    public static bool Fits(LookLink link, LookPage page)
    {
        var slug = Letters(Uri.UnescapeDataString(link.Slug));
        var title = Letters(page.Title);
        return slug.Length == 0 || title.Length == 0 || slug == title;

        static string Letters(string text) => string.Concat(text.Where(char.IsAsciiLetterOrDigit)).ToLowerInvariant();
    }

    /// <summary>Reads what the site answers for <see cref="LookLink.Data"/>. Null if it is not a glamour.</summary>
    public static LookPage? ReadData(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("gear", out var gear) || gear.ValueKind != JsonValueKind.Object)
                return null;

            var pieces = new List<PagePiece>();
            foreach (var slot in gear.EnumerateObject())
            {
                var name = Text(slot.Value, "name");
                if (name.Length > 0)
                    pieces.Add(new PagePiece(slot.Name.Replace('_', ' '), name, Dyes(slot.Value)));
            }

            return pieces.Count == 0 ? null : new LookPage(Text(root, "name"), Text(root, "character"), pieces);
        }
        catch (JsonException)
        {
            return null;
        }

        static string Text(JsonElement parent, string property)
            => parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()!.Trim()
                : string.Empty;

        // "jet-black,none", one for each channel.
        static List<string> Dyes(JsonElement piece)
        {
            var dyes = Text(piece, "dyes");
            return dyes.Length == 0 ? [] : dyes.Split(',').Select(DyeName).ToList();
        }
    }

    /// <summary>Reads a glamour page copied in the browser with Ctrl+A and Ctrl+C. Null if there is no gear in it.</summary>
    public static LookPage? ReadCopiedPage(string text)
    {
        // Some programs turn links into Markdown: "[Brioso Gilet](https://...)".
        var lines = text.Split('\n').Select(line => MarkdownLink().Replace(line.Trim(), "$1").Trim()).Where(line => line.Length > 0).ToList();
        var gear = lines.FindIndex(line => Same(line, "Equipment"));
        if (gear < 0)
            return null;

        // Each piece is a slot in capitals, the name of the item, and a line for each dye: "HEAD", "Kasa", "⬤ Jet Black".
        var pieces = new List<PagePiece>();
        string? slot = null;
        var name = string.Empty;
        var dyes = new List<string>();
        foreach (var line in lines.Skip(gear + 1).TakeWhile(line => !SectionsAfterGear.Any(section => Same(line, section))))
        {
            if (line.Contains('—'))
                continue; // a heading like "— Accessories —"

            if (DyeMarks.Contains(line[0]))
            {
                // Both dyes can be on one line.
                dyes.AddRange(line.Split(DyeMarks.ToCharArray(), StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(DyeName));
            }
            else if (SlotPattern().IsMatch(line))
            {
                Finish();
                slot = line;
            }
            else if (name.Length == 0)
            {
                name = line; // what follows is the text of buttons
            }
        }

        Finish();
        return pieces.Count == 0 ? null : new LookPage(Title(), Author(), pieces);

        void Finish()
        {
            if (slot != null && name.Length > 0)
                pieces.Add(new PagePiece(slot, name, dyes));
            slot = null;
            name = string.Empty;
            dyes = [];
        }

        // The title is above the number of likes, and that is above the tags. Captions of pictures can be in between.
        string Title()
        {
            var tags = lines.FindIndex(line => line.StartsWith("Tags:", StringComparison.OrdinalIgnoreCase) || Same(line, "Submitted on:"));
            if (tags < 1)
                return string.Empty;
            var likes = lines.FindLastIndex(tags - 1, line => line.All(char.IsAsciiDigit));
            return likes > 0 ? lines[likes - 1] : likes < 0 ? lines[tags - 1] : string.Empty;
        }

        // "Name from «World»"
        string Author()
        {
            var creator = lines.FindIndex(line => Same(line, "Creator"));
            return creator < 0 || creator + 1 >= lines.Count ? string.Empty : lines[creator + 1].Split(" from «")[0].Trim();
        }
    }

    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    /// <summary>The name of a dye, or empty for the words that stand for none.</summary>
    internal static string DyeName(string dye)
    {
        dye = dye.Trim();
        return Same(dye, "none") || Same(dye, "undyed") ? string.Empty : dye;
    }

    [GeneratedRegex(@"^(?:https?://)?ffxiv\.eorzeacollection\.com/glamour/(\d+)(?:/([^\s/?#""<>]*))?[/?#]?\S*$", RegexOptions.IgnoreCase)]
    private static partial Regex LinkPattern();

    [GeneratedRegex(@"\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex MarkdownLink();

    [GeneratedRegex("^[A-Z][A-Z ]+$")]
    private static partial Regex SlotPattern();
}
