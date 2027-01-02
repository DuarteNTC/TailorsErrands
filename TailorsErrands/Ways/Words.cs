using System;
using System.Globalization;
using System.Text.RegularExpressions;
using Lumina.Data;
using Lumina.Excel.Sheets;
using Lumina.Text.ReadOnly;

namespace TailorsErrands.Ways;

/// <summary>Brings names from the game's sheets into the form the game shows them in.</summary>
internal sealed partial class Words(Language language)
{
    /// <summary>Without the symbols that are in front of some names, such as those of quests that can be done again.</summary>
    public static string Clean(ReadOnlySeString text) => Symbol().Replace(text.ToString(), string.Empty).Trim();

    /// <summary>Of a person or a monster. The sheets have them the way they stand inside of a sentence.</summary>
    public string Name(ReadOnlySeString text)
    {
        var name = GrammarMark().Replace(Clean(text), string.Empty);
        return language == Language.English ? InTitleCase(name) : First(name);
    }

    /// <summary>One duty of a kind: the sheet has "Dungeons".</summary>
    public string One(ReadOnlySeString kind) => language == Language.English ? kind.ToString().TrimEnd('s') : kind.ToString();

    /// <summary>The name of an event, from the one its quests have together: "Moonfire Faire Events".</summary>
    public string Event(ReadOnlySeString quests) => language == Language.English ? QuestsOf().Replace(quests.ToString(), string.Empty) : quests.ToString();

    /// <summary>For something that starts in lower case, such as "the Vault".</summary>
    public static string First(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>An amount of an item: "345 Allagan Tomestones of Poetics".</summary>
    public string Amount(Item item, uint count)
    {
        var name = count > 1 && language == Language.English && item.Plural.ByteLength > 0 ? InTitleCase(item.Plural.ToString()) : Clean(item.Name);
        return count == 1 ? name : $"{Number(count)} {name}";
    }

    public static string Gil(uint count) => $"{Number(count)} gil";

    public static string Number(uint count) => count.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>How long it has been.</summary>
    /// <param name="time">UTC</param>
    public static string Ago(DateTime time) => (DateTime.UtcNow - time) switch
    {
        { TotalMinutes: < 2 } => "just now",
        { TotalHours: < 1 } passed => $"{passed.TotalMinutes:0} minutes ago",
        { TotalHours: < 2 } => "an hour ago",
        { TotalDays: < 1 } passed => $"{(int)passed.TotalHours} hours ago",
        { TotalDays: < 2 } => "yesterday",
        var passed => $"{(int)passed.TotalDays} days ago",
    };

    /// <param name="chance">In percent.</param>
    public static string Chance(float chance) => chance >= 99.5f ? "Always" : string.Create(CultureInfo.InvariantCulture, $"Chance about {(chance >= 1 ? $"{chance:0}" : $"{chance:0.##}")}%");

    private static string InTitleCase(string text)
        => First(NotCapital().Replace(CultureInfo.InvariantCulture.TextInfo.ToTitleCase(text), match => match.Value.ToLowerInvariant()));

    [GeneratedRegex(@"[\uE000-\uF8FF]")]
    private static partial Regex Symbol();

    // German names have marks for endings that depend on the sentence.
    [GeneratedRegex(@"\[\w\]")]
    private static partial Regex GrammarMark();

    [GeneratedRegex(" (Events|Quests)$")]
    private static partial Regex QuestsOf();

    // Small words, and the letters after a number such as "3rd".
    [GeneratedRegex(@"(?<=\s)(Of|The|And|In|To|For|With|From|On|At|A|An)(?=\s)|(?<=\d)[A-Z]")]
    private static partial Regex NotCapital();
}
