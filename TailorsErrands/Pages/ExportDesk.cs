using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Bindings.ImGui;
using TailorsErrands.Looks;

namespace TailorsErrands.Pages;

/// <summary>Gives a look to others: as text for a friend, and line by line for Eorzea Collection, which has no way for a program to hand something in.</summary>
/// <param name="dyeName">The English name of a row in the Stain sheet.</param>
public sealed class ExportDesk(Func<uint, string> dyeName)
{
    public const string ForFriend = "text";

    // The order and the words of the site.
    private static readonly (Spot Spot, string Name)[] Places =
    [
        (Spot.Head, "Head"), (Spot.Body, "Body"), (Spot.Hands, "Hands"), (Spot.Legs, "Legs"), (Spot.Feet, "Feet"), (Spot.MainHand, "Weapon"), (Spot.OffHand, "Offhand"),
        (Spot.Ears, "Earrings"), (Spot.Neck, "Necklace"), (Spot.Wrists, "Bracelets"), (Spot.LeftRing, "Left ring"), (Spot.RightRing, "Right ring"),
        (Spot.FashionAccessory, "Fashion"), (Spot.Facewear, "Facewear"),
    ];

    private readonly HashSet<string> copied = []; // what the player took already, to keep track while filling the form
    private Look? open;

    /// <summary>One line of the form.</summary>
    /// <param name="Key">There can be several with the same label.</param>
    public readonly record struct Line(string Label, string Key, string Words, IReadOnlyList<(string Key, string Name)> Dyes);

    public bool IsOpen(Look look) => this.open == look;

    public void Open(Look look)
    {
        this.open = look;
        this.copied.Clear();
    }

    public void Close() => this.open = null;

    public void CopyText(Look look) => this.Copy(ForFriend, LookText.Write(LookWords.TitleOf(look), look.Own ? string.Empty : look.Author, look.Kept(), dyeName));

    public void Copy(string key, string words)
    {
        ImGui.SetClipboardText(words);
        this.copied.Add(key);
    }

    public bool IsCopied(string key) => this.copied.Contains(key);

    public IEnumerable<Line> LinesFor(Look look)
    {
        yield return new Line("Name", "title", LookWords.TitleOf(look), []);
        if (look.Own && look.Author.Length > 0)
            yield return new Line("Inspired by", "author", look.Author, []);
        var pieces = Spots.Of(look.Kept()).ToList();
        foreach (var (spot, name) in Places)
        {
            foreach (var (piece, _) in pieces.Where(piece => piece.Spot == spot))
                yield return new Line(name, name, piece.Name, piece.Dyes.Any(dye => dye != 0) ? [.. piece.Dyes.Select((dye, channel) => ($"{name} {channel}", dye == 0 ? "Undyed" : dyeName(dye)))] : []);
        }

        foreach (var (piece, i) in pieces.Where(piece => piece.Spot == null).Select((piece, i) => (piece.Piece, i)))
            yield return new Line("Other", $"other {i}", piece.Name, []);
    }
}
