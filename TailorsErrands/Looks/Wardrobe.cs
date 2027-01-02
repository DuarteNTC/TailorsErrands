using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace TailorsErrands.Looks;

/// <summary>Something to wear.</summary>
/// <param name="Id">Row in the Item, Glasses or Ornament sheet, depending on the kind.</param>
/// <param name="Name">In the language of the game.</param>
/// <param name="Channels">How many dyes it takes.</param>
/// <param name="Level">The level it takes to wear it.</param>
/// <param name="Jobs">Row in ClassJobCategory.</param>
/// <param name="Wearers">Row in EquipRaceCategory.</param>
/// <param name="Shape">Row in EquipSlotCategory, which says what else it covers.</param>
/// <param name="Key">What a search looks at.</param>
public sealed record Garment(PieceKind Kind, uint Id, Slot Slot, string Name, uint Icon, byte Channels, byte Level, ushort ItemLevel, byte Jobs, byte Wearers, byte Shape, string Key);

/// <summary>Who wears it, with the game's numbers for race and sex.</summary>
public readonly record struct Wearer(byte Race, byte Sex);

public enum Sorting
{
    Newest,
    ItemLevel,
    Name,
}

/// <param name="Text">Words of the name, in any order.</param>
/// <param name="Job">Row in ClassJob, 0 for all.</param>
/// <param name="Dyeable">Only what takes a dye.</param>
public readonly record struct Wish(Slot Slot, string Text, uint Job, bool Dyeable, Sorting Sorting);

/// <summary>Everything in the game that can be worn as a glamour.</summary>
public sealed class Wardrobe
{
    /// <summary>What the game shows for spectacles that were accessories before there was facewear. They can not be used any more.</summary>
    private const ushort Retired = 786;

    private readonly Dictionary<Slot, List<Garment>> bySlot;
    private readonly Dictionary<(PieceKind Kind, uint Id), Garment> byId;
    private readonly Dictionary<byte, ulong> jobsOf = []; // each job is a bit
    private readonly Dictionary<ulong, string> namesOfJobs = [];
    private readonly Dictionary<byte, HashSet<Slot>> covers;
    private readonly Dictionary<byte, EquipRaceCategory> wearers;
    private readonly ulong everyJob;

    /// <param name="englishItems">So that a search finds English names too. The same as the items if the game is in English.</param>
    /// <param name="categories">The sheet ClassJobCategory. It has a column for each job, which is not known by the number of the job otherwise.</param>
    public Wardrobe(ExcelSheet<Item> items, ExcelSheet<Item> englishItems, ExcelSheet<Glasses> glasses, ExcelSheet<Ornament> ornaments, ExcelSheet<ClassJob> jobs,
        ExcelSheet<RawRow> categories, ExcelSheet<EquipSlotCategory> shapes, ExcelSheet<EquipRaceCategory> wearers)
    {
        var all = new List<Garment>();
        foreach (var item in items)
        {
            if (item.EquipSlotCategory.RowId == 0 || !item.IsGlamorous || LookMatcher.SlotOf(item) is not { } slot || item.Name.ByteLength == 0)
                continue;
            var name = item.Name.ToString();
            var english = items.Language == englishItems.Language ? name : englishItems.GetRowOrDefault(item.RowId)?.Name.ToString() ?? string.Empty;
            all.Add(new Garment(PieceKind.Gear, item.RowId, slot, name, item.Icon, item.DyeCount, item.LevelEquip, (ushort)item.LevelItem.RowId, (byte)item.ClassJobCategory.RowId,
                (byte)item.EquipRestriction.RowId, (byte)item.EquipSlotCategory.RowId, KeyOf(name, english)));
        }

        foreach (var pair in glasses)
        {
            if (pair.RowId != 0 && pair.Name.ByteLength > 0)
                all.Add(new Garment(PieceKind.Facewear, pair.RowId, Slot.Facewear, pair.Name.ToString(), (uint)pair.Icon, 0, 1, 0, 0, 0, 0, KeyOf(pair.Name.ToString(), string.Empty)));
        }

        foreach (var ornament in ornaments)
        {
            if (ornament.RowId != 0 && ornament.Singular.ByteLength > 0 && ornament.Icon is not (0 or Retired))
                all.Add(new Garment(PieceKind.FashionAccessory, ornament.RowId, Slot.FashionAccessory, ornament.Singular.ToString(), ornament.Icon, 0, 1, 0, 0, 0, 0, KeyOf(ornament.Singular.ToString(), string.Empty)));
        }

        this.bySlot = all.GroupBy(garment => garment.Slot).ToDictionary(group => group.Key, group => group.ToList());
        this.byId = all.ToDictionary(garment => (garment.Kind, garment.Id));
        this.wearers = wearers.ToDictionary(row => (byte)row.RowId);
        this.covers = shapes.ToDictionary(row => (byte)row.RowId, Covered);

        // Classes are left out, because everybody ends up with the job.
        this.Jobs = [.. jobs.Where(job => job.RowId != 0 && job.Abbreviation.ByteLength > 0 && (job.JobIndex > 0 || job.DohDolJobIndex >= 0)).OrderBy(job => job.UIPriority)
            .Select(job => (job.RowId, job.Abbreviation.ToString(), (job.UIPriority - 1) / 10))];
        this.everyJob = this.Jobs.Aggregate(0ul, (set, job) => set | (1ul << (int)job.Id));
        foreach (var category in categories)
        {
            var set = this.Jobs.Where(job => category.ReadBoolColumn((int)job.Id + 1)).Aggregate(0ul, (set, job) => set | (1ul << (int)job.Id));
            this.jobsOf[(byte)category.RowId] = set;
            if (set != 0)
                this.namesOfJobs.TryAdd(set, category.ReadStringColumn(0).ToString());
        }

        static string KeyOf(string name, string english) => LookMatcher.Key(name) is var key && name != english && english.Length > 0 ? $"{key} {LookMatcher.Key(english)}" : key;
    }

    /// <summary>All jobs in the order of the game, and which of them stand together.</summary>
    public IReadOnlyList<(uint Id, string Name, int Group)> Jobs { get; }

    public int Count => this.byId.Count;

    public Garment? Find(PieceKind kind, uint id) => this.byId.GetValueOrDefault((kind, id));

    /// <summary>What there is for a wish. The first ones are those to show first.</summary>
    public List<Garment> Find(Wish wish)
    {
        var words = wish.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(LookMatcher.Key).Where(word => word.Length > 0).ToList();
        var found = this.bySlot.GetValueOrDefault(wish.Slot, [])
            .Where(garment => (!wish.Dyeable || garment.Channels > 0) && (wish.Job == 0 || this.FitsJob(garment, wish.Job)) && words.All(word => garment.Key.Contains(word, StringComparison.Ordinal)));
        // Facewear is in one row of the sheet for each colour, so there it starts with the first one.
        return [.. wish.Sorting switch
        {
            Sorting.Name => found.OrderBy(garment => garment.Name, StringComparer.CurrentCultureIgnoreCase),
            Sorting.ItemLevel => found.OrderByDescending(garment => garment.ItemLevel).ThenByDescending(garment => garment.Id),
            _ => wish.Slot == Slot.Facewear ? found.OrderByDescending(garment => (garment.Id - 1) / 12).ThenBy(garment => garment.Id) : found.OrderByDescending(garment => garment.Id),
        }];
    }

    /// <summary>Whether a character can wear it at all. The game does not show such a piece on others.</summary>
    public bool Fits(Garment garment, Wearer wearer) => garment.Wearers <= 1 || !this.wearers.TryGetValue(garment.Wearers, out var who) || Fits(who, wearer);

    public static bool Fits(EquipRaceCategory who, Wearer wearer)
        => (wearer.Sex == 0 ? who.Male : who.Female) && wearer.Race switch
        {
            1 => who.Hyur,
            2 => who.Elezen,
            3 => who.Lalafell,
            4 => who.Miqote,
            5 => who.Roegadyn,
            6 => who.AuRa,
            7 => who.Hrothgar,
            8 => who.Viera,
            _ => true,
        };

    /// <summary>Whether one of them covers the place of the other: a robe with legs, a weapon for two hands.</summary>
    public bool Exclude(Garment a, Garment b)
        => a.Kind == PieceKind.Gear && b.Kind == PieceKind.Gear && (this.covers[a.Shape].Contains(b.Slot) || this.covers[b.Shape].Contains(a.Slot));

    /// <summary>The jobs that can wear all of it.</summary>
    public ulong JobsFor(IEnumerable<Garment> garments)
        => garments.Where(garment => garment.Kind == PieceKind.Gear).Aggregate(this.everyJob, (set, garment) => set & this.jobsOf.GetValueOrDefault(garment.Jobs));

    /// <summary>The jobs that can show all of it as a glamour. Since patch 7.4 only weapons and tools belong to a job.</summary>
    public ulong JobsForGlamour(IEnumerable<Garment> garments) => this.JobsFor(garments.Where(garment => garment.Slot is Slot.MainHand or Slot.OffHand));

    /// <summary>A few jobs one after the other, or many the way the game writes them on gear.</summary>
    public string NameOf(ulong jobs) => jobs == this.everyJob ? "Every job"
        : BitOperations.PopCount(jobs) >= 8 && this.namesOfJobs.TryGetValue(jobs, out var name) ? name
        : string.Join(" ", this.Jobs.Where(job => (jobs >> (int)job.Id & 1) != 0).Select(job => job.Name));

    private bool FitsJob(Garment garment, uint job) => garment.Kind != PieceKind.Gear || (this.jobsOf.GetValueOrDefault(garment.Jobs) >> (int)job & 1) != 0;

    private static HashSet<Slot> Covered(EquipSlotCategory shape)
    {
        var slots = new HashSet<Slot>();
        foreach (var (value, slot) in (ReadOnlySpan<(sbyte, Slot)>)[(shape.OffHand, Slot.OffHand), (shape.Head, Slot.Head), (shape.Gloves, Slot.Hands), (shape.Legs, Slot.Legs), (shape.Feet, Slot.Feet)])
        {
            if (value < 0)
                slots.Add(slot);
        }

        return slots;
    }
}
