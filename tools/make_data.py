"""Make the list of items sold in the online store, which the plugin embeds.

  python make_data.py <StoreItem.csv> <commit>

StoreItem.csv is in src/LuminaSupplemental.Excel/Generated of https://github.com/Critical-Impact/LuminaSupplemental
"""
import csv
import json
import pathlib
import sys

with open(sys.argv[1], encoding="utf-8", newline="") as file:
    items = sorted({int(row["ItemId"]) for row in csv.DictReader(file)})
target = pathlib.Path(__file__).parent.parent / "TailorsErrands" / "Data" / "store-items.json"
data = {"Source": "https://github.com/Critical-Impact/LuminaSupplemental (GPL-3.0)", "Commit": sys.argv[2], "Items": items}
target.write_text(json.dumps(data) + "\n", encoding="utf-8", newline="\n")
print(f"{len(items)} items in {target}")
