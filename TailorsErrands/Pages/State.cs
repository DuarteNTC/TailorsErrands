namespace TailorsErrands.Pages;

/// <summary>The small marks in front of what is done, missing or not known yet. Each design has a picture for them.</summary>
public enum Mark
{
    /// <summary>An icon of the game instead.</summary>
    None,
    Good,
    Missing,
    Old,
    Wait,

    /// <summary>The character has it, but not where it can go on a glamour plate.</summary>
    Elsewhere,
}

/// <summary>How a few words are meant. Each design has a colour for it.</summary>
public enum Tone
{
    Plain,
    Soft,
    Good,
    Warning,
}

/// <summary>What stands in front of a few words: one of the marks, or else an icon of the game.</summary>
/// <param name="IsItem">The icon is the picture of an item, not a symbol.</param>
public readonly record struct Sign(Mark Mark, uint Icon = 0, bool IsItem = false);

/// <summary>A few words about how something stands.</summary>
public readonly record struct State(Sign Sign, string Words, Tone Tone);
