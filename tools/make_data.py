"""Make the list of what the game's own data does not tell about getting items: drops, the online store, and people the game places by script.

  python make_data.py <folder with the CSV files> <commit>

The folder is src/LuminaSupplemental.Excel/Generated of https://github.com/Critical-Impact/LuminaSupplemental
"""
import collections
import csv
import json
import pathlib
import sys

folder, commit = pathlib.Path(sys.argv[1]), sys.argv[2]
OPEN_WORLD = 100000  # duties from here on are the number of a zone with treasure coffers in it
RENEWED = {170, 434, 616}  # old zones of dungeons that got new ones. The lists have all of their coffers again with the dungeon.
LEAST = 0.1  # percent. What is rarer is no way to get anything, such as each of the 7000 pieces in quick explorations.

# Shops that neither the game nor the lists put next to a person. Found by the names of the scripts and by what the shops take.
MORE_SHOPS = {
    1026496: [1769928],  # expedition artisan in Eureka Pyros
    1027123: [1769934, 1769935],  # expedition artisan in Eureka Hydatos
    1043099: [1770684],  # commendation quartermaster at the Wolves' Den Pier
    1043463: [1770601, 1770659, 1770723],  # horrendous hoarder on the Island Sanctuary
}

# Drops the lists do not have yet, by the number of the duty. Which duty it is follows from the game's own words about these things, such as "a relic
# of Mount Rokkon", and for the books about the arena from their edition.
MORE_DROPS = {
    474: [22599],  # the Great Hunt: Rathalos Scale
    475: [22599, 23383],  # its extreme version: Rathalos Scale+ too
    868: [38533],  # the Sil'dihn Subterrane: its potsherds, as in the next two and The Merchant's Tale
    945: [39884],  # Mount Rokkon
    961: [41078],  # Aloalo Island
    1010: [44868],  # the Cloud of Darkness (Chaotic): Clouddark Demimateria I
    1020: [46732], 1022: [46733], 1024: [46734], 1026: [46735],  # AAC Cruiserweight M1 to M4 (Savage): AAC Illustrated, one edition for each
    1043: [47100],  # the Windward Wilds: Guardian Scale
    1044: [47100, 47101, 47094],  # its extreme version: Guardian Arkveld Certificate and Veldian Weapon Coffer too
    1062: [46982],  # the Minstrel's Ballad: Necron's Embrace: Grave Totem
    1066: [50434],  # The Merchant's Tale
    1069: [49760], 1071: [49761], 1073: [49762], 1075: [49763],  # AAC Heavyweight M1 to M4 (Savage)
    1077: [49748],  # Hell on Rails (Extreme): Runaway Totem
    1094: [52321],  # Dancing Mad (Ultimate): Mad Harlequin's Totem
    1116: [50892],  # the Unmaking (Extreme): Totem of Naught
}

# The same for what is found all over a deep dungeon or a zone of Eureka, by the numbers the lists have for the sacks from there.
MORE_FINDS = {
    8: [15422, 16168, 16169, 23165],  # the Palace of the Dead: Gelmorran Potsherd, Firecrest, Glass Pumpkin, Aetherpool Grip
    9: [23164, 23166, 23177],  # Heaven-on-High: Empyrean Potsherd, Aetherpool Grip and Reliquary
    10: [38941, 38942, 38943],  # Eureka Orthos: Orthos Aetherpool Fragment, Tomestone and Aetherpool Grip
    14: [24808],  # Eureka Hydatos, in the arsenal: Eureka Fragment
    17: [46186, 46187, 47098],  # Pilgrim's Traverse: Illumed Aetherpool Glass, Invocations and Aetherpool Grip
}


def rows(name):
    with open(folder / f"{name}.csv", encoding="utf-8-sig", newline="") as file:
        yield from csv.DictReader(file)


def chance(row):
    text = row.get("Probability", "")
    return round(float(text), 1 if float(text) >= 1 else 2) if text else 0


# Kind of source, then the number of the duty, container and so on, then item and chance in percent. 0 is not known.
drops = collections.defaultdict(lambda: collections.defaultdict(dict))


def drop(kind, source, item, percent=0):
    if int(item):
        known = drops[kind][source]
        known[int(item)] = max(percent, known.get(int(item), 0))


chests = {row["RowId"]: int(row["ContentFinderConditionId"]) for row in rows("DungeonChest")}
for row in rows("DungeonChestItem"):
    duty = chests[row["ChestId"]]
    if duty < OPEN_WORLD:
        drop("Duty", duty, row["ItemId"], chance(row))
    elif duty - OPEN_WORLD not in RENEWED:
        drop("Coffers", duty - OPEN_WORLD, row["ItemId"], chance(row))
for name in ("DungeonBossChest", "DungeonBossDrop", "DungeonDrop"):
    for row in rows(name):
        drop("Duty", int(row["ContentFinderConditionId"]), row["ItemId"])

# What is inside of other items. Where those are from follows from the kind, for sacks and lockboxes from certain places.
places = collections.defaultdict(set)
for row in rows("ItemSupplement"):
    kind = int(row["ItemSupplementSource"])
    if kind in (3, 7) or 8 <= kind <= 19:
        drop("Container", int(row["SourceItemId"]), row["ItemId"], chance(row))
        if kind >= 8:
            places[kind].add(int(row["SourceItemId"]))
for row in rows("FieldOpCoffer"):
    drop("Field", f"{row['Type']} {row['ChestType']}", row["ItemId"], chance(row))
for row in rows("RetainerVentureItem"):
    if chance(row) >= LEAST or not row["Probability"]:
        drop("Venture", int(row["RetainerTaskRandomId"]), row["ItemId"], chance(row))
for row in rows("MobDrop"):
    drop("Monster", int(row["BNpcNameId"]), row["ItemId"])
for row in rows("FateItem"):
    drop("Fate", int(row["FateId"]), row["ItemId"], chance(row))
for row in rows("SubmarineDrop"):
    drop("Voyage", int(row["SubmarineExplorationId"]), row["ItemId"])
for kind, more in (("Duty", MORE_DROPS), ("Place", MORE_FINDS)):
    for source, items in more.items():
        for item in items:
            drop(kind, source, item)

relics = []
for name in ("RelicWeapon", "RelicTool"):
    known = {row["RowId"]: row for row in rows(name)}
    for row in known.values():
        before = known.get(row.get(f"Previous{name}Id", "0"))
        for column in ("ItemId", "OffhandItemId"):
            if int(row.get(column, 0)):
                relics.append([int(row[column]), int(row["QuestId"]), int(before[column]) if before else 0])


def place(row):
    x, y = row["Position"].split(";")[:2]
    return [int(row["TerritoryTypeId"]), int(row["MapId"]), round(float(x), 1), round(float(y), 1)]


shops = collections.defaultdict(list)
for row in rows("ENpcShop"):
    shops[int(row["ENpcResidentId"])].append(int(row["ShopId"]))
for person, sold in MORE_SHOPS.items():
    shops[person] += [shop for shop in sold if shop not in shops[person]]
store = {}
for row in rows("StoreItem"):  # the cheapest page that has it
    page = [int(row["StoreId"]), int(row["PriceCentsUSD"])]
    store[int(row["ItemId"])] = min(store.get(int(row["ItemId"]), page), page, key=lambda known: (known[1], known[0]))

data = {
    "Source": "https://github.com/Critical-Impact/LuminaSupplemental (GPL-3.0)",
    "Commit": commit,
    "Store": store,
    "Gone": sorted({int(row["ItemId"]) for row in rows("UnobtainableItem")}),
    "Drops": drops,
    "SackPlaces": {kind: sorted(items) for kind, items in sorted(places.items())},
    "Relics": relics,
    "People": {int(row["ENpcResidentId"]): place(row) for row in rows("ENpcPlace")},
    "Shops": shops,
    "Festivals": {int(row["FestivalId"]): row["Name"] for row in rows("FestivalName") if row["Name"] not in ("None", "Unknown")},
}
target = pathlib.Path(__file__).parent.parent / "TailorsErrands" / "Data" / "sources.json"
lines = []
for key, value in data.items():
    if key == "Drops":
        kinds = ",\n".join(f'  {json.dumps(kind)}: {json.dumps(sources, separators=(",", ":"), sort_keys=True)}' for kind, sources in value.items())
        lines.append(f'"Drops": {{\n{kinds}\n }}')
    else:
        lines.append(f'{json.dumps(key)}: {json.dumps(value, separators=(",", ":"), ensure_ascii=False)}')
target.write_text("{\n " + ",\n ".join(lines) + "\n}\n", encoding="utf-8", newline="\n")
print(f"{len(store)} items in the store, {sum(len(items) for kinds in drops.values() for items in kinds.values())} drops, {len(relics)} relics, {target.stat().st_size // 1024} KB")
for kind, sources in drops.items():
    print(f"  {kind}: {len(sources)} with {len({item for items in sources.values() for item in items})} items")
