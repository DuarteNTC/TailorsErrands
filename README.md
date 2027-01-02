# Tailor's Errands

Paste a look you like and find out how to get every piece.

A [Dalamud](https://github.com/goatcorp/Dalamud) plugin for FINAL FANTASY XIV. You give it the link of a glamour on
[Eorzea Collection](https://ffxiv.eorzeacollection.com), and it turns the look into a list of errands.

> Early development, not released yet.

## What works

- Reads a look from its link, or from its page copied in the browser with Ctrl+A and Ctrl+C.
- Finds every piece and both dyes in the game data, and says which ones it does not know.
- Shows which pieces are from the online store and which are from an event, and from which one.
- Shows which pieces you already own and where: glamour dresser, armoire, equipped, armoury chest, inventory, saddlebag, or which retainer. The glamour
  dresser, armoire, saddlebag and retainers do not have to be open: while they are closed, the plugin uses the record the game keeps for its own item
  search. The game does not keep that record up to date for the armoire, so the plugin remembers what was in there when you last opened it.
- Shows the best way to get each piece you lack. A click on the piece lists all of them: vendors, trades, the market board, recipes, quests, duties with
  the chance of a drop, levequests, achievements, FATEs, retainer ventures, events, the online store and more. You see what it costs, who has it and where
  they are, and what has to be done first, such as a quest, with a mark for what your character did already. What is easiest for your character comes first.
  Buttons open the game's map, crafting log and Duty Finder at the right place. Where a piece comes in a coffer or is traded for a token, a click on that
  tells how to get it.
- Shows what a piece costs on the market board right now, with the tax, and since when that price is known. It names your own world, or another one where
  you save enough for the trip, and says so if nobody in your region sells the piece. The prices are from [Universalis](https://universalis.app), where players share what
  they see on the market board. If it does not answer, the errands work without them.
- Plans the errands for a whole look, in the tab next to its pieces: what you can do now, what needs something else first, and what is only there during an
  event, for real money or not at all. The plan goes by your level, gil and currencies, by your quests and duties, and by where you have been.
  - One trip or duty is good for as many pieces as possible, and another piece that looks the same takes the place of one that is harder to get.
  - What has to be traded in comes before the trade, gil and currencies are only spent once, and a trip only for dyes comes last.
  - What there is to buy on the market board is one errand, sorted by world, with the sum. A piece that costs little there comes before one that takes many duties.
  - The plan changes by itself with what you get. How long something takes is a rough guess.
- Runs errands for you, with a button next to them in the plan and on the page about a piece. If an errand brings several things, you choose which ones you want. It first asks what only you can decide. Then a page shows how it goes, with a **Stop** button, and `/errands stop`
  ends it, too. If something is in the way, such as full bags, it stops by itself and says why.
  - **Buy** on the market board goes to one and buys what the plan says, on another world if the best offer is there, and comes back. You choose how much that may cost: what the plan
    says, or up to 10% or 25% more. It only pays if the game asks for exactly the price from the list.
    If the game warns that you cannot equip a piece right now, it buys it anyway, because a glamour fits every job. In a city with a market board it does not teleport.
  - **Buy** and **Trade** at a vendor go there and pay, with gil, seals, scrips, tomestones and most other currencies. This needs the plugin Knightshopper, which has to allow it once:
    type `/knightshopper`, open its settings and add `TailorsErrands` under IPC. Where you have to hand over something else, such as books, totems or several things at once,
    **Go there** takes you to the person, and you do the trade yourself.
  - **Do the quests** has the plugin [Questionable](https://github.com/PunishXIV/Questionable) play the quests that give a piece, or those that somebody wants done before they sell it,
    one after the other. If a quest lets you choose a reward, the plugin takes the piece you want. Some quests need you for a step, a higher level or another job.
  - **Run it** has a duty done again and again until you have everything from it. You choose how to play: with the game's own characters (Duty Support), alone without
    level sync, or with your own party. It never looks for strangers. Where the game wants to know who gets something, it rolls only for what you want.
    To take over in the middle, stop AutoDuty or leave the duty: that ends the errand, too.
  - Your character walks and travels with the plugin [MappingTheRealm](https://github.com/PunishXIV/MappingTheRealm), and [AutoDuty](https://github.com/erdelf/AutoDuty) plays the duties.
    Without the first one, you can open a market board yourself, and it buys there. In AutoDuty this has a profile of its own, `TailorsErrands`, so your settings stay as they are.
- Says when you have another piece that looks the same, and lists all that do. **Use it** puts that one into the look instead.
- **Sync** reads everything again and lists every storage: which ones are up to date, when the others were last read, and what to open. It opens and closes
  the saddlebag by itself. The rest gets its mark when you open it.
- Comes in two designs, and the gear in the window changes from one to the other. Both do the same.
  - **The book** is a tailor's book with the looks as cards.
  - **Gallery and route** shows the looks as large pictures. The errands for a look are a thread on a map, which goes from one place to the next, and next to it
    is the list with the buttons. It comes in five colours.
- Keeps the looks you imported in a catalog, with a search by name, author or piece. To remove one in the gallery, hold Ctrl and click it, or press **Remove look** on
  its page. It asks you first. In the book, hold Ctrl and click **Remove look** on the page.
- Shows your own character in a look, drawn by the game itself. Only you see it, and your real character does not change. Slots the look does not name stay
  empty, fashion accessories are not shown, and there is no preview in duties, cutscenes and group pose. The first time also makes the picture for the catalog.
  Drag to turn the character, drag with the right button to move it, and use the wheel to zoom in on what the mouse points at. A right click shows it as a
  whole again.
- The **atelier**, behind the scissors on the left of the book and at the top of the gallery, makes looks of your own from every piece in the game, whether you have it or not. Choose a place around
  your character, then a piece and its dyes. Clothes and accessories fit every job as a glamour, only weapons and tools belong to one. You can search by name, and filter by job, by what takes a dye and by what you own. Pieces your character can
  not wear because of its race or sex are left out. Your work is saved in the catalog by itself. **Edit** on an imported look changes a copy of it.
- **Export** gives a look of your own to others. **Copy as text** makes a text for a friend, who copies it and presses **Paste**. For Eorzea Collection, which
  has no way for a program to hand something in, it lists the names of all pieces and dyes in the order of the site. Click a line to copy it.
- Lets you leave out what you do not like: hold Ctrl and click a piece of a look to remove it. It moves to a tab of its own, **Removed**, and **Put back** returns it to
  its place. Your character, the count on the card, the errands and the glamour plate go by the pieces that are left.
- Puts a look on one of your 20 glamour plates once you have its pieces. Press **Craft glamour plate** on its page, open your glamour dresser and choose the
  plate. You see beforehand which dyes this uses up and which ones you lack. The plugin then fills the plate in the game's own window, with pieces from the
  glamour dresser and the armoire and dyes from your inventory. The game asks before it saves the plate, and only you answer that. Hold Ctrl on the button to
  leave off the pieces you do not have.

The plugin only does something in the game when you press the button for it: fill a glamour plate, run an errand, open the saddlebag for a moment or another window of the game.
Everything else only reads. To let a program play for you is against the terms of FINAL FANTASY XIV, so you run errands this way at your own risk.

## Planned

- More kinds of errands that the plugin runs for you, such as handing over books and totems.

## Use

- `/errands` opens the window
- `/errands <link>` imports a look
- `/errands stop` ends the errand that the plugin is running for you
- Drag the window by its title or any free place at its edge, and pull at the lower right corner to change its size.
- The gear opens the settings: the design, more sizes, a lock for the window and the switch for the market board prices. It is on the left of the book and at the
  top right of the gallery. A right click next to everything that reacts to the mouse opens them, too. Each design remembers its own size.

The plugin asks Eorzea Collection once for each link you paste, the way a browser does. If the site still turns it away, it asks you to copy the page in your browser. It only reads your clipboard when you press **Paste**, and
while it waits for that page.

For the prices it asks Universalis when you open a look or a piece, once for everything in it, and remembers the answer for half an hour. It sends the numbers of the
items and of your world, and nothing about you or your character. To switch that off, open the settings with the gear and take the mark off **Market board prices from Universalis**.

## For developers

`python tools/make_art.py` cuts the design of the book, `design/window.png`, into the parts the plugin draws. The gallery in `TailorsErrands/Gallery` has no pictures of its own, it is drawn from shapes in the code. `python tools/make_data.py` makes
`Data/sources.json`, the list of what the game's own data does not tell about getting things. It needs the lists of LuminaSupplemental, see the top of the file.

`dotnet build TailorsErrands.slnx` builds the plugin and needs the .NET 10 SDK. `dotnet run -c Release` in `tools/Checks` tests the reading and
matching, the ways to get every piece and the errands for whole looks with the files of the installed game, without starting it. For the steps to a glamour
plate and for the errands that the plugin runs, it has stand-ins for the game's windows and the other plugins. The prices in it are made up, so it asks nobody and buys nothing.
`dotnet run -c Release -- <output folder> [size] [names]` in `tools/Preview` draws the window to PNG files, with the looks saved in the plugin's settings and made-up belongings.
It tries the clicks that remove pieces from a look, those on its errands and on one that the plugin runs, those on the page about a piece and those that make a look in the atelier,
and what the mouse does with the character. It also reports texts that run into each other. Try a small size too, such as `0.45`. With `none` as the folder it only reports, and with
the beginning of some names, such as `run-,errands-`, it only draws those. The pictures of the gallery start with `g-` and are only made when asked for, such as with `g-home,g-errands`.

## Credits

- [Eorzea Collection](https://ffxiv.eorzeacollection.com): the looks, by the players who made them.
- [Glamaholic](https://github.com/caitlyn-gg/Glamaholic): showed where the site offers a glamour as data, in which layout, and how to ask for it.
- [CopyGlamour](https://github.com/aryvector/CopyGlamour): showed the layout of a copied page, and how the game marks the pieces of an outfit in the glamour dresser.
- [Ktisis](https://github.com/ktisis-tools/Ktisis) (GPL-3.0): its pose preview showed how to have the game draw a character for a plugin.
- [Fira Sans Condensed](https://github.com/mozilla/Fira) (OFL-1.1): the letters in the window.
- [FFXIVClientStructs](https://github.com/aers/FFXIVClientStructs): the layout of the game's memory, including the record of its item search.
- [Universalis](https://universalis.app): the prices on the market board, by the players who share them.
- [MappingTheRealm](https://github.com/PunishXIV/MappingTheRealm), [AutoDuty](https://github.com/erdelf/AutoDuty), [Questionable](https://github.com/PunishXIV/Questionable) and Knightshopper: bring your character to where an errand is, through duties and quests, and buy from vendors.
- [LuminaSupplemental](https://github.com/Critical-Impact/LuminaSupplemental) (GPL-3.0): what drops where, what the online store sells, names of events and some
  people the game places by script, in `sources.json`. Everything else about getting a piece is read from the game.
