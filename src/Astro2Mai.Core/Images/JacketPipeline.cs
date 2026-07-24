using Astro2Mai.Core.Abstractions;
using Astro2Mai.Core.Audio;
using Astro2Mai.Core.Packaging;

namespace Astro2Mai.Core.Images;

public sealed class JacketResult
{
    public string Path { get; init; } = "";
    public int Size { get; init; }
}

/// <summary>Produces the song jacket. Backend depends on the output mode (Stock AssetBundle vs AquaMai loose PNG).</summary>
public interface IJacketPipeline
{
    string BackendName { get; }
    JacketResult Build(string sourceImagePath, string outputPath, int size = 512);
}

/// <summary>Shared helper: center-crop a source image to a square PNG at the given size, via ffmpeg.</summary>
internal static class JacketImage
{
    public static void MakeSquarePng(string ffmpeg, ProcessRunner runner, string src, string outPng, int size)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(outPng)!);
        string vf = $"crop='min(iw,ih)':'min(iw,ih)',scale={size}:{size}:flags=lanczos";
        var r = runner.Run(ffmpeg, new[] { "-y", "-i", src, "-vf", vf, "-frames:v", "1", outPng }, 60_000);
        if (!r.Success || !File.Exists(outPng))
            throw new ExternalToolException($"ffmpeg failed to build the jacket PNG (exit {r.ExitCode}).", r.CommandLine);
    }
}

/// <summary>
/// AquaMai mode: a loose square PNG (LoadLocalImages / in-package AssetBundleImages/jacket). One file
/// serves the large jacket and the small "_s" thumbnail. Requires AquaMai — will NOT show on a stock game.
/// </summary>
public sealed class AquaMaiJacketPipeline : IJacketPipeline
{
    private readonly string _ffmpeg;
    private readonly ProcessRunner _runner;
    private readonly ILog _log;

    public AquaMaiJacketPipeline(string ffmpegPath = "ffmpeg", ProcessRunner? runner = null, ILog? log = null)
    {
        _ffmpeg = ffmpegPath;
        _log = log ?? new ConsoleLog(false);
        _runner = runner ?? new ProcessRunner(_log);
    }

    public string BackendName => "AquaMai loose PNG";

    public JacketResult Build(string sourceImagePath, string outputPath, int size = 512)
    {
        if (!File.Exists(sourceImagePath)) throw new FileNotFoundException("Jacket source not found.", sourceImagePath);
        JacketImage.MakeSquarePng(_ffmpeg, _runner, sourceImagePath, outputPath, size);
        _log.Info($"jacket (AquaMai PNG) → {Path.GetFileName(outputPath)} ({size}×{size})");
        return new JacketResult { Path = outputPath, Size = size };
    }
}

/// <summary>
/// Stock mode: a real UnityFS jacket AssetBundle (jacket/ui_jacket_%06d.ab containing a Texture2D
/// named Assets/AssetBundle/Jacket/UI_Jacket_%06d.png, plus jacket_s/..._s.ab), which must then be
/// listed in the game's AssetBundleManifest. Building the bundle (AssetsTools.NET, Unity 2022.3.59f1
/// runtime compat) and merging the manifest is the next implementation phase.
/// </summary>
public sealed class StockJacketPipeline : IJacketPipeline
{
    private readonly string _ffmpeg;
    private readonly ProcessRunner _runner;
    private readonly ILog _log;

    public StockJacketPipeline(string ffmpegPath = "ffmpeg", ProcessRunner? runner = null, ILog? log = null)
    {
        _ffmpeg = ffmpegPath;
        _log = log ?? new ConsoleLog(false);
        _runner = runner ?? new ProcessRunner(_log);
    }

    public string BackendName => "Stock UnityFS AssetBundle (pending)";

    public JacketResult Build(string sourceImagePath, string outputPath, int size = 512)
    {
        // Produce the square PNG next to the target so it's ready for bundling, then stop clearly.
        string png = Path.ChangeExtension(outputPath, ".source.png");
        if (File.Exists(sourceImagePath)) JacketImage.MakeSquarePng(_ffmpeg, _runner, sourceImagePath, png, size);

        throw new StockNotImplementedException(
            "Stock jacket generation is not implemented yet: it requires building a UnityFS AssetBundle " +
            $"'{Path.GetFileName(outputPath)}' (Texture2D 'Assets/AssetBundle/Jacket/UI_Jacket_XXXXXX.png' + thumbnail) " +
            "and merging its name into the game's AssetBundleManifest (AssetsTools.NET). " +
            "Use --mode aquamai for a working loose-PNG package, or supply a prebuilt bundle.");
    }
}
