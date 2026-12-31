using System.Collections.Generic;

namespace TailorsErrands.Plates;

public enum PlateWindowState
{
    /// <summary>The glamour dresser is not open.</summary>
    Closed,

    /// <summary>The glamour dresser is open and can show the plates.</summary>
    Dresser,

    /// <summary>The plates were open before the glamour dresser. It can only show them once they are closed.</summary>
    PlatesInTheWay,

    /// <summary>The game is still opening or loading something.</summary>
    Busy,

    /// <summary>The plates are open next to the glamour dresser and can be changed.</summary>
    Plates,
}

/// <summary>The game's windows for the glamour dresser and its plates. An interface so that <see cref="PlateMaker"/> can be tested without the game.</summary>
public interface IPlateWindow
{
    PlateWindowState State { get; }

    bool ArmoireLoaded { get; }

    /// <summary>The game shows a question or a message about the plate. It takes no changes until the player has answered.</summary>
    bool Asks { get; }

    /// <summary>The game has not finished the last changes yet.</summary>
    bool Changing { get; }

    /// <summary>The plate in the window has changes that are not saved.</summary>
    bool Unsaved { get; }

    /// <summary>The plate in the window, counted from 0.</summary>
    int Selected { get; }

    /// <summary>What the window shows, with changes that are not saved.</summary>
    IReadOnlyList<PlateSlot> Current { get; }

    /// <summary>A plate as it was saved.</summary>
    IReadOnlyList<PlateSlot> Saved(int plate);

    /// <summary>What is in the glamour dresser and the armoire. Null while the game does not have the glamour dresser at hand.</summary>
    IReadOnlyCollection<StoredPiece>? Stored();

    /// <summary>Items in the player's inventory, and how many of each.</summary>
    IReadOnlyDictionary<uint, int> Inventory();

    void OpenPlates();

    /// <summary>Has the game ask the server for what is in the armoire.</summary>
    void OpenArmoire();

    /// <summary>If the plate in the window has changes that are not saved, the game asks what to do with them first.</summary>
    void Select(int plate);

    void Put(int slot, StoredPiece piece);

    void Clear(int slot);

    /// <returns>False if the player does not have this dye, or may not dye the piece yet.</returns>
    bool Dye(int slot, Dyeing dyeing);

    /// <summary>The game asks the player before it saves the plate.</summary>
    void Save();
}
