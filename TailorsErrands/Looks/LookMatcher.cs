using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Lumina.Excel.Sheets;

namespace TailorsErrands.Looks;

/// <summary>Finds the pieces of a page in the game data. Needs the English sheets, because the site is in English.</summary>
public sealed class LookMatcher
{
    private readonly Dictionary<string, List<(uint Id, Slot Slot)>> gear = [];
    private readonly Dictionary<string, uint> facewear = [];
    private readonly Dictionary<string, uint> accessories = [];
    private readonly Dictionary<string, uint> dyes = [];

    public LookMatcher(IEnumerable<Item> items, IEnumerable<Glasses> glasses, IEnumerable<Ornament> ornaments, IEnumerable<Stain> stains)
    {
        foreach (var item in items)
        {
            if (item.EquipSlotCategory.RowId == 0 || SlotOf(item) is not { } slot || Key(item.Name.ToString()) is not { Length: > 0 } key)
                continue;
            if (!this.gear.TryGetValue(key, out var same))
                this.gear[key] = same = [];
            same.Add((item.RowId, slot));
        }

        Fill(this.facewear, glasses.Select(row => (row.RowId, row.Name.ToString())));
        Fill(this.accessories, ornaments.Select(row => (row.RowId, row.Singular.ToString())));
        Fill(this.dyes, stains.Select(row => (row.RowId, row.Name.ToString())));

        static void Fill(Dictionary<string, uint> target, IEnumerable<(uint Id, string Name)> rows)
        {
            foreach (var (id, name) in rows)
            {
                if (id != 0 && Key(name) is { Length: > 0 } key)
                    target.TryAdd(key, id);
            }
        }
    }

    /// <summary>Names of gear that several items share, with their rows.</summary>
    public IEnumerable<(string Key, List<(uint Id, Slot Slot)> Items)> SharedNames
        => this.gear.Where(entry => entry.Value.Count > 1).Select(entry => (entry.Key, entry.Value));

    public Look Match(LookPage page, string link, DateTime now) => new()
    {
        Title = page.Title,
        Author = page.Author,
        Link = link,
        Added = now,
        Pieces = page.Pieces.Select(this.Match).OrderBy(piece => piece.Slot).ToList(),
    };

    private LookPiece Match(PagePiece piece)
    {
        var result = new LookPiece { Name = piece.Name, LeftHand = Key(piece.Slot) == "leftring" };
        foreach (var dye in piece.Dyes)
        {
            var id = 0u;
            if (dye.Length > 0 && !this.dyes.TryGetValue(Key(dye), out id))
                result.UnknownDyes.Add(dye);
            result.Dyes.Add(id);
        }

        // Some spectacles exist as headgear, as facewear and as an accessory under one name. The slot on the page decides.
        var key = Key(piece.Name);
        var wanted = SlotNamed(piece.Slot);
        var isGear = this.gear.TryGetValue(key, out var items);
        if (this.facewear.TryGetValue(key, out var glasses) && (wanted == Slot.Facewear || (!isGear && wanted != Slot.FashionAccessory)))
        {
            (result.Kind, result.Id, result.Slot) = (PieceKind.Facewear, glasses, Slot.Facewear);
        }
        else if (this.accessories.TryGetValue(key, out var ornament) && (wanted == Slot.FashionAccessory || !isGear))
        {
            (result.Kind, result.Id, result.Slot) = (PieceKind.FashionAccessory, ornament, Slot.FashionAccessory);
        }
        else if (isGear)
        {
            var item = items!.FirstOrDefault(candidate => candidate.Slot == wanted, items![0]);
            (result.Kind, result.Id, result.Slot) = (PieceKind.Gear, item.Id, item.Slot);
        }

        return result;
    }

    /// <summary>A name without anything that can be written in two ways: capitals, accents, apostrophes, hyphens and kinds of spaces.</summary>
    internal static string Key(string name)
    {
        var key = new StringBuilder(name.Length);
        foreach (var letter in name.Normalize(NormalizationForm.FormD))
        {
            if (letter == '+' || (char.IsLetterOrDigit(letter) && CharUnicodeInfo.GetUnicodeCategory(letter) != UnicodeCategory.NonSpacingMark))
                key.Append(char.ToLowerInvariant(letter));
        }

        return key.ToString();
    }

    /// <summary>Where gear is worn. Null for soul crystals and belts.</summary>
    internal static Slot? SlotOf(Item item)
    {
        var slots = item.EquipSlotCategory.Value;
        return slots switch
        {
            { MainHand: 1 } => Slot.MainHand,
            { OffHand: 1 } => Slot.OffHand,
            { Body: 1 } => Slot.Body, // before the others: a robe can also cover head, hands, legs or feet
            { Head: 1 } => Slot.Head,
            { Gloves: 1 } => Slot.Hands,
            { Legs: 1 } => Slot.Legs,
            { Feet: 1 } => Slot.Feet,
            { Ears: 1 } => Slot.Ears,
            { Neck: 1 } => Slot.Neck,
            { Wrists: 1 } => Slot.Wrists,
            { FingerL: 1 } or { FingerR: 1 } => Slot.Ring,
            _ => null,
        };
    }

    private static Slot SlotNamed(string name) => Key(name) switch
    {
        "weapon" or "mainhand" => Slot.MainHand,
        "offhand" or "shield" => Slot.OffHand,
        "head" => Slot.Head,
        "body" => Slot.Body,
        "hands" => Slot.Hands,
        "legs" => Slot.Legs,
        "feet" => Slot.Feet,
        "earrings" or "ears" => Slot.Ears,
        "necklace" or "neck" => Slot.Neck,
        "bracelets" or "wrists" => Slot.Wrists,
        "ring" or "leftring" or "rightring" => Slot.Ring,
        "facewear" or "glasses" => Slot.Facewear,
        "fashion" or "fashionaccessory" => Slot.FashionAccessory,
        _ => Slot.Unknown,
    };
}
