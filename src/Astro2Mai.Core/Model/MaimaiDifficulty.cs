namespace Astro2Mai.Core.Model;

/// <summary>
/// maimai DX difficulty slots. The integer value is the ma2 file suffix
/// (e.g. Master => "_03") and the index into Music.xml notesData.
/// </summary>
public enum MaimaiDifficulty
{
    Basic = 0,
    Advanced = 1,
    Expert = 2,
    Master = 3,
    ReMaster = 4,
    Utage = 5,
}

public static class MaimaiDifficultyExtensions
{
    /// <summary>ma2 filename suffix, e.g. Master => "03".</summary>
    public static string Slot2(this MaimaiDifficulty d) => ((int)d).ToString("00");

    public static string DisplayName(this MaimaiDifficulty d) => d switch
    {
        MaimaiDifficulty.Basic => "Basic",
        MaimaiDifficulty.Advanced => "Advanced",
        MaimaiDifficulty.Expert => "Expert",
        MaimaiDifficulty.Master => "Master",
        MaimaiDifficulty.ReMaster => "Re:Master",
        MaimaiDifficulty.Utage => "Utage",
        _ => d.ToString(),
    };
}
