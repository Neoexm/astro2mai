using System.IO.Compression;
using System.Text;
using Astro2Mai.Core.Abstractions;
using Astro2Mai.Core.Model;

namespace Astro2Mai.Core.Adx;

/// <summary>
/// Reads AstroDX <c>.adx</c> packages, which are ZIP archives containing a single song
/// folder with <c>maidata.txt</c> plus assets (track.*, bg.*, pv.*). Robust to Unicode
/// and '!' in names, nested folders, and BOM/UTF-8 maidata encodings.
/// </summary>
public sealed class ZipAdxReader : IAdxReader
{
    private static readonly string[] AudioExts = { ".mp3", ".ogg", ".wav", ".m4a", ".opus", ".flac" };
    private static readonly string[] JacketExts = { ".png", ".jpg", ".jpeg", ".bmp", ".webp" };
    private static readonly string[] MovieExts = { ".mp4", ".mov", ".mkv", ".webm", ".avi", ".m4v" };

    private readonly ILog _log;
    public ZipAdxReader(ILog? log = null) => _log = log ?? new ConsoleLog(false);

    public AdxPackage Read(string adxPath)
    {
        if (!File.Exists(adxPath))
            throw new FileNotFoundException("AstroDX package not found.", adxPath);

        if (!LooksLikeZip(adxPath))
            throw new InvalidDataException(
                $"'{Path.GetFileName(adxPath)}' is not a ZIP-based .adx package (missing PK signature). " +
                "AstroDX packages are ZIP archives; a renamed non-zip file cannot be read.");

        string workDir = Path.Combine(Path.GetTempPath(), "astro2mai", "extract_" + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(workDir);
        _log.Info($"Extracting '{Path.GetFileName(adxPath)}' → {workDir}");

        var warnings = new List<string>();
        using (var archive = ZipFile.Open(adxPath, ZipArchiveMode.Read, DetectZipEntryEncoding()))
        {
            ExtractSafely(archive, workDir, warnings);
        }

        // Find every maidata.txt (usually one).
        var maidatas = Directory.EnumerateFiles(workDir, "maidata.txt", SearchOption.AllDirectories)
                                .OrderBy(p => p.Length) // shallowest first
                                .ToList();
        if (maidatas.Count == 0)
            throw new InvalidDataException("No maidata.txt found in the package — not a valid AstroDX chart package.");

        if (maidatas.Count > 1)
            warnings.Add($"Package contains {maidatas.Count} maidata.txt files (multi-song archive); using the first: " +
                         Path.GetRelativePath(workDir, maidatas[0]));

        string maidataPath = maidatas[0];
        string songDir = Path.GetDirectoryName(maidataPath)!;
        string songFolder = Path.GetRelativePath(workDir, songDir);
        if (songFolder == ".") songFolder = Path.GetFileNameWithoutExtension(adxPath);

        var (text, encoding) = ReadTextDetect(maidataPath);

        // Collect assets that live alongside maidata.txt.
        var all = new List<AdxAsset>();
        foreach (var file in Directory.EnumerateFiles(songDir, "*", SearchOption.TopDirectoryOnly))
        {
            var ext = Path.GetExtension(file).ToLowerInvariant();
            var name = Path.GetFileName(file);
            if (name.Equals("maidata.txt", StringComparison.OrdinalIgnoreCase)) continue;

            var kind = AudioExts.Contains(ext) ? AdxAssetKind.Audio
                     : JacketExts.Contains(ext) ? AdxAssetKind.Jacket
                     : MovieExts.Contains(ext) ? AdxAssetKind.Movie
                     : AdxAssetKind.Other;

            all.Add(new AdxAsset
            {
                Kind = kind,
                Path = file,
                EntryName = Path.GetRelativePath(workDir, file),
                SizeBytes = new FileInfo(file).Length,
            });
        }

        var audio = PickAsset(all, AdxAssetKind.Audio, "track");
        var jacket = PickAsset(all, AdxAssetKind.Jacket, "bg");
        var movie = PickAsset(all, AdxAssetKind.Movie, "pv");

        if (audio is null) warnings.Add("No audio file (track.*) found in the package.");
        if (jacket is null) warnings.Add("No jacket image (bg.*) found in the package.");

        return new AdxPackage
        {
            SourcePath = adxPath,
            WorkingDirectory = workDir,
            ContainerFormat = "zip",
            SongFolderName = songFolder,
            MaidataPath = maidataPath,
            MaidataText = text,
            MaidataEncoding = encoding,
            Audio = audio,
            Jacket = jacket,
            Movie = movie,
            AllAssets = all,
            SongCount = maidatas.Count,
            Warnings = warnings,
        };
    }

    /// <summary>Prefer an exact conventional stem (track/bg/pv); else the largest candidate of that kind.</summary>
    private static AdxAsset? PickAsset(List<AdxAsset> all, AdxAssetKind kind, string preferredStem)
    {
        var candidates = all.Where(a => a.Kind == kind).ToList();
        if (candidates.Count == 0) return null;
        var exact = candidates.FirstOrDefault(a =>
            Path.GetFileNameWithoutExtension(a.Path).Equals(preferredStem, StringComparison.OrdinalIgnoreCase));
        return exact ?? candidates.OrderByDescending(a => a.SizeBytes).First();
    }

    private static bool LooksLikeZip(string path)
    {
        Span<byte> sig = stackalloc byte[2];
        using var fs = File.OpenRead(path);
        return fs.Read(sig) == 2 && sig[0] == (byte)'P' && sig[1] == (byte)'K';
    }

    /// <summary>Extracts entries, guarding against Zip Slip and skipping directory entries.</summary>
    private static void ExtractSafely(ZipArchive archive, string destRoot, List<string> warnings)
    {
        string rootFull = Path.GetFullPath(destRoot + Path.DirectorySeparatorChar);
        foreach (var entry in archive.Entries)
        {
            if (entry.FullName.EndsWith("/") || entry.FullName.EndsWith("\\")) continue; // dir
            if (string.IsNullOrEmpty(entry.Name)) continue;

            string target = Path.GetFullPath(Path.Combine(destRoot, entry.FullName));
            if (!target.StartsWith(rootFull, StringComparison.Ordinal))
            {
                warnings.Add($"Skipped entry outside extraction root (zip-slip): {entry.FullName}");
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: true);
        }
    }

    /// <summary>Reads text, honoring a UTF-8/UTF-16 BOM and defaulting to UTF-8.</summary>
    private static (string text, string encoding) ReadTextDetect(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return (Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3), "UTF-8 (BOM)");
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return (Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2), "UTF-16 LE");
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return (Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2), "UTF-16 BE");
        // AstroDX writes UTF-8. Use a strict-ish decode but fall back gracefully.
        return (new UTF8Encoding(false).GetString(bytes), "UTF-8");
    }

    // ZipArchive entry-name encoding: entries may store UTF-8 (flag) or code-page names.
    // .NET honors the UTF-8 flag automatically; providing UTF-8 as the fallback keeps
    // non-flagged Unicode names sane on modern archives.
    private static Encoding DetectZipEntryEncoding() => Encoding.UTF8;
}
