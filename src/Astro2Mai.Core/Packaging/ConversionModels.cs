using Astro2Mai.Core.Charts;
using Astro2Mai.Core.Metadata;
using Astro2Mai.Core.Model;

namespace Astro2Mai.Core.Packaging;

/// <summary>Everything needed to convert one AstroDX package into a staged option package.</summary>
public sealed class ConversionOptions
{
    /// <summary>Staging root the package is built into.</summary>
    public string OutputDir { get; set; } = "";
    /// <summary>Target loading path. Stock (default) works without AquaMai; AquaMai uses loose-asset hooks.</summary>
    public OutputMode Mode { get; set; } = OutputMode.Stock;
    /// <summary>Game data dir (StreamingAssets or a single A000) — used to scan existing ids and find a donor.</summary>
    public string? GameDataDir { get; set; }
    /// <summary>Explicit donor acb; otherwise auto-located under the game's SoundData.</summary>
    public string? DonorAcbPath { get; set; }
    /// <summary>Null → decide from &amp;cabinet (SD → Standard).</summary>
    public ChartKind? ChartKindOverride { get; set; }
    public int IdBandStart { get; set; } = 7000;
    public int IdBandEnd { get; set; } = 7999;
    /// <summary>Explicit id (skips allocation) if set and free.</summary>
    public int? ForcedMusicId { get; set; }
    public CustomGenreOptions Genre { get; set; } = new();
    /// <summary>The "Custom" version category (music-select VERSION filter tab, sorted newest).</summary>
    public CustomVersionOptions Version { get; set; } = new();
    /// <summary>Emit the Custom version entry + tab-title image so the song appears under a "Custom" version.</summary>
    public bool BuildCategory { get; set; } = true;
    public double? PreviewStartSec { get; set; }
    public double? PreviewLengthSec { get; set; }
    public bool BuildAudio { get; set; } = true;
    public bool BuildJacket { get; set; } = true;
    public bool BuildMovie { get; set; } = true;
    /// <summary>Encrypt HCA with the maimai type-56 key to match the official format. Default true.</summary>
    public bool EncryptHca { get; set; } = true;
    /// <summary>
    /// Render maimai's 4-beat count-in into the lead-in bar when the chart is shifted to start at bar 1
    /// (the "4 beats before the song starts" official tracks have). Default true.
    /// </summary>
    public bool CountIn { get; set; } = true;
    /// <summary>Target option folder name, e.g. "A100".</summary>
    public string OptionFolder { get; set; } = "A100";
    public Ma2FormatVersion Ma2Version { get; set; } = Ma2FormatVersion.V104;
    public string FfmpegPath { get; set; } = "ffmpeg";
    public MusicBuildOptions? MusicOptions { get; set; }
    public int JacketSize { get; set; } = 512;
    /// <summary>Optional per-difficulty edits (level / designer) applied over the parsed maidata values.</summary>
    public Dictionary<MaimaiDifficulty, DifficultyEdit> DifficultyOverrides { get; set; } = new();
}

/// <summary>A GUI/CLI override of a difficulty's displayed level and chart designer.</summary>
public sealed class DifficultyEdit
{
    public int Level { get; set; }
    public int LevelDecimal { get; set; }
    public string Designer { get; set; } = "";
}

public sealed class CreatedFile
{
    public string Path { get; init; } = "";
    public string Kind { get; init; } = "";
    public long Bytes { get; init; }
}

public sealed class ConversionResult
{
    public MusicIdAllocation Allocation { get; init; } = null!;
    public SimaiMetadata Metadata { get; init; } = null!;
    public OutputMode Mode { get; init; }
    public string StagingDir { get; init; } = "";
    public string OptionFolderPath { get; init; } = "";
    public List<CreatedFile> Files { get; } = new();
    public List<string> Warnings { get; } = new();
    public List<(MaimaiDifficulty slot, int level, int levelDecimal, int notes)> Difficulties { get; } = new();
    public bool AudioBuilt { get; set; }
    public bool JacketBuilt { get; set; }
    public bool MovieBuilt { get; set; }
    public ValidationReport? Validation { get; set; }

    public long TotalBytes => Files.Sum(f => f.Bytes);
    public void Add(string path, string kind)
    {
        if (File.Exists(path)) Files.Add(new CreatedFile { Path = path, Kind = kind, Bytes = new FileInfo(path).Length });
    }
}

/// <summary>Computes every path in the staged option package.</summary>
public sealed class PackageLayout
{
    public string StagingRoot { get; }
    public string OptionFolder { get; }
    public string MusicId6 { get; }
    public string Base6 { get; }
    public int GenreId { get; }

    public PackageLayout(string stagingRoot, string optionFolder, MusicIdAllocation alloc, int genreId)
    {
        StagingRoot = stagingRoot;
        OptionFolder = optionFolder;
        MusicId6 = alloc.MusicId6;
        Base6 = alloc.BaseId6;
        GenreId = genreId;
    }

    public string OptionDir => Path.Combine(StagingRoot, OptionFolder);
    public string MusicDir => Path.Combine(OptionDir, "music", "music" + MusicId6);
    public string MusicXmlPath => Path.Combine(MusicDir, "Music.xml");
    public string Ma2Path(int slot) => Path.Combine(MusicDir, $"{MusicId6}_{slot:00}.ma2");
    public string SoundDataDir => Path.Combine(OptionDir, "SoundData");
    public string AcbPath => Path.Combine(SoundDataDir, $"music{Base6}.acb");
    public string AwbPath => Path.Combine(SoundDataDir, $"music{Base6}.awb");
    public string GenreDir => Path.Combine(OptionDir, "musicGenre", GenreManager.GenreFolderName(GenreId));
    public string GenreXmlPath => Path.Combine(GenreDir, "MusicGenre.xml");
    public string GenreSortPath => Path.Combine(OptionDir, "musicGenre", "MusicGenreSort.xml");
    public string LocalAssetsDir => Path.Combine(StagingRoot, "LocalAssets");

    // "Custom" version entry + tab-title image (music-select VERSION filter).
    public string VersionDir(int versionId) => Path.Combine(OptionDir, "musicVersion", VersionManager.VersionFolderName(versionId));
    public string VersionXmlPath(int versionId) => Path.Combine(VersionDir(versionId), "MusicVersion.xml");
    /// <summary>Loose tab-title PNG inside the option (AquaMai LoadLocalImages scans this).</summary>
    public string TabTitlePath(string fileName) => Path.Combine(OptionDir, "Common", "Sprites", "Tab", "Title", fileName + ".png");
    /// <summary>Global loose tab-title PNG (AquaMai LocalAssets, highest priority).</summary>
    public string LocalAssetsTabTitlePath(string fileName) => Path.Combine(LocalAssetsDir, fileName + ".png");

    // Stock mode: UnityFS AssetBundle jacket + in-package USM movie.
    public string JacketAbPath => Path.Combine(OptionDir, "AssetBundleImages", "jacket", $"ui_jacket_{Base6}.ab");
    public string JacketSAbPath => Path.Combine(OptionDir, "AssetBundleImages", "jacket_s", $"ui_jacket_{Base6}_s.ab");
    public string StockMoviePath => Path.Combine(OptionDir, "MovieData", $"{Base6}.dat");

    // AquaMai mode: loose PNG jacket (in-package) + loose MP4 movie (global LocalAssets).
    public string JacketPngPath => Path.Combine(OptionDir, "AssetBundleImages", "jacket", $"ui_jacket_{Base6}.png");
    public string AquaMaiMoviePath => Path.Combine(LocalAssetsDir, $"{Base6}.mp4");
}

public sealed class ValidationReport
{
    public List<string> Errors { get; } = new();
    public List<string> Warnings { get; } = new();
    public bool Ok => Errors.Count == 0;
}
