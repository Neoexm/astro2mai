using Astro2Mai.Core.Charts;
using Astro2Mai.Core.Metadata.Serialize;
using Astro2Mai.Core.Model;

namespace Astro2Mai.Core.Metadata;

/// <summary>Tunable Music.xml fields (defaults target an always-open custom song on SDEZ 1.66).
/// A <c>record</c> so the converter can <c>with</c>-override AddVersion/Version from the custom-version
/// options even when a caller (e.g. the GUI) supplies its own MusicOptions for title/artist/genre.</summary>
public sealed record MusicBuildOptions
{
    public int GenreId { get; init; } = 250;
    public string GenreName { get; init; } = "Custom";
    /// <summary>Internal version code; must be ≤ NowGameVersion (26000).</summary>
    public int Version { get; init; } = 25000;
    public IdStr AddVersion { get; init; } = new(24, "PRiSMPLUS");
    public IdStr NetOpenName { get; init; } = new(0, "Net000000");
    public IdStr ReleaseTag { get; init; } = new(1, "Ver1.00.00");
    /// <summary>Always-open unlock: eventName id 1 = 無期限常時解放.</summary>
    public IdStr EventAlwaysOpen { get; init; } = new(1, "無期限常時解放");
    /// <summary>Optional reading override for sortName (AstroDX packages have none).</summary>
    public string? SortNameOverride { get; init; }
    /// <summary>Optional title/artist overrides (GUI edits); fall back to the parsed metadata.</summary>
    public string? TitleOverride { get; init; }
    public string? ArtistOverride { get; init; }
}

/// <summary>Builds a complete <see cref="MusicData"/> (Music.xml) for a converted AstroDX song.</summary>
public static class MusicXmlBuilder
{
    public static MusicData Build(
        SimaiMetadata meta,
        MusicIdAllocation id,
        IReadOnlyList<(SimaiDifficulty diff, ChartConversionResult conv)> charts,
        MusicBuildOptions? options = null,
        double fallbackBpm = 0)
    {
        var o = options ?? new MusicBuildOptions();
        double bpm = meta.WholeBpm > 0 ? meta.WholeBpm : fallbackBpm; // no &wholebpm → the chart's own BPM

        var data = new MusicData
        {
            dataName = "music" + id.MusicId6,
            netOpenName = o.NetOpenName,
            releaseTagName = o.ReleaseTag,
            disable = false,
            longMusic = 0,
            name = new IdStr(id.MusicId, string.IsNullOrWhiteSpace(o.TitleOverride) ? meta.Title : o.TitleOverride!),
            rightsInfoName = new IdStr(0, ""),
            sortName = !string.IsNullOrWhiteSpace(o.SortNameOverride) ? o.SortNameOverride!
                     : (meta.RawFields.TryGetValue("sortName", out var sn) && sn.Trim().Length > 0 ? sn.Trim()
                     : (string.IsNullOrWhiteSpace(o.TitleOverride) ? meta.Title : o.TitleOverride!)),
            artistName = new IdStr(0, string.IsNullOrWhiteSpace(o.ArtistOverride) ? meta.Artist : o.ArtistOverride!),
            genreName = new IdStr(o.GenreId, o.GenreName),
            bpm = (int)Math.Round(bpm),
            version = o.Version,
            AddVersion = o.AddVersion,
            movieName = new IdStr(id.BaseId, meta.Title),
            cueName = new IdStr(id.BaseId, meta.Title),
            dresscode = false,
            eventName = o.EventAlwaysOpen,
            eventName2 = new IdStr(0, "解放なし"),
            subEventName = new IdStr(0, "解放なし"),
            lockType = 0,
            subLockType = 0,
            dotNetListView = true,
            utageKanjiName = "",
            comment = "",
            utagePlayStyle = 0,
            fixedOptions = new List<FixedOption> { FixedOption.None(), FixedOption.None(), FixedOption.None(), FixedOption.None() },
            jacketFile = "",
            thumbnailName = "",
            rightFile = "",
            priority = 0,
        };

        // Index the converted charts by slot.
        var bySlot = new Dictionary<MaimaiDifficulty, (SimaiDifficulty diff, ChartConversionResult conv)>();
        foreach (var c in charts)
            if (c.diff.Slot is { } slot) bySlot[slot] = c;

        // Emit all six slots (Basic..Utage); absent ones are present-but-disabled, as the game does.
        for (int s = 0; s <= 5; s++)
        {
            var slot = (MaimaiDifficulty)s;
            string path = $"{id.MusicId6}_{s:00}.ma2";

            if (bySlot.TryGetValue(slot, out var c))
            {
                data.notesData.Add(new Notes
                {
                    file = new NotesFile { path = path },
                    level = c.diff.Level,
                    levelDecimal = c.diff.LevelDecimal,
                    notesDesigner = new IdStr(0, string.IsNullOrWhiteSpace(c.diff.Designer) ? "-" : c.diff.Designer),
                    notesType = 0,
                    musicLevelID = MusicLevelId.Compute(c.diff.Level, c.diff.LevelDecimal),
                    maxNotes = c.conv.NoteCount,
                    isEnable = true,
                });
            }
            else
            {
                data.notesData.Add(new Notes
                {
                    file = new NotesFile { path = path },
                    level = 0,
                    levelDecimal = 0,
                    notesDesigner = new IdStr(0, ""),
                    notesType = 0,
                    musicLevelID = 0,
                    maxNotes = 0,
                    isEnable = false,
                });
            }
        }

        return data;
    }
}
