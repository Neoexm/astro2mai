namespace Astro2Mai.Core.Model;

public enum AdxAssetKind { Audio, Jacket, Movie, Chart, Other }

/// <summary>A file discovered inside an AstroDX package.</summary>
public sealed class AdxAsset
{
    public AdxAssetKind Kind { get; init; }
    /// <summary>Absolute path on disk after extraction.</summary>
    public string Path { get; init; } = "";
    /// <summary>Original name within the package (relative), preserving Unicode.</summary>
    public string EntryName { get; init; } = "";
    public string Extension => System.IO.Path.GetExtension(Path);
    public long SizeBytes { get; init; }
}

/// <summary>
/// The result of opening and extracting an AstroDX <c>.adx</c> package.
/// A package normally contains exactly one song folder with maidata.txt plus assets.
/// </summary>
public sealed class AdxPackage
{
    /// <summary>The original .adx path that was opened.</summary>
    public string SourcePath { get; init; } = "";

    /// <summary>Temp directory the package was extracted into (owned by this object).</summary>
    public string WorkingDirectory { get; init; } = "";

    /// <summary>Detected container format, e.g. "zip".</summary>
    public string ContainerFormat { get; init; } = "";

    /// <summary>Name of the folder inside the package that holds maidata.txt.</summary>
    public string SongFolderName { get; init; } = "";

    public string MaidataPath { get; init; } = "";
    public string MaidataText { get; init; } = "";
    public string MaidataEncoding { get; init; } = "";

    public AdxAsset? Audio { get; init; }
    public AdxAsset? Jacket { get; init; }
    public AdxAsset? Movie { get; init; }
    public List<AdxAsset> AllAssets { get; init; } = new();

    /// <summary>How many maidata.txt files were found (should be 1; &gt;1 means a multi-song archive).</summary>
    public int SongCount { get; init; }

    public List<string> Warnings { get; init; } = new();
}
