using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using TailorsErrands.Gallery;

/// <summary>What the gallery drew in the last frame: the places that react to the mouse, by name, and its words.</summary>
internal sealed unsafe class Places
{
    private readonly List<Entry> areas = [];
    private readonly List<Entry> words = [];

    public Places(Easel easel)
    {
        easel.Seen = this.See;
        easel.Wrote = (text, from, to) => this.words.Add(Cut(text, from, to));
    }

    /// <param name="Layer">What lies on top of the page is not in its way.</param>
    private sealed record Entry(string Name, Vector2 From, Vector2 To, float End, string Layer)
    {
        public bool IsVisible => this.To.X > this.From.X && this.To.Y > this.From.Y;
    }

    public void Clear()
    {
        this.areas.Clear();
        this.words.Clear();
    }

    public void See(string id, Vector2 from, Vector2 to) => this.areas.Add(Cut(id, from, to));

    public bool Has(string name) => this.areas.Any(area => area.Name == name && area.IsVisible);

    public int Count(string name) => this.areas.Count(area => area.Name == name && area.IsVisible);

    /// <summary>On the screen, without what is scrolled out of sight.</summary>
    /// <param name="number">Some are there several times.</param>
    public (Vector2 From, Vector2 To) Find(string name, int number = 0)
        => this.areas.Where(area => area.Name == name && area.IsVisible).ElementAtOrDefault(number) is { } found ? (found.From, found.To)
            : throw new InvalidOperationException($"There is no \"{name}\" number {number}, only {string.Join(", ", this.areas.Where(area => area.IsVisible).Select(area => area.Name).Distinct())}");

    public bool Says(string text) => this.words.Any(word => word.IsVisible && word.Name.Contains(text, StringComparison.Ordinal));

    /// <summary>Words that run into each other, or over the right edge of what they start in.</summary>
    public List<string> Overlaps()
    {
        var found = new List<string>();
        var shown = this.words.Where(word => word.IsVisible).ToList();
        foreach (var (i, word) in shown.Index())
        {
            found.AddRange(shown.Skip(i + 1).Where(other => other.Layer == word.Layer && Touch(word, other)).Select(other => $"\"{word.Name}\" runs into \"{other.Name}\""));
            var middle = (word.From.Y + word.To.Y) / 2;
            found.AddRange(this.areas.Where(area => area.IsVisible && area.Layer == word.Layer && middle > area.From.Y && middle < area.To.Y && word.From.X >= area.From.X && word.From.X < area.To.X && word.End > area.End + 1)
                .Select(area => $"\"{word.Name}\" runs out of \"{area.Name}\""));
        }

        return [.. found.Distinct()];
    }

    private static bool Touch(Entry a, Entry b) => MathF.Min(a.To.X, b.To.X) - MathF.Max(a.From.X, b.From.X) > 1 && MathF.Min(a.To.Y, b.To.Y) - MathF.Max(a.From.Y, b.From.Y) > 2;

    private static Entry Cut(string name, Vector2 from, Vector2 to)
    {
        var list = ImGui.GetWindowDrawList();
        var owner = Marshal.PtrToStringUTF8((nint)list.OwnerName) ?? string.Empty;
        var layer = owner.Contains("Tooltip", StringComparison.Ordinal) || owner.StartsWith("##Popup", StringComparison.Ordinal) ? owner
            : owner.Contains("/notice_", StringComparison.Ordinal) || owner.Contains("/question_", StringComparison.Ordinal) || owner.Contains("/removal_", StringComparison.Ordinal) ? "slip" : "page";
        return new Entry(name, Vector2.Max(from, list.GetClipRectMin()), Vector2.Min(to, list.GetClipRectMax()), to.X, layer);
    }
}
