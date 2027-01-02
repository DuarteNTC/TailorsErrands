using TailorsErrands.Pages;
using TailorsErrands.Ways;

namespace TailorsErrands.Windows;

/// <summary>Writes what has to be done before something, and the quests that are left for it.</summary>
public sealed class NeedView(Stage stage, Guidepost guidepost)
{
    private const float Indent = 29; // of the words next to a mark

    /// <returns>The next line.</returns>
    public float Draw(Need need, float left, float baseline, float end)
    {
        var state = guidepost.StateOf(need);
        if (state.Words.Length == 0)
            return baseline;
        var after = stage.State(state, left, baseline, end);
        if (Guidepost.ExplanationOf(need, state) is { Length: > 0 } explanation && stage.Points(left, baseline - 19, end - left, after - baseline))
            stage.Tooltip(explanation);
        return this.Quests(guidepost.QuestsFor(need, state), left, after, end);
    }

    /// <summary>Writes the quests a way leads through.</summary>
    /// <returns>The next line.</returns>
    public float DrawQuests(Way way, float left, float baseline, float end) => this.Quests(guidepost.QuestsTo(way), left - Indent, baseline, end);

    // A click shows the next one on the map.
    private float Quests((string Words, Location? Place) quests, float left, float baseline, float end)
    {
        if (string.IsNullOrEmpty(quests.Words))
            return baseline;
        var after = stage.Write(quests.Words, Style.Detail, Ink.Soft, left + Indent, baseline, end);
        if (quests.Place == null)
            return after;
        float top = baseline - 19, height = after - baseline;
        var (clicked, hovered, _) = stage.Area($"quest {quests.Words}", left + Indent - 4, top, end - left - Indent + 4, height);
        if (hovered)
            stage.Glow(new(left + Indent - 4, top), new(end, top + height), 8);
        if (clicked)
            guidepost.ShowOnMap(quests.Place);
        return after;
    }
}
