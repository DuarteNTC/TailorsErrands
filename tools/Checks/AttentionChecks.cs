using System;
using TailorsErrands.Character;

/// <summary>Whether the character stays in its box while the player looks at it.</summary>
internal static class AttentionChecks
{
    private const long Frame = 16;

    public static void Run(Action<string, object?, object?> check)
    {
        long now = 1_000;
        var attention = new Attention();
        void Look(int frames)
        {
            for (var i = 0; i < frames; i++, now += Frame)
            {
                attention.Pass();
                attention.Ask(now);
            }
        }

        string Leave(long time)
        {
            for (var end = now + time; now < end; now += Frame)
                attention.Pass();
            return $"{attention.IsThere(now)} {attention.WasThere(now, 5_000)}";
        }

        check("nobody has looked yet", Leave(100), "False False");
        Look(100);
        check("somebody looks", attention.IsThere(now), true);
        var stayed = true;
        for (var i = 0; i < 20; i++)
        {
            now += 900; // the whole game stands still
            attention.Pass();
            stayed &= attention.IsThere(now);
            Look(3);
        }

        check("the game stands still again and again", stayed, true);
        check("a few frames without a look", Leave(400), "True True");
        check("the player left", Leave(300), "False True");
        check("for good", Leave(5_000), "False False");
        Look(1);
        check("and came back", attention.IsThere(now), true);
    }
}
