using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

/// <summary>Finds texts that run into each other or over the edge of a button. That depends on the size of the window.</summary>
internal sealed unsafe class Overlaps
{
    private readonly Dictionary<(float U, float V), char> letters = []; // by their place in the texture
    private readonly int textures;

    public Overlaps(ImFontAtlasPtr fonts)
    {
        this.textures = fonts.Textures.Size;
        for (var i = 0; i < fonts.Fonts.Size; i++)
        {
            foreach (var glyph in fonts.Fonts[i].GlyphsWrapped().DataSpan)
                this.letters.TryAdd((glyph.U0, glyph.V0), (char)glyph.Codepoint);
        }
    }

    private sealed record Thing(string Words, Vector2 From, Vector2 To);

    /// <param name="art">The texture with the buttons and marks.</param>
    /// <param name="parts">Where they are in it.</param>
    /// <param name="cover">Where the slip of paper is in it that hides what is below.</param>
    public List<string> Find(ImDrawDataPtr data, ImTextureID art, IReadOnlyList<(Vector2 From, Vector2 To)> parts, (Vector2 From, Vector2 To) cover)
    {
        List<Thing> texts = [], things = [];
        var found = new List<string>();
        for (var l = 0; l < data.CmdListsCount; l++)
        {
            var list = new ImDrawListPtr(data.CmdLists[l]);
            var owner = Marshal.PtrToStringUTF8((nint)list.OwnerName) ?? string.Empty;
            if (owner.Contains("Tooltip", StringComparison.Ordinal) || owner.StartsWith("##Popup", StringComparison.Ordinal))
                continue; // they lie on top of the page on purpose
            for (var c = 0; c < list.CmdBuffer.Size; c++)
            {
                var cmd = list.CmdBuffer[c];
                var isText = (int)cmd.TextureId.Handle <= this.textures;
                for (var e = 0; (isText || cmd.TextureId == art) && e + 5 < cmd.ElemCount;)
                {
                    int At(int i) => list.IdxBuffer[(int)cmd.IdxOffset + e + i];
                    if (At(3) != At(0) || At(4) != At(2))
                    {
                        e += 3; // not a rectangle
                        continue;
                    }

                    ImDrawVert a = list.VtxBuffer[(int)cmd.VtxOffset + At(0)], b = list.VtxBuffer[(int)cmd.VtxOffset + At(2)];
                    e += 6;
                    Vector2 from = Vector2.Max(a.Pos, new(cmd.ClipRect.X, cmd.ClipRect.Y)), to = Vector2.Min(b.Pos, new(cmd.ClipRect.Z, cmd.ClipRect.W)), middle = (a.Uv + b.Uv) / 2;
                    if (to.X <= from.X || to.Y <= from.Y)
                        continue;
                    if (isText && this.letters.TryGetValue((a.Uv.X, a.Uv.Y), out var letter))
                        Add(texts, new Thing($"{letter}", from, to), 12);
                    else if (!isText && parts.Any(IsHere))
                        Add(things, new Thing(string.Empty, from, to), 0.1f); // wide ones are made of three
                    else if (!isText && IsHere(cover))
                    {
                        // What comes from here on lies on the slip of paper, and has nothing to do with the page below.
                        texts.RemoveAll(text => Touch(text, new Thing(string.Empty, from, to)));
                        Compare();
                    }

                    bool IsHere((Vector2 From, Vector2 To) part) => middle.X > part.From.X && middle.X < part.To.X && middle.Y > part.From.Y && middle.Y < part.To.Y;
                }
            }
        }

        Compare();
        return found;

        void Compare()
        {
            foreach (var (i, text) in texts.Index())
            {
                found.AddRange(texts.Skip(i + 1).Where(other => Touch(text, other)).Select(other => $"\"{text.Words}\" runs into \"{other.Words}\""));
                // Square buttons lie on top of the texts on purpose.
                if (things.Any(thing => Touch(text, thing) && MathF.Abs(thing.To.X - thing.From.X - thing.To.Y + thing.From.Y) > 2 && !Contains(thing, text)))
                    found.Add($"\"{text.Words}\" runs over the edge of a button");
            }

            texts.Clear();
            things.Clear();
        }

        static bool Touch(Thing a, Thing b) => MathF.Min(a.To.X, b.To.X) - MathF.Max(a.From.X, b.From.X) > 1 && MathF.Min(a.To.Y, b.To.Y) - MathF.Max(a.From.Y, b.From.Y) > 1;

        static bool Contains(Thing outer, Thing inner) => inner.From.X >= outer.From.X && inner.From.Y >= outer.From.Y && inner.To.X <= outer.To.X && inner.To.Y <= outer.To.Y;

        // Joins what follows on the same line: letters to a text, and the ends and the middle of a button.
        static void Add(List<Thing> all, Thing next, float gap)
        {
            var last = all.LastOrDefault() ?? next;
            var (step, height) = (next.From.X - last.To.X, last.To.Y - last.From.Y);
            if (last != next && step > -MathF.Max(3, height / 3) && step < gap && next.From.Y < last.To.Y && next.To.Y > last.From.Y) // some letters reach over others
                all[^1] = new Thing(last.Words + (step > height / 6 ? " " : string.Empty) + next.Words, Vector2.Min(last.From, next.From), Vector2.Max(last.To, next.To));
            else
                all.Add(next);
        }
    }
}
