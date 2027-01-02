using System.Collections.Generic;

namespace TailorsErrands.Automation;

/// <summary>Something that is for sale.</summary>
/// <param name="Id">Tells it from all others.</param>
/// <param name="Place">Its line in the game's window.</param>
/// <param name="Total">What the buyer pays for all of it, with tax.</param>
public sealed record Offer(ulong Id, int Place, uint Quantity, long Total);

public enum Subject
{
    /// <summary>Whatever the text says. The first time before something is bought, that is the price.</summary>
    Other,

    /// <summary>The character cannot wear it as they are now. That does not matter for a glamour.</summary>
    NotNow,

    /// <summary>The character can never wear it, or already has what it gives.</summary>
    NoUse,
}

/// <summary>A question of the game with a yes and a no.</summary>
/// <param name="WantsTick">It has a box that has to be ticked before it takes a yes.</param>
public sealed record Question(Subject Subject, string Text, bool WantsTick = false);

/// <summary>A market board and its windows. An interface so that a <see cref="ShoppingTrip"/> can be tested without the game. Call it on the main thread.</summary>
public interface IMarketBoard
{
    /// <summary>One is close enough to use.</summary>
    bool IsNear { get; }

    /// <summary>Its window is open and takes clicks.</summary>
    bool IsOpen { get; }

    /// <summary>The window with the offers for one item is open.</summary>
    bool ShowsOffers { get; }

    /// <summary>Something else that the player has to answer, or the question before a purchase. Null if there is none.</summary>
    Question? Question { get; }

    void Open();

    /// <summary>Looks for an item by its name. That takes the game a moment.</summary>
    void Search(uint item);

    /// <summary>Whether the last search is done and found an item.</summary>
    bool Found(uint item);

    /// <summary>Has the game show the offers for an item that was found.</summary>
    void Choose(uint item);

    /// <summary>What is for sale, without what the character cannot buy. Null while the game is still loading it.</summary>
    IReadOnlyList<Offer>? OffersFor(uint item);

    /// <summary>The game asks before it buys it.</summary>
    void Take(Offer offer);

    /// <summary>Ticks the box in the question.</summary>
    void Tick();

    void Answer(bool yes);

    void CloseOffers();

    void Close();
}
