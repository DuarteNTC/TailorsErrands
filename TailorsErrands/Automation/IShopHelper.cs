namespace TailorsErrands.Automation;

/// <summary>What became of something that was asked of a <see cref="IShopHelper"/>.</summary>
public enum Order
{
    /// <summary>It is on it.</summary>
    Begun,

    /// <summary>It cannot buy this from that person, but everything else is fine.</summary>
    NotThere,

    /// <summary>It does not do anything for us. <see cref="IShopHelper.Problem"/> says why.</summary>
    Refused,
}

/// <summary>Goes to somebody who sells things, and buys there. Call it on the main thread.</summary>
public interface IShopHelper
{
    bool IsThere { get; }

    /// <summary>Why it could not start right now. Empty if it could.</summary>
    string Obstacle { get; }

    /// <summary>It is busy with the last order.</summary>
    bool IsBusy { get; }

    /// <summary>Why the last order did not work out. Empty if it did.</summary>
    string Problem { get; }

    /// <param name="total">How many the character should have at the end, with those they have already.</param>
    /// <param name="person">A row in the ENpcBase sheet.</param>
    Order Buy(Purse purse, uint item, uint total, uint person);

    /// <summary>Stops what it does for us, and nothing else.</summary>
    void Stop();
}
