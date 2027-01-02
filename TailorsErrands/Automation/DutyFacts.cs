using System.Linq;
using Lumina;
using Lumina.Excel.Sheets;

namespace TailorsErrands.Automation;

/// <summary>Who comes along to a duty. Never strangers, because they would not know who they play with.</summary>
public enum Company
{
    /// <summary>The game's own characters, with Duty Support.</summary>
    Npcs,

    /// <summary>Nobody has to, because level and number of players do not count.</summary>
    Alone,

    /// <summary>The player's own party.</summary>
    Party,
}

public enum DutyKind
{
    Dungeon,
    Trial,
    Raid,
}

/// <summary>What the game says about who can enter a duty.</summary>
/// <param name="Duty">A row in the ContentFinderCondition sheet.</param>
/// <param name="Level">At least, for the job the character has on.</param>
/// <param name="ItemLevel">At least, unless it is done alone. 0 if it does not matter.</param>
/// <param name="Party">How many players it is for.</param>
/// <param name="HasNpcs">It is part of Duty Support.</param>
/// <param name="IsOpen">It can be done without level sync and with any number of players.</param>
public sealed record DutyFacts(uint Duty, uint Territory, DutyKind Kind, uint Level, uint ItemLevel, int Party, bool HasNpcs, bool IsOpen)
{
    private const uint Current = 5; // the expansion whose duties always sync the level

    /// <returns>Null if it is nothing that can be done again and again.</returns>
    public static DutyFacts? Read(GameData game, uint duty)
    {
        if (game.GetExcelSheet<ContentFinderCondition>()!.GetRowOrDefault(duty) is not { ContentType.RowId: (2 or 4 or 5) and var type, TerritoryType.ValueNullable: { } territory } row)
            return null;
        var players = row.ContentMemberType.ValueNullable is { } member ? member.PartyCount * (member.TanksPerParty + member.HealersPerParty + member.MeleesPerParty + member.RangedPerParty) : 0;
        var members = game.GetSubrowExcelSheet<DawnContentParticipable>()!;
        var hasNpcs = game.GetExcelSheet<DawnContent>()!.Any(content => content.Content.RowId == duty && members.TryGetRow(content.RowId, out var npcs) && npcs.Count > 1);
        return new DutyFacts(duty, territory.RowId, type switch { 2 => DutyKind.Dungeon, 4 => DutyKind.Trial, _ => DutyKind.Raid }, row.ClassJobLevelRequired, row.ItemLevelRequired, players, hasNpcs,
            row.AllowUndersized && territory.ExVersion.RowId < Current);
    }

    /// <summary>Why it cannot be done this way at the moment. Empty if it can.</summary>
    public string Obstacle(Company with, IAdventurer me) => with switch
    {
        Company.Npcs when !this.HasNpcs => "This duty has no Duty Support.",
        Company.Alone when !this.IsOpen => "This duty does not allow it.",
        Company.Party when this.Party is 0 or > 8 => "This duty is for more than one party.",
        _ when me.Level == 0 => "Change to a job that fights first.",
        _ when me.Level < this.Level => $"Your job has to be level {this.Level}. It is level {me.Level}.",
        Company.Npcs when me.Party > 1 => "Leave your party first.",
        Company.Party when me.Party < this.Party => $"You need a full party of {this.Party} first{(me.Party > 1 ? $", and are {me.Party}" : string.Empty)}.",
        _ => string.Empty,
    };
}
