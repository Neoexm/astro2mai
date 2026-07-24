namespace Astro2Mai.Core.Metadata;

/// <summary>
/// Maps a chart level (integer + decimal) to the game's <c>musicLevelID</c>, per the decompiled
/// <c>MusicLevelID</c> enum: 1..7 =&gt; Lv1..Lv7, 8 =&gt; Lv7+, then +1 per half-step up to 24 =&gt; Lv15+.
/// A decimal of 7..9 is the "+" tier (e.g. 12.7 =&gt; "12+").
/// </summary>
public static class MusicLevelId
{
    public static bool IsPlus(int levelDecimal) => levelDecimal >= 7;

    public static int Compute(int level, int levelDecimal)
    {
        if (level <= 0) return 0;
        bool plus = IsPlus(levelDecimal);

        // Levels 1..6 have no "+" tier in maimai.
        if (level <= 6) return level;
        if (level == 7) return plus ? 8 : 7;      // Level7 / Level7P
        if (level >= 15) return plus ? 24 : 23;   // clamp at Level15 / Level15P

        // Levels 8..14: Level8=9, Level8P=10, Level9=11, ... +2 per whole level, +1 for plus.
        return 9 + (level - 8) * 2 + (plus ? 1 : 0);
    }

    /// <summary>Human-readable level label, e.g. (12,7) =&gt; "12+", (10,0) =&gt; "10".</summary>
    public static string Display(int level, int levelDecimal)
        => level <= 0 ? "-" : IsPlus(levelDecimal) ? $"{level}+" : level.ToString();
}
