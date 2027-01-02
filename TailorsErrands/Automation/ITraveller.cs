namespace TailorsErrands.Automation;

/// <summary>Brings the character somewhere. Call it on the main thread.</summary>
public interface ITraveller
{
    /// <summary>Whether there is somebody who can do that.</summary>
    bool IsThere { get; }

    bool IsOnTheWay { get; }

    /// <summary>What the character does on the way, such as teleporting. Empty if that is not known.</summary>
    string Status { get; }

    /// <summary>Somebody ended the last trip on the way. That is most likely the player, who wants to move the character themselves.</summary>
    bool WasStopped { get; }

    /// <summary>Why the last trip did not work out. Empty if it did.</summary>
    string Problem { get; }

    /// <summary>To the market board of this city, or to the nearest one if it has none.</summary>
    void GoToBoard();

    /// <param name="world">A row in the World sheet.</param>
    void GoToWorld(uint world);

    /// <param name="person">A row in the ENpcBase sheet.</param>
    void GoToPerson(uint person);

    void Stop();
}
