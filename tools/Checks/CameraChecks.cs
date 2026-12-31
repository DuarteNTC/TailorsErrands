using System;
using System.Linq;
using System.Numerics;
using TailorsErrands.Character;

/// <summary>The camera of the character, without a character.</summary>
internal static class CameraChecks
{
    private const float Frame = 1 / 60f;

    public static void Run(Action<string, object?, object?> check)
    {
        var camera = new PreviewCamera();
        var hat = new Vector2(0.05f, 0.4f); // from the middle of the picture, in heights of it
        Vector2 At(Vector2 mouse) => camera.Now.Middle + (mouse * camera.Now.Height);

        // The wheel
        var (place, largest, away, before) = (At(hat), 0f, 0f, 1f);
        camera.Zoom(1, hat);
        for (var i = 0; i < 60; i++)
        {
            camera.Follow(Frame);
            largest = MathF.Max(largest, before / camera.Now.Height);
            away = MathF.Max(away, Vector2.Distance(At(hat), place));
            before = camera.Now.Height;
        }

        check("a step of the wheel", $"{camera.Now.Height:0.000}", "0.893");
        check("no jump in any frame of it", largest is > 1 and < 1.025f, true);
        check("what is under the mouse stays there on the way", away < 0.0005f, true);
        for (var i = 0; i < 30; i++)
        {
            camera.Zoom(1, hat);
            camera.Follow(Frame);
            away = MathF.Max(away, Vector2.Distance(At(hat), place));
        }

        Wait(1);
        check("also when the wheel is turned quickly", away < 0.0005f, true);
        check("the closest", $"{camera.Now.Height:0.00}", "0.08");
        camera.Zoom(-9, new Vector2(-0.2f, -0.5f));
        Wait(1);
        check("on the way back with the mouse elsewhere, it still goes to the middle", camera.Now.Middle.Length() < 0.41f && camera.Now.Height < 1, true);
        for (var i = 0; i < 30 && camera.Now.Height < 1; i++)
        {
            camera.Zoom(-1, new Vector2(-0.2f, -0.5f));
            Wait(1);
        }

        check("then it stops at the whole character", camera.ShowsWhole, true);
        camera.Zoom(-1, Vector2.Zero);
        Wait(1);
        check("and goes on from there", $"{camera.Now.Height:0.00}", "1.12");
        camera.Zoom(-50, hat);
        Wait(1);
        check("the farthest", (camera.Now.Height, camera.Now.Middle), (PreviewCamera.Farthest, Vector2.Zero));

        // Half steps of finer wheels, and the same way at every frame rate
        camera.Restart();
        camera.Zoom(0.5f, Vector2.Zero);
        camera.Zoom(0.5f, Vector2.Zero);
        Wait(1);
        check("two half steps are one", $"{camera.Now.Height:0.000}", "0.893");
        var paths = new[] { 30, 60, 120, 240 }.Select(rate =>
        {
            camera.Restart();
            camera.Zoom(8, hat);
            camera.Turn(300);
            for (var i = 0; i < rate / 10; i++)
                camera.Follow(1f / rate);
            return $"{camera.Now.Height:0.000} {camera.Now.Angle:0.000}";
        }).Distinct().ToList();
        check("the same after a tenth of a second at 30, 60, 120 and 240 frames", string.Join(" or ", paths), paths[0]);

        // Turning
        camera.Restart();
        camera.Turn(720);
        Wait(1);
        check("half a turn", $"{camera.Now.Angle * 180 / MathF.PI:0}", "180");
        camera.Turn(720 * 6);
        Wait(1);
        camera.Turn(200);
        Wait(1);
        camera.Zoom(12, hat);
        Wait(1);
        camera.Reset();
        check("back from three and a half turns and 50 degrees", $"{MathF.Abs(camera.Now.Angle) * 180 / MathF.PI:0}", "130");
        Wait(1);
        check("the first view again", camera.ShowsWhole, true);

        // Moving
        camera.Zoom(6, Vector2.Zero);
        Wait(1);
        place = At(Vector2.Zero);
        camera.Move(new Vector2(0.1f, -0.2f));
        check("it follows the hand at once", Vector2.Distance(At(new Vector2(0.1f, -0.2f)), place) < 0.0001f, true);
        camera.Move(new Vector2(50, 50));
        camera.Zoom(-2, Vector2.Zero);
        camera.Move(new Vector2(50, 50));
        Wait(1);
        check("but not out of reach", Vector2.Abs(camera.Now.Middle).X <= 0.5f && Vector2.Abs(camera.Now.Middle).Y <= 0.84f, true);
        camera.Restart();
        camera.Move(new Vector2(50, -50));
        check("the whole character cannot leave the picture", $"{camera.Now.Middle.X:0.00} {camera.Now.Middle.Y:0.00}", "-0.20 0.33");
        camera.Zoom(-1, Vector2.Zero);
        Wait(1);
        check("numbers stay numbers", float.IsFinite(camera.Now.Height + camera.Now.Angle + camera.Now.Middle.Length()), true);

        void Wait(float seconds)
        {
            for (var i = 0; i < seconds / Frame; i++)
                camera.Follow(Frame);
        }
    }
}
