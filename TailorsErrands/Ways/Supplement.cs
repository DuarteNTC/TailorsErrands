using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace TailorsErrands.Ways;

/// <summary>Where something drops, or what it comes out of.</summary>
public enum DropKind
{
    /// <summary>The source is a row in ContentFinderCondition.</summary>
    Duty,

    /// <summary>Treasure coffers in the open. The source is a row in TerritoryType.</summary>
    Coffers,

    /// <summary>The source is another item that has it inside.</summary>
    Container,

    /// <summary>Coffers in Eureka and the Occult Crescent. They have a name instead of a number.</summary>
    Field,
    Venture,
    Monster,
    Fate,
    Voyage,

    /// <summary>Found all over a deep dungeon or a zone with rules of its own. The source is a number of the list, see <see cref="Supplement.SackPlaces"/>.</summary>
    Place,
}

/// <param name="Name">For kinds of sources without a number.</param>
/// <param name="Chance">In percent, 0 if it is not known.</param>
public readonly record struct Drop(DropKind Kind, uint Source, string Name, uint Item, float Chance);

/// <summary>
/// What the game's own data does not tell: what drops where, what the online store sells, and people the game places by script. The lists come from
/// LuminaSupplemental, see tools/make_data.py.
/// </summary>
public sealed class Supplement
{
    private const string File = "sources.json";

    public Supplement()
    {
        using var data = Open();
        var root = data.RootElement;
        this.Store = StoreIn(data);
        this.Gone = root.GetProperty("Gone").EnumerateArray().Select(item => item.GetUInt32()).ToHashSet();
        this.Festivals = root.GetProperty("Festivals").EnumerateObject().ToDictionary(festival => Number(festival.Name), festival => festival.Value.GetString()!);
        this.Shops = root.GetProperty("Shops").EnumerateObject().SelectMany(person => person.Value.EnumerateArray().Select(shop => (Number(person.Name), shop.GetUInt32()))).ToList();
        this.People = root.GetProperty("People").EnumerateObject().ToDictionary(person => Number(person.Name),
            person => (person.Value[0].GetUInt32(), person.Value[1].GetUInt32(), person.Value[2].GetSingle(), person.Value[3].GetSingle()));
        this.Relics = root.GetProperty("Relics").EnumerateArray().Select(relic => (relic[0].GetUInt32(), relic[1].GetUInt32(), relic[2].GetUInt32())).ToList();
        foreach (var kind in root.GetProperty("SackPlaces").EnumerateObject())
        {
            foreach (var sack in kind.Value.EnumerateArray())
                this.SackPlaces.TryAdd(sack.GetUInt32(), Number(kind.Name));
        }

        foreach (var kind in root.GetProperty("Drops").EnumerateObject())
        {
            var of = Enum.Parse<DropKind>(kind.Name);
            foreach (var source in kind.Value.EnumerateObject())
            {
                var (number, name) = of == DropKind.Field ? (0, source.Name) : (Number(source.Name), string.Empty);
                foreach (var item in source.Value.EnumerateObject())
                    this.Drops.Add(new Drop(of, number, name, Number(item.Name), item.Value.GetSingle()));
            }
        }
    }

    /// <summary>What the online store sells, and the number of its page there.</summary>
    public Dictionary<uint, uint> Store { get; }

    /// <summary>Items nobody can get any more.</summary>
    public HashSet<uint> Gone { get; }

    /// <summary>Names of events, in English and with their year.</summary>
    public Dictionary<uint, string> Festivals { get; }

    public List<Drop> Drops { get; } = [];

    /// <summary>The kind of place a sack or lockbox is from. The numbers are those of the list.</summary>
    public Dictionary<uint, uint> SackPlaces { get; } = [];

    /// <summary>Weapons and tools that are made better step by step.</summary>
    public List<(uint Item, uint Quest, uint Before)> Relics { get; }

    /// <summary>Where people stand, with the coordinates of the map.</summary>
    public Dictionary<uint, (uint Territory, uint Map, float X, float Y)> People { get; }

    /// <summary>Shops whose people the game finds by script.</summary>
    public List<(uint Person, uint Shop)> Shops { get; }

    /// <summary>Only <see cref="Store"/>, which takes far less time than everything.</summary>
    public static Dictionary<uint, uint> ReadStore()
    {
        using var data = Open();
        return StoreIn(data);
    }

    private static JsonDocument Open()
    {
        using var stream = typeof(Supplement).Assembly.GetManifestResourceStream(File)!;
        return JsonDocument.Parse(stream);
    }

    private static Dictionary<uint, uint> StoreIn(JsonDocument data)
        => data.RootElement.GetProperty("Store").EnumerateObject().ToDictionary(item => Number(item.Name), item => item.Value[0].GetUInt32());

    private static uint Number(string text) => uint.Parse(text, CultureInfo.InvariantCulture);
}
