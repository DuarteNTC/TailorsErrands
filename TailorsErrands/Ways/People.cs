using System;
using System.Collections.Generic;
using System.Linq;
using Lumina;
using Lumina.Data.Files;
using Lumina.Data.Parsing.Layer;
using Lumina.Excel.Sheets;

namespace TailorsErrands.Ways;

/// <summary>Knows who runs a shop, and where they stand.</summary>
internal sealed class People
{
    private const byte Person = 8; // type of a row in the Level sheet

    // The game's files with the people of a zone.
    private static readonly string[] Layers = ["planevent", "planlive", "planner", "planmap"];

    private readonly GameData game;
    private readonly Words words;
    private readonly Dictionary<uint, HashSet<uint>> keepers = []; // of a shop
    private readonly Dictionary<uint, List<(Location Place, uint Festival)>> places = []; // of a person, best first

    /// <param name="others">People who matter without a shop.</param>
    public People(GameData game, Supplement supplement, Words words, IEnumerable<uint> others)
    {
        this.game = game;
        this.words = words;
        this.FindKeepers(supplement);
        this.FindPlaces(supplement, this.keepers.Values.SelectMany(people => people).Concat(others).ToHashSet());
    }

    /// <summary>Where a shop is, best place first. Empty if nobody runs it any more.</summary>
    /// <returns>Each with the event that brings the person there, 0 for somebody who is always there.</returns>
    public IEnumerable<(Location Place, uint Festival)> OfShop(uint shop)
        => this.keepers.TryGetValue(shop, out var people) ? people.SelectMany(this.OfPerson) : [];

    public IEnumerable<(Location Place, uint Festival)> OfPerson(uint person) => this.places.TryGetValue(person, out var known) ? known : [];

    /// <summary>Sorts places by how easy they are to reach.</summary>
    public (int Kind, uint Expansion, uint Territory) TroubleOf(uint territory)
    {
        var zone = this.game.GetExcelSheet<TerritoryType>()!.GetRow(territory);
        return (TroubleOfUse(zone.TerritoryIntendedUse.RowId), zone.ExVersion.RowId, territory);
    }

    /// <summary>A place on a map, for coordinates of the world.</summary>
    /// <returns>Null if it is not a zone the player can go to.</returns>
    public Location? Locate(uint territory, uint map, float x, float z, string person)
    {
        var maps = this.game.GetExcelSheet<Map>()!;
        if (maps.GetRowOrDefault(map) is not { } first)
            return null;
        if (On(first) is { } found)
            return found;

        // The other half of a housing area has a map of its own.
        return maps.Where(other => other.TerritoryType.RowId == territory && other.RowId != map).Select(On).FirstOrDefault(place => place != null);

        Location? On(Map on)
        {
            if (on.SizeFactor == 0)
                return null;
            var size = on.SizeFactor / 100f;
            var (left, top, most) = (OnMap(x, on.OffsetX), OnMap(z, on.OffsetY), (41 / size) + 1);
            return left < 1 || top < 1 || left > most || top > most ? null : this.Name(territory, on.RowId, left, top, person);

            float OnMap(float value, short offset) => (41 / size * ((((value + offset) * size) + 1024) / 2048)) + 1;
        }
    }

    private static int TroubleOfUse(uint use) => use switch
    {
        0 => 0, // towns
        21 or 23 => 1, // the Firmament, the Gold Saucer
        1 => 2, // open world
        2 or 30 => 3, // inns, barracks
        41 or 48 or 60 or 61 => 4, // Eureka, Bozja, cosmic exploration, the Occult Crescent
        49 => 5, // Island Sanctuary
        13 or 14 => 6, // housing
        _ => 9, // duties and copies of zones for quests
    };

    private Location? Name(uint territory, uint map, float x, float y, string person)
    {
        if (this.game.GetExcelSheet<TerritoryType>()!.GetRowOrDefault(territory) is not { } zone || TroubleOfUse(zone.TerritoryIntendedUse.RowId) == 9)
            return null;
        var name = zone.PlaceName.ValueNullable?.Name.ToString() ?? string.Empty;
        return name.Length == 0 ? null : new Location(territory, map, x, y, name, person);
    }

    // What a person has to offer is a list of numbers, and the upper half of each tells what it is. Many lead to the next list.
    private void FindKeepers(Supplement supplement)
    {
        var topics = this.game.GetExcelSheet<TopicSelect>()!;
        var gates = this.game.GetExcelSheet<PreHandler>()!;
        var windows = this.game.GetExcelSheet<InclusionShop>()!;
        var talks = this.game.GetExcelSheet<CustomTalk>()!;
        var nests = this.game.GetSubrowExcelSheet<CustomTalkNestHandlers>()!;
        foreach (var person in this.game.GetExcelSheet<ENpcBase>()!)
        {
            foreach (var offer in person.ENpcData)
                Visit(person.RowId, offer.RowId, 0);
        }

        foreach (var trader in this.game.GetExcelSheet<FateShop>()!) // the row is that of the person
        {
            foreach (var shop in trader.SpecialShop)
                Add(trader.RowId, shop.RowId);
        }

        foreach (var (person, shop) in supplement.Shops)
            Add(person, shop);

        void Add(uint person, uint shop)
        {
            if (shop == 0)
                return;
            if (!this.keepers.TryGetValue(shop, out var people))
                this.keepers[shop] = people = [];
            people.Add(person);
        }

        void Visit(uint person, uint offer, int depth)
        {
            if (offer == 0 || depth > 4)
                return;
            switch (offer >> 16)
            {
                case 0x04 or 0x16 or 0x1B: // for gil, for seals, for anything else
                    Add(person, offer);
                    break;
                case 0x32 when topics.TryGetRow(offer, out var topic):
                    foreach (var shop in topic.Shop)
                        Visit(person, shop.RowId, depth + 1);
                    break;
                case 0x36 when gates.TryGetRow(offer, out var gate):
                    Visit(person, gate.Target.RowId, depth + 1);
                    break;
                case 0x3A when windows.TryGetRow(offer, out var window):
                    foreach (var shop in window.Category.SelectMany(category => category.ValueNullable?.InclusionShopSeries.ValueNullable ?? default(IEnumerable<InclusionShopSeries>) ?? []))
                        Add(person, shop.SpecialShop.RowId);
                    break;
                case 0x0B when talks.TryGetRow(offer, out var talk):
                    Visit(person, talk.SpecialLinks.RowId, depth + 1);
                    foreach (var argument in talk.Script.Select(line => line.ScriptArg).Where(argument => argument >> 16 is 0x04 or 0x16 or 0x1B or 0x32 or 0x36 or 0x3A))
                        Visit(person, argument, depth + 1);
                    if (nests.TryGetRow(offer, out var nest))
                    {
                        foreach (var next in nest)
                            Visit(person, next.NestHandler.RowId, depth + 1);
                    }

                    break;
            }
        }
    }

    private void FindPlaces(Supplement supplement, HashSet<uint> people)
    {
        var names = this.game.GetExcelSheet<ENpcResident>()!;
        var layered = this.ReadLayers(people).ToLookup(layer => layer.Person);
        var found = new Dictionary<uint, List<(Location Place, uint Festival)>>();
        foreach (var level in this.game.GetExcelSheet<Level>()!)
        {
            if (level.Type != Person || !people.Contains(level.Object.RowId))
                continue;
            // The sheet does not tell who is only there during an event, but the files of the zone do.
            var here = layered[level.Object.RowId].Where(layer => layer.Territories.Contains(level.Territory.RowId)).Select(layer => layer.Festival).ToList();
            Add(level.Object.RowId, this.Locate(level.Territory.RowId, level.Map.RowId, level.X, level.Z, Called(level.Object.RowId)), here.Count == 0 || here.Contains(0u) ? 0 : here[0]);
        }

        foreach (var layer in layered.Where(person => !found.ContainsKey(person.Key)).SelectMany(person => person).ToList())
            Add(layer.Person, this.Locate(layer.Territories[0], layer.Map, layer.X, layer.Z, Called(layer.Person)), layer.Festival);
        foreach (var person in people.Where(person => !found.ContainsKey(person)).ToList())
        {
            if (supplement.People.TryGetValue(person, out var place))
                Add(person, this.Name(place.Territory, place.Map, place.X, place.Y, Called(person)), 0);
        }

        foreach (var (person, known) in found)
            this.places[person] = [.. known.OrderBy(place => place.Festival != 0).ThenBy(place => this.TroubleOf(place.Place.Territory))];

        string Called(uint person) => names.GetRowOrDefault(person) is { } name ? this.words.Name(name.Singular) : string.Empty;

        void Add(uint person, Location? place, uint festival)
        {
            if (place == null)
                return;
            if (!found.TryGetValue(person, out var known))
                found[person] = known = [];
            if (!known.Any(other => other.Place.IsNextTo(place)))
                known.Add((place, festival));
        }
    }

    // Several zones can share the same files, such as a town and its copy for a quest.
    private List<(uint Person, uint[] Territories, uint Map, float X, float Z, uint Festival)> ReadLayers(HashSet<uint> people)
    {
        const string Folder = "/level/";
        var found = new List<(uint, uint[], uint, float, float, uint)>();
        var zones = this.game.GetExcelSheet<TerritoryType>()!
            .Select(zone => (Zone: zone, Files: zone.Bg.ToString()))
            .Where(zone => zone.Files.Contains(Folder, StringComparison.Ordinal))
            .GroupBy(zone => zone.Files[..zone.Files.IndexOf(Folder, StringComparison.Ordinal)], zone => zone.Zone);
        foreach (var zone in zones)
        {
            var sharing = zone.OrderBy(one => TroubleOfUse(one.TerritoryIntendedUse.RowId)).ThenBy(one => one.RowId).ToList();
            var territories = sharing.Select(one => one.RowId).ToArray();
            foreach (var file in Layers)
            {
                foreach (var layer in this.Read($"bg/{zone.Key}{Folder}{file}.lgb"))
                {
                    foreach (var thing in layer.InstanceObjects.Where(thing => thing.AssetType == LayerEntryType.EventNPC))
                    {
                        var person = ((LayerCommon.ENPCInstanceObject)thing.Object).ParentData.ParentData.BaseId;
                        if (people.Contains(person))
                            found.Add((person, territories, sharing[0].Map.RowId, thing.Transform.Translation.X, thing.Transform.Translation.Z, layer.FestivalID));
                    }
                }
            }
        }

        return found;
    }

    private LayerCommon.Layer[] Read(string path)
    {
        try
        {
            return this.game.GetFile<LgbFile>(path)?.Layers ?? [];
        }
        catch (Exception)
        {
            return []; // a kind of file the reader does not know. The other sources of places are still there.
        }
    }
}
