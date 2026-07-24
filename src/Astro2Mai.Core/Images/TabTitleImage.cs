using Astro2Mai.Core.Abstractions;
using Astro2Mai.Core.Audio;
using Astro2Mai.Core.Metadata.Serialize;

namespace Astro2Mai.Core.Images;

/// <summary>
/// Generates a music-select tab-title banner PNG (e.g. the "Custom" tab caption) via ffmpeg. maimai's
/// stock genre/version tab sprites are compiled Resources, so a custom category shows the generic
/// "Others" plate unless an image is supplied. AquaMai's LoadLocalImages picks up a loose PNG named after
/// the category's <c>FileName</c> from an option's <c>Common/Sprites/Tab/Title/</c> or from LocalAssets.
/// </summary>
public sealed class TabTitleImage
{
    private readonly string _ffmpeg;
    private readonly ProcessRunner _runner;
    private readonly ILog _log;

    public TabTitleImage(string ffmpegPath = "ffmpeg", ProcessRunner? runner = null, ILog? log = null)
    {
        _ffmpeg = ffmpegPath;
        _log = log ?? new ConsoleLog(false);
        _runner = runner ?? new ProcessRunner(_log);
    }

    /// <summary>Logical name of the bundled "Custom" tab-title artwork embedded in this assembly.</summary>
    private const string EmbeddedSpriteName = "Astro2Mai.Core.Assets.UI_CMN_TabTitle_MaimaiTitle_Custom.png";

    /// <summary>
    /// Writes the tab-title PNG. By default it ships the bundled hand-designed "Custom" sprite (maimai
    /// cloud-plate style); if that embedded resource is unavailable it falls back to generating a simple
    /// text banner via ffmpeg. AquaMai's LoadLocalImages picks up the loose PNG (named after the version's
    /// <c>FileName</c>) from an option's <c>Common/Sprites/Tab/Title/</c> or from LocalAssets.
    /// </summary>
    public void Build(string outputPath, string text, ColorRgb color, int width = 400, int height = 96)
    {
        if (TryWriteEmbeddedSprite(outputPath))
        {
            _log.Info($"tab title (bundled artwork) → {Path.GetFileName(outputPath)}");
            return;
        }
        _log.Warn("Bundled tab-title artwork not found in the assembly; generating a text banner instead.");
        BuildGenerated(outputPath, text, color, width, height);
    }

    /// <summary>Copies the embedded default sprite to <paramref name="outputPath"/>. Returns false if absent.</summary>
    private static bool TryWriteEmbeddedSprite(string outputPath)
    {
        var asm = typeof(TabTitleImage).Assembly;
        string? name = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.Equals(EmbeddedSpriteName, StringComparison.Ordinal)
                              || n.EndsWith("UI_CMN_TabTitle_MaimaiTitle_Custom.png", StringComparison.Ordinal));
        if (name is null) return false;
        using var s = asm.GetManifestResourceStream(name);
        if (s is null) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        using var fs = File.Create(outputPath);
        s.CopyTo(fs);
        return true;
    }

    private void BuildGenerated(string outputPath, string text, ColorRgb color, int width, int height)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        string? font = ResolveFont();
        string safe = text.Replace("\\", "").Replace(":", "").Replace("'", "");

        if (font is not null)
        {
            string fontEsc = font.Replace("\\", "/").Replace(":", "\\:");
            string draw = $"drawtext=fontfile='{fontEsc}':text='{safe}':fontcolor=white:fontsize={height / 2}:" +
                          $"borderw=3:bordercolor=black@0.85:x=(w-text_w)/2:y=(h-text_h)/2";
            var r = _runner.Run(_ffmpeg, new[] { "-y", "-f", "lavfi", "-i",
                $"color=c=black@0.0:s={width}x{height}", "-vf", draw, "-frames:v", "1", outputPath }, 60_000);
            if (r.Success && File.Exists(outputPath))
            {
                _log.Info($"tab title → {Path.GetFileName(outputPath)} (\"{safe}\")");
                return;
            }
            _log.Warn($"tab-title text render failed (exit {r.ExitCode}); using a plain colour banner.");
        }
        else
        {
            _log.Warn("No usable font found for the tab-title text; using a plain colour banner.");
        }

        // Fallback: a solid rounded-ish banner in the category colour (no text).
        string hex = $"0x{color.R:X2}{color.G:X2}{color.B:X2}";
        var r2 = _runner.Run(_ffmpeg, new[] { "-y", "-f", "lavfi", "-i",
            $"color=c={hex}:s={width}x{height}", "-frames:v", "1", outputPath }, 60_000);
        if (!r2.Success || !File.Exists(outputPath))
            throw new ExternalToolException($"ffmpeg failed to build the tab-title image (exit {r2.ExitCode}).", r2.CommandLine);
        _log.Info($"tab title (plain banner) → {Path.GetFileName(outputPath)}");
    }

    private static string? ResolveFont()
    {
        string[] candidates =
        {
            // Windows
            @"C:\Windows\Fonts\arialbd.ttf", @"C:\Windows\Fonts\arial.ttf", @"C:\Windows\Fonts\segoeuib.ttf",
            @"C:\Windows\Fonts\msgothic.ttc", @"C:\Windows\Fonts\meiryob.ttc",
            // Linux
            "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
            "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
            "/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf",
            "/usr/share/fonts/opentype/noto/NotoSansCJK-Bold.ttc",
            // macOS
            "/System/Library/Fonts/Supplemental/Arial Bold.ttf",
        };
        return candidates.FirstOrDefault(File.Exists);
    }
}
