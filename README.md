<p align="center">
  <img src="docs/images/banner.png" alt="Tailor's Errands: paste a look you like and find out how to get every piece. A Dalamud plugin for FINAL FANTASY XIV." width="100%">
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Dalamud_API-15-ffb02e" alt="Dalamud API 15">
  <img src="https://img.shields.io/badge/version-0.16.0.0-8a5cd6" alt="Version 0.16.0.0">
  <img src="https://img.shields.io/badge/status-not_released_yet-c4632a" alt="Status: not released yet">
</p>

**Tailor's Errands turns a glamour you like into a list of errands, and can run many of them for you.**

Paste the link of a look from [Eorzea Collection](https://ffxiv.eorzeacollection.com). The plugin shows your own character wearing it, which pieces you already have and where, and the easiest way for your character to get the rest. Once you have everything, it puts the look on a glamour plate.

> [!WARNING]
> **This is an early version.** Some parts have not been tried in the game yet, see [What works today](#what-works-today). Stay at the keyboard while it runs an errand.
>
> Automating play is against the FINAL FANTASY XIV terms of service. Use it at your own risk.

**Contents:** [What it can do](#what-it-can-do) · [What works today](#what-works-today) · [Install](#install) · [Commands and settings](#commands-and-settings) · [Questions](#questions) · [For developers](#for-developers) · [Credits](#credits)

## What it can do

### Keep the looks you like

Every look you paste goes into your gallery, with a picture of your own character wearing it. The count tells you how many pieces you have. Search by name, author or piece.

The game itself draws the character, and only you see it. In an open look you can turn it, move it and zoom in. To leave out a piece you do not like, hold **Ctrl** and click it. You can put it back at any time.

<img src="docs/images/gallery.png" alt="The gallery with thirteen looks, each with a picture of the character and the number of pieces already owned" width="820">

### Plan the errands

The plan for a look starts with what is easiest for your character. It goes by your level, gil, currencies, quests and duties, and by where you have been.

- One trip or duty is good for as many pieces as possible.
- What needs something else first, such as a quest, says so and comes later.
- If another piece looks the same and is easier to get, the plan takes that one.
- The plan changes by itself with what you get.

<img src="docs/images/errands.png" alt="The errands for a look: a thread leads over a map from place to place, with the list of errands and their buttons next to it" width="820">

### Find out how to get a piece

Click a piece to see every known way to get it: vendors, trades, the market board, recipes, quests, duties with the chance of a drop, achievements, events, the online store and more. You see what it costs, who has it, where they are, and what you have to do first. Market board prices come from [Universalis](https://universalis.app), where players share them.

<img src="docs/images/ways.png" alt="Two ways to get a pair of earrings: 48 gil from a vendor, or 414,240 gil on the market board" width="820">

### Let it run an errand

Press the button next to an errand. The plugin first asks what only you can decide, such as how much to pay or which pieces to get. Then it shows how it goes, and **Stop** ends it. If something is in the way, such as full bags, it stops and says why.

| Button | What it does | Needs |
|---|---|---|
| **Buy** on the market board | Goes to a market board, on another world if the best offer is there, buys for no more than you agreed to, and comes back | MappingTheRealm |
| **Buy** or **Trade** at a vendor | Goes there and pays with gil, seals, scrips, tomestones and most other currencies | MappingTheRealm, Knightshopper |
| **Go there** | Takes you to the person. You do the trade yourself, for example with books or totems | MappingTheRealm |
| **Run it** | Repeats a duty until you have your pieces: with the game's own characters, alone, or with your own party. Never with strangers | MappingTheRealm, AutoDuty |
| **Do the quests** | Plays the quests that give a piece or that a vendor wants done, and picks the piece as the reward | MappingTheRealm, Questionable |

<img src="docs/images/run.png" alt="An errand under way: one thing is bought, the character is travelling to the next world, and a Stop button ends it" width="820">

### Make a look of your own

The **atelier** has every piece and dye in the game, whether you own it or not. Search by name, or filter by job, by what you own and by what takes a dye. You can also edit a copy of an imported look.

**Export** gives you a text for a friend, or the names of all pieces and dyes to fill in on Eorzea Collection.

<img src="docs/images/atelier.png" alt="The atelier: the character in the middle, the places for pieces around it, and every body piece in the game to choose from" width="820">

### Put it on a glamour plate

Choose one of your 20 plates. The plugin tells you which dyes this uses and which ones you lack, and then fills the plate in the game's own window. The game asks before it saves, and only you answer that.

<img src="docs/images/plate.png" alt="Choosing one of the twenty glamour plates, with a note about missing dyes" width="820">

### Choose your design

The plugin comes in two designs that do the same. The pictures above show **Gallery and route**, which has five colour themes. The **book** is a tailor's book with your looks as cards, and it is what you see first. The gear in the window changes between them.

<p align="center">
  <img src="docs/images/book.png" alt="The book: a stitched tailor's book with a raccoon, and the looks as cards on its page" width="720">
</p>

<sub>All pictures are drawn by the plugin's own test tool, with made-up belongings, worlds and prices.</sub>

## What works today

Version 0.16.0.0, tested with one character.

| Part | In the game |
|---|---|
| Importing a look, and showing what you own and where | ✅ Works |
| Your character in the look | ✅ Works |
| Both designs | ✅ Works |
| Market board prices | ✅ Works |
| The plan, and the ways to get a piece | 🟡 Opens without errors. Its details are checked outside the game |
| Putting a look on a glamour plate | 🟡 Works up to the game's question. Saving is not confirmed yet |
| The atelier | 🟡 The character changes clothes. Export is only tested outside the game |
| Buying on the market board | 🟡 One piece bought, with help at the last question. That is fixed, but not tried again yet |
| Running a duty | 🟡 Gets in and starts. No run to the end yet |
| Buying and trading at vendors, and **Go there** | 🧪 Not tried yet |
| Doing quests | 🧪 Not tried yet |

**Planned:** handing over books and totems for you.

## Install

The plugin is **not released yet**, so it is not in any plugin list. Until then you can build it yourself, see [For developers](#for-developers).

It runs on its own for looks, plans, prices, the atelier and glamour plates. To run errands it uses these plugins, and you only need the ones for what you want to do:

| Plugin | What for |
|---|---|
| [MappingTheRealm](https://github.com/PunishXIV/MappingTheRealm) | Walking and travelling |
| [AutoDuty](https://github.com/erdelf/AutoDuty) | Duties. It gets a profile of its own, `TailorsErrands`, so your settings stay as they are |
| [Questionable](https://github.com/PunishXIV/Questionable) | Quests |
| Knightshopper | Vendors and trades. Allow it once: type `/knightshopper`, open its settings and add `TailorsErrands` under **IPC** |

## Commands and settings

| Command | What it does |
|---|---|
| `/errands` | Opens the window |
| `/errands <link>` | Imports a look |
| `/errands stop` | Stops the errand that is running |

The gear in the window opens the settings: the design, its colours and size, a lock for the window, and the switch for market board prices.

**Sync** reads everything you own again and lists which storages are up to date. The game only shows what is in the glamour dresser, the armoire and your retainers when you open them, so the list tells you which ones to open.

## Questions

**Does it do anything by itself?**
No. It only acts when you press a button: to run an errand, fill a glamour plate or open a window of the game. **Sync** opens and closes the saddlebag for a moment. Everything else only reads.

**Does it change how my character looks to others?**
No. The character in the window is a copy that only you see.

**Does it send my data anywhere?**
Nothing about you or your character. It asks Eorzea Collection once for each link you paste. For prices, it sends Universalis the numbers of the items and of your world, and you can switch that off in the settings. It reads your clipboard only when you press **Paste**, and while it waits for a page you copy.

**Why can I not get some pieces?**
Some are only there during an event, only for real money, or not at all any more. The plugin says which. For about one in twelve pieces in the game, it knows no source.

**The site turned my link away. What now?**
The plugin then asks you to open the page in your browser and copy it with Ctrl+A and Ctrl+C.

**Something went wrong. What now?**
Press **Stop** or type `/errands stop`. Then [open an issue](https://github.com/DuarteNTC/TailorsErrands/issues) with what you pressed and what happened.

## For developers

<details>
<summary>Folders, build, tests and data</summary>

### Folders

| Folder | Content |
|---|---|
| `TailorsErrands/Looks` | Reads looks from a link or a copied page and keeps them |
| `TailorsErrands/Owned` | Knows what the character has, and where |
| `TailorsErrands/Ways` | Finds every way to get a piece and rates it for the character |
| `TailorsErrands/Errands` | Plans the errands for a whole look |
| `TailorsErrands/Market` | Asks Universalis for prices |
| `TailorsErrands/Automation` | Runs the errands, through the game's windows and the other plugins |
| `TailorsErrands/Plates` | Fills glamour plates |
| `TailorsErrands/Character` | Has the game draw the character |
| `TailorsErrands/Pages` | What both designs share |
| `TailorsErrands/Windows`, `TailorsErrands/Gallery` | The book, and the gallery |
| `tools/Checks` | Tests, with the files of the installed game and stand-ins for its windows and the other plugins. They buy nothing and ask nobody |
| `tools/Preview` | Draws the window to PNG files, tries its clicks, and reports texts that run into each other |

### Build and test

This needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), [Git](https://git-scm.com/), and a game started at least once through [XIVLauncher](https://goatcorp.github.io/).

```
git clone https://github.com/DuarteNTC/TailorsErrands.git
cd TailorsErrands
dotnet build TailorsErrands.slnx
dotnet run -c Release --project tools/Checks
```

To load your build, open `/xlsettings` > **Experimental**, add the full path of `TailorsErrands\TailorsErrands\bin\x64\Debug\TailorsErrands.dll` under **Dev Plugin Locations**, press **+** and save. Then turn it on in `/xlplugins` > **Dev Tools** > **Installed Dev Plugins**.

### Pictures of the window

```
dotnet run -c Release --project tools/Preview -- <output folder> [size] [names]
```

It uses the looks saved in your plugin settings, and made-up belongings. Try a small size too, such as `0.45`. With `none` as the folder it only reports. Names choose pictures by their beginning, such as `run-,errands-`. The pictures of the gallery start with `g-` and are only made when asked for.

### Data and art

- `python tools/make_data.py` makes `Data/sources.json`: what the game's own files do not tell about getting things. It needs the lists of LuminaSupplemental, see the top of the file.
- `python tools/make_art.py` cuts `design/window.png` into the parts of the book. The gallery is drawn from shapes in the code.

</details>

## Credits

### Used directly

- [Eorzea Collection](https://ffxiv.eorzeacollection.com) and the players who share their looks there
- [Universalis](https://universalis.app) and the players who share what they see on the market board
- [LuminaSupplemental](https://github.com/Critical-Impact/LuminaSupplemental) (GPL-3.0): what drops where, what the online store sells, names of events, and some people the game places by script, in `sources.json`
- [Fira Sans Condensed](https://github.com/mozilla/Fira) (OFL-1.1): the letters in the window

The looks in the pictures: [Cyber Viper](https://ffxiv.eorzeacollection.com/glamour/364474/cyber-viper) by Wyz Caligo, [Evercold Knight](https://ffxiv.eorzeacollection.com/glamour/364479/evercold-knight) by Shira Xavalien, [supersonic](https://ffxiv.eorzeacollection.com/glamour/348696/supersonic) by Mio Mao, [Downy Utility](https://ffxiv.eorzeacollection.com/glamour/364482/downy-utility) by Valencia Wilzuun, [Wardancer](https://ffxiv.eorzeacollection.com/glamour/149977/wardancer) by Mio Meyi, [Jack of all Cards](https://ffxiv.eorzeacollection.com/glamour/341448/jack-of-all-cards) by Alitharas Barkundia, [No Title](https://ffxiv.eorzeacollection.com/glamour/361917/no-title) by Kkoro Cappuccino, [Makima](https://ffxiv.eorzeacollection.com/glamour/191189/makima-chainsaw-man) by Vivi Tsuchinoko, [Gone Fishing](https://ffxiv.eorzeacollection.com/glamour/313289/gone-fishing) by Elysia Vys, [Saint of Nymeia](https://ffxiv.eorzeacollection.com/glamour/241616/saint-of-nymeia) by Alitharas Barkundia, [Spider Lily](https://ffxiv.eorzeacollection.com/glamour/363522/s-p-i-d-e-r-l-i-l-y) by Vamp Valentine, [Avatar's Doll](https://ffxiv.eorzeacollection.com/glamour/226373/avatars-doll) by Valkariel Ilmare, [Elaina](https://ffxiv.eorzeacollection.com/glamour/276255/elaina--wandering-witch) by Valkariel Ilmare.

### Needed to run

- [Dalamud](https://github.com/goatcorp/Dalamud) and [XIVLauncher](https://github.com/goatcorp/FFXIVQuickLauncher) by goatcorp: make plugins possible
- [FFXIVClientStructs](https://github.com/aers/FFXIVClientStructs): the layout of the game's memory, including the record of its item search
- [MappingTheRealm](https://github.com/PunishXIV/MappingTheRealm), [AutoDuty](https://github.com/erdelf/AutoDuty), [Questionable](https://github.com/PunishXIV/Questionable) and Knightshopper: do the walking, the duties, the quests and the shopping

### Learned from

- [Glamaholic](https://github.com/caitlyn-gg/Glamaholic): where Eorzea Collection offers a glamour as data, and how to ask for it
- [CopyGlamour](https://github.com/aryvector/CopyGlamour): the layout of a copied page, and how the game marks the pieces of an outfit in the glamour dresser
- [Ktisis](https://github.com/ktisis-tools/Ktisis) (GPL-3.0): how to have the game draw a character for a plugin

Tailor's Errands is a fan project and is not affiliated with Square Enix. FINAL FANTASY XIV © SQUARE ENIX.
