namespace Astro2Mai.Core.Packaging;

/// <summary>
/// Which game-loading path the generated package targets. This is an EXPLICIT choice — the CLI and
/// GUI must require it; the tool never auto-detects AquaMai and silently changes the output format.
/// </summary>
public enum OutputMode
{
    /// <summary>
    /// Works on an unmodified SDEZ 1.66.00 build. Jackets are real UnityFS AssetBundles named in the
    /// game's AssetBundleManifest; movies are CRI USM (.dat); audio is type-56 keyed HCA. No AquaMai
    /// patches, config or loose-asset hooks. This is the default.
    /// </summary>
    Stock,

    /// <summary>
    /// Requires AquaMai's loose-asset loaders (LoadLocalImages, MovieLoader, LoadAssetBundleWithoutManifest).
    /// Jackets may be loose PNG, movies loose MP4, and the AssetBundleManifest is not touched. Smaller/simpler,
    /// but the package will NOT load on a stock game.
    /// </summary>
    AquaMai,
}

/// <summary>Raised when a Stock-mode backend needs generation capability that isn't implemented yet.</summary>
public sealed class StockNotImplementedException : Exception
{
    public StockNotImplementedException(string message) : base(message) { }
}

/// <summary>
/// Handles the AssetBundleImages manifest for a mode. Stock mode must ensure the jacket bundles are
/// listed in the single active manifest (a merge, done at install); AquaMai mode is a no-op.
/// </summary>
public interface IManifestPipeline
{
    string BackendName { get; }
    bool RequiresManifestMerge { get; }
}

/// <summary>AquaMai loads bundles without the manifest, so nothing to do.</summary>
public sealed class AquaMaiManifestPipeline : IManifestPipeline
{
    public string BackendName => "AquaMai (no manifest — LoadAssetBundleWithoutManifest)";
    public bool RequiresManifestMerge => false;
}

/// <summary>
/// Stock manifest merge. The game loads exactly one AssetBundleManifest (last-wins across option
/// dirs, no merging in code), so the jacket bundle names must be injected into the winning manifest.
/// Implementation (AssetsTools.NET, at install time) is the documented next phase.
/// </summary>
public sealed class StockManifestPipeline : IManifestPipeline
{
    public string BackendName => "Stock (merge into AssetBundleImages manifest)";
    public bool RequiresManifestMerge => true;
}
