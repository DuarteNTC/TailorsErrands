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
  dresser, armoire, saddlebag and retainers do not have to be open: while they are closed, the plugin uses the record the game keeps for its own item search.
- Keeps the looks you imported.

## Planned

- Every way to get the missing pieces: duties, vendors, crafting, market board, events.
- The easiest plan for you, by your level, gil, currencies and unlocked duties.
- Other pieces with the same model when one is hard or impossible to get.
- Progress that updates by itself.

## Use

- `/errands` opens the window
- `/errands <link>` imports a look

The plugin asks Eorzea Collection once for each link you paste, the way a browser does. If the site still turns it away, it asks you to copy the page in your browser. It only reads your clipboard when you press **Paste**, and
while it waits for that page.

## For developers

`dotnet build TailorsErrands.slnx` builds the plugin and needs the .NET 10 SDK. `dotnet run -c Release` in `tools/Checks` tests the reading and
matching with the files of the installed game, without starting it. `dotnet run -c Release -- <output folder>` in `tools/Preview` draws the window to PNG files,
with the looks saved in the plugin's settings and made-up belongings.

## Credits

- [Eorzea Collection](https://ffxiv.eorzeacollection.com): the looks, by the players who made them.
- [Glamaholic](https://github.com/caitlyn-gg/Glamaholic): showed where the site offers a glamour as data, in which layout, and how to ask for it.
- [CopyGlamour](https://github.com/aryvector/CopyGlamour): showed the layout of a copied page, and how the game marks the pieces of an outfit in the glamour dresser.
- [FFXIVClientStructs](https://github.com/aers/FFXIVClientStructs): the layout of the game's memory, including the record of its item search.
- [LuminaSupplemental](https://github.com/Critical-Impact/LuminaSupplemental) (GPL-3.0): the list of items sold in the online store, in `store-items.json`. The events are read from the game.
