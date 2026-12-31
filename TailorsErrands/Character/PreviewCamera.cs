using System;
using System.Numerics;

namespace TailorsErrands.Character;

/// <summary>From where the player looks at the character. It follows the mouse softly, so a step of the wheel is not a jump.</summary>
/// <remarks>Lengths are in heights of the first view, which shows the whole character from the front. Right and up are positive.</remarks>
public sealed class PreviewCamera
{
    /// <summary>The whole character from the front, the way the game shows it first.</summary>
    public static readonly View Whole = new(0, 1, Vector2.Zero);

    /// <summary>The least and the most that is seen from top to bottom. The game's own windows stop at a sixth.</summary>
    public const float Nearest = 0.08f, Farthest = 5 / 3f;

    private const float Width = 0.6f; // of the picture, for a height of 1
    private const float PerPixel = MathF.PI / 720; // a quarter of a degree, less than half of what the game's own windows do
    private const float PerStep = 1.12f;
    private const float Delay = 0.08f; // seconds until about two thirds of the way are done

    private View goal = Whole;

    /// <param name="Angle">How far the character is turned, in radians.</param>
    /// <param name="Height">How much is seen from top to bottom.</param>
    /// <param name="Middle">The place in the middle of the picture.</param>
    public readonly record struct View(float Angle, float Height, Vector2 Middle);

    public View Now { get; private set; } = Whole;

    /// <summary>Whether it is at the first view and stays there.</summary>
    public bool ShowsWhole => this.Now == Whole && this.goal == Whole;

    /// <param name="pixels">How far the mouse went to the right.</param>
    public void Turn(float pixels) => this.goal = this.goal with { Angle = this.goal.Angle + (pixels * PerPixel) };

    /// <summary>Moves the character with the mouse, without a delay, as if the mouse held it.</summary>
    /// <param name="by">How far, in heights of the picture.</param>
    public void Move(Vector2 by)
    {
        // Not beyond what is seen from the farthest, or the character could get lost.
        var room = new Vector2(Width, 1) * (Farthest - this.goal.Height) / 2;
        var middle = Vector2.Clamp(this.goal.Middle - (by * this.goal.Height), -room, room);
        this.Now = this.Now with { Middle = this.Now.Middle + middle - this.goal.Middle };
        this.goal = this.goal with { Middle = middle };
    }

    /// <param name="steps">Steps of the mouse wheel, forwards is closer.</param>
    /// <param name="at">Where the mouse is, from the middle of the picture and in heights of it. The camera goes to what is there.</param>
    public void Zoom(float steps, Vector2 at)
    {
        var (_, before, middle) = this.goal;
        var height = Math.Clamp(before * MathF.Pow(PerStep, -steps), Nearest, Farthest);
        if (before < 1 && height > 0.99f)
            height = 1; // stops once the character is seen as a whole
        if (height < before)
        {
            middle += at * (before - height);
        }
        else if (height > before)
        {
            // Back the way it came, wherever the mouse is, so that the character stands in the middle at the end.
            var end = before < 1 ? 1 : Farthest;
            middle *= (end - height) / (end - before);
        }

        this.goal = this.goal with { Height = height, Middle = middle };
    }

    /// <summary>Goes back to the first view.</summary>
    public void Reset()
    {
        this.Now = this.Now with { Angle = MathF.IEEERemainder(this.Now.Angle, MathF.Tau) }; // the short way round
        this.goal = Whole;
    }

    /// <summary>Is at the first view at once.</summary>
    public void Restart() => this.Now = this.goal = Whole;

    /// <summary>Follows the mouse. Call it in every frame.</summary>
    public void Follow(float seconds)
    {
        var (now, end, part) = (this.Now, this.goal, 1 - MathF.Exp(-seconds / Delay));
        var height = now.Height * MathF.Pow(end.Height / now.Height, part);
        // The middle depends on the height, or the place under the mouse would not stay there on the way.
        var way = MathF.Abs(end.Height - now.Height) < Small(end) ? part : (height - now.Height) / (end.Height - now.Height);
        var next = new View(float.Lerp(now.Angle, end.Angle, part), height, Vector2.Lerp(now.Middle, end.Middle, way));
        var arrived = MathF.Abs(end.Angle - next.Angle) < 0.001f && MathF.Abs(end.Height - next.Height) < Small(end) && Vector2.Distance(end.Middle, next.Middle) < Small(end);
        this.Now = arrived ? end : next;

        // Less than a pixel.
        static float Small(View view) => view.Height / 2000;
    }
}
