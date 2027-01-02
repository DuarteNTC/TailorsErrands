namespace TailorsErrands.Character;

/// <summary>
/// Whether somebody still looks at something that has to be asked for in every frame. Time alone does not tell: when the whole game stands still for a moment,
/// nobody asks either.
/// </summary>
public sealed class Attention
{
    private const int Frames = 10;
    private const long Moment = 500; // milliseconds

    private long last = long.MinValue;
    private int missed;

    public void Ask(long now) => (this.last, this.missed) = (now, 0);

    /// <summary>Call this once in every frame.</summary>
    public void Pass() => this.missed = this.missed > Frames ? this.missed : this.missed + 1;

    public bool IsThere(long now) => this.last != long.MinValue && (this.missed <= Frames || now - this.last < Moment);

    /// <summary>It was there, and not too long ago.</summary>
    public bool WasThere(long now, long ago) => this.IsThere(now) || (this.last != long.MinValue && now - this.last < ago);
}
