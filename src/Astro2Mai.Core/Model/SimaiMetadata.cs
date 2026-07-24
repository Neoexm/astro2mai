namespace Astro2Mai.Core.Model;

/// <summary>One difficulty parsed from a simai <c>maidata.txt</c> (an <c>&amp;inote_N</c> block).</summary>
public sealed class SimaiDifficulty
{
    /// <summary>The simai index N from <c>&amp;inote_N</c> / <c>&amp;lv_N</c> (1..7).</summary>
    public int SimaiIndex { get; init; }

    /// <summary>The maimai slot this maps to, or null for simai Easy (index 1), which has no DX slot.</summary>
    public MaimaiDifficulty? Slot { get; init; }

    /// <summary>Raw level text as authored, e.g. "12+", "10", "13.7".</summary>
    public string LevelText { get; init; } = "";

    /// <summary>Integer level portion (e.g. 12 for "12+").</summary>
    public int Level { get; init; }

    /// <summary>Decimal portion 0..9 for Music.xml (e.g. "+" =&gt; 7, "13.5" =&gt; 5).</summary>
    public int LevelDecimal { get; init; }

    /// <summary>Per-difficulty chart designer from <c>&amp;des_N</c> (falls back to global &amp;des).</summary>
    public string Designer { get; init; } = "";

    /// <summary>True when an <c>&amp;inote_N</c> block exists and is non-empty (has real chart data).</summary>
    public bool HasChart { get; init; }

    /// <summary>The raw inote block text (unparsed chart body).</summary>
    public string InoteRaw { get; init; } = "";
}

/// <summary>Header + difficulty metadata parsed from a simai <c>maidata.txt</c>.</summary>
public sealed class SimaiMetadata
{
    public string Title { get; init; } = "";
    public string Artist { get; init; } = "";
    /// <summary>Global chart designer (<c>&amp;des</c>), used when a per-difficulty designer is absent.</summary>
    public string Designer { get; init; } = "";
    public string ShortId { get; init; } = "";
    public string Genre { get; init; } = "";
    /// <summary>e.g. "SD" (standard) or "DX". From <c>&amp;cabinet</c>.</summary>
    public string Cabinet { get; init; } = "";
    /// <summary>Source game version string, e.g. "maimai MiLK". From <c>&amp;version</c>.</summary>
    public string SourceVersion { get; init; } = "";
    public double WholeBpm { get; init; }
    /// <summary>Audio offset in seconds from <c>&amp;first</c> (0 if absent).</summary>
    public double FirstOffsetSeconds { get; init; }
    public string ChartConverter { get; init; } = "";

    public List<SimaiDifficulty> Difficulties { get; init; } = new();

    /// <summary>Difficulties that have real chart data and a valid maimai slot.</summary>
    public IEnumerable<SimaiDifficulty> PlayableDifficulties
        => Difficulties.Where(d => d.HasChart && d.Slot is not null);

    /// <summary>Raw &amp;key=value pairs that weren't specially handled (kept for diagnostics).</summary>
    public Dictionary<string, string> RawFields { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}
