using System.Globalization;
using Astro2Mai.Core.Abstractions;
using Astro2Mai.Core.Adx;
using Astro2Mai.Core.Audio;
using Astro2Mai.Core.Charts;
using Astro2Mai.Core.Install;
using Astro2Mai.Core.Metadata;
using Astro2Mai.Core.Metadata.Serialize;
using Astro2Mai.Core.Model;
using Astro2Mai.Core.Packaging;
using Astro2Mai.Core.Simai;

// Astro2Mai headless driver — used to exercise Core stages without the WPF GUI.
// Stage 1: `inspect` opens a .adx package and reports its structure + metadata.

if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
{
    Console.WriteLine("""
        Astro2Mai CLI — AstroDX (.adx) → maimai DX (SDEZ) converter · by maimaidxer (Discord)
          inspect <package.adx> [--keep]                 Report contents + metadata
          convert <package.adx> [-o <dir>] [--v103|--v105] [--keep]
                                                         Convert every playable difficulty to ma2
          meta    <package.adx> [-o <dir>] [--game <StreamingAssets|A000>] [--dx|--standard]
                                                         Convert + allocate id + write Music.xml + Custom genre
          audio   <package.adx> -o <dir> (--donor <acb> | --game <SoundData>) [--base <id>] [--preview-start S] [--preview-len L]
                                                         Decode + HCA-encode + mux — build acb/awb
          build   <package.adx> --mode <stock|aquamai> -o <dir> [--game <StreamingAssets>] [--donor <acb>]
                    [--option A100] [--dx|--standard] [--id N] [--genre-id N] [--genre-name X]
                    [--no-audio] [--no-jacket] [--no-movie] [--preview-start S] [--preview-len L] [--no-encrypt-hca]
                                                         Full end-to-end: stage a complete option package
                                                         (stock = works without AquaMai; mode is REQUIRED)
          inspect-audio <acb> [<acb2> ...]              Read-only dump of ACB/AWB/HCA fields
          install <stagingDir> --game <PackageOrStreamingAssets> [--option A100] [--id N] [--overwrite]
                                                         Install a staged package into the game (with backups)
        """);
    return 0;
}

static int InspectAudio(string[] args)
{
    var paths = args.Skip(1).Where(a => !a.StartsWith("--")).ToList();
    if (paths.Count == 0) { Console.Error.WriteLine("usage: inspect-audio <acb> [<acb2> ...]"); return 2; }
    Console.WriteLine();
    Console.WriteLine("══ Audio inspection (read-only) ══");
    foreach (var p in paths)
    {
        if (!File.Exists(p)) { Console.WriteLine($"missing: {p}"); continue; }
        try { Console.Write(Astro2Mai.Core.Audio.AudioInspector.Format(Astro2Mai.Core.Audio.AudioInspector.Inspect(p))); }
        catch (Exception ex) { Console.WriteLine($"error inspecting {p}: {ex.Message}"); }
    }
    return 0;
}

static int InstallCmd(string[] args, ILog log)
{
    if (args.Length < 2) { Console.Error.WriteLine("usage: install <stagingDir> --game <root> [--option A100] [--id N] [--overwrite]"); return 2; }
    string staging = args[1];
    string? gameRoot = GetOpt(args, "--game");
    if (gameRoot is null) { Console.Error.WriteLine("--game <PackageOrStreamingAssets> is required."); return 2; }
    string option = GetOpt(args, "--option") ?? "A100";
    int? id = int.TryParse(GetOpt(args, "--id"), out var i) ? i : null;
    bool overwrite = args.Contains("--overwrite");

    try
    {
        var game = GameLocator.Locate(gameRoot);
        log.Info($"StreamingAssets: {game.StreamingAssets}");
        log.Info($"LocalAssets: {game.LocalAssets}");
        var res = new Installer(log).Install(staging, option, game, id, new InstallOptions { Overwrite = overwrite });

        Console.WriteLine();
        Console.WriteLine($"══ Installed {option} ══");
        Console.WriteLine($"  option dir : {res.OptionDirInstalled}");
        Console.WriteLine($"  files      : {res.Installed.Count} installed");
        if (res.BackedUp.Count > 0) Console.WriteLine($"  backups    : {res.BackedUp.Count} (under _astro2mai_backups/)");
        foreach (var w in res.Warnings) Console.WriteLine($"  ! {w}");
        Console.WriteLine("  Restart the game to load the new song.");
        return 0;
    }
    catch (Exception ex) { log.Error("Install failed", ex); return 1; }
}

static int Build(string[] args, ILog log)
{
    if (args.Length < 2) { Console.Error.WriteLine("usage: build <package.adx> --mode <stock|aquamai> -o <dir> [...]"); return 2; }
    string adx = args[1];

    // Output mode is REQUIRED and explicit — never auto-detected.
    string? modeStr = GetOpt(args, "--mode");
    if (modeStr is null) { Console.Error.WriteLine("--mode <stock|aquamai> is required. 'stock' works without AquaMai (default recommendation); 'aquamai' needs the AquaMai mod."); return 2; }
    OutputMode mode = modeStr.ToLowerInvariant() switch { "stock" => OutputMode.Stock, "aquamai" => OutputMode.AquaMai, _ => (OutputMode)(-1) };
    if ((int)mode < 0) { Console.Error.WriteLine($"Unknown mode '{modeStr}'. Use 'stock' or 'aquamai'."); return 2; }

    var opt = new ConversionOptions
    {
        Mode = mode,
        OutputDir = GetOpt(args, "-o") ?? Path.Combine(Directory.GetCurrentDirectory(), "astro2mai_pkg"),
        GameDataDir = GetOpt(args, "--game"),
        DonorAcbPath = GetOpt(args, "--donor"),
        OptionFolder = GetOpt(args, "--option") ?? "A100",
        BuildAudio = !args.Contains("--no-audio"),
        BuildJacket = !args.Contains("--no-jacket"),
        BuildMovie = !args.Contains("--no-movie"),
        EncryptHca = !args.Contains("--no-encrypt-hca"),
        CountIn = !args.Contains("--no-count-in"),
        ChartKindOverride = args.Contains("--dx") ? ChartKind.Dx : args.Contains("--standard") ? ChartKind.Standard : null,
        PreviewStartSec = double.TryParse(GetOpt(args, "--preview-start"), out var ps) ? ps : null,
        PreviewLengthSec = double.TryParse(GetOpt(args, "--preview-len"), out var pl) ? pl : null,
        ForcedMusicId = int.TryParse(GetOpt(args, "--id"), out var fid) ? fid : null,
    };
    if (int.TryParse(GetOpt(args, "--genre-id"), out var gid))
        opt.Genre = new CustomGenreOptions { GenreId = gid, Name = GetOpt(args, "--genre-name") ?? "Custom" };
    else if (GetOpt(args, "--genre-name") is string gn)
        opt.Genre = new CustomGenreOptions { Name = gn };

    ConversionResult res;
    try { res = new Astro2MaiConverter(log).Convert(adx, opt); }
    catch (Exception ex) { log.Error("Build failed", ex); return 1; }

    Console.WriteLine();
    Console.WriteLine($"══ Package built: {res.Metadata.Title} ══");
    Console.WriteLine($"  mode      : {res.Mode}{(res.Mode == OutputMode.AquaMai ? "  (REQUIRES AquaMai)" : "  (works without AquaMai)")}");
    Console.WriteLine($"  id        : {res.Allocation.MusicId} ({res.Allocation.Kind})   base {res.Allocation.BaseId}");
    Console.WriteLine($"  option    : {res.Allocation.MusicId6}  →  {opt.OptionFolder}/");
    Console.WriteLine($"  audio/jacket/movie: {(res.AudioBuilt ? "✓" : "—")} / {(res.JacketBuilt ? "✓" : "—")} / {(res.MovieBuilt ? "✓" : "—")}");
    Console.WriteLine("  difficulties: " + string.Join(", ", res.Difficulties.Select(d => $"{d.slot} {MusicLevelId.Display(d.level, d.levelDecimal)}({d.notes})")));
    Console.WriteLine();
    Console.WriteLine($"  files ({res.Files.Count}, {res.TotalBytes / 1024} KB):");
    foreach (var f in res.Files)
        Console.WriteLine($"    {f.Kind,-12} {Path.GetRelativePath(res.StagingDir, f.Path)}  ({f.Bytes} B)");
    var v = res.Validation!;
    Console.WriteLine();
    Console.WriteLine($"  validation: {(v.Ok ? "PASS" : "FAIL")}  ({v.Errors.Count} errors, {v.Warnings.Count} warnings)");
    foreach (var e in v.Errors) Console.WriteLine($"    ✗ {e}");
    foreach (var w in v.Warnings.Take(12)) Console.WriteLine($"    ! {w}");
    foreach (var w in res.Warnings.Take(8)) Console.WriteLine($"    · {w}");
    Console.WriteLine();
    Console.WriteLine($"  staged at: {res.StagingDir}");
    return v.Ok ? 0 : 1;
}

var log = new ConsoleLog(verbose: true);

switch (args[0].ToLowerInvariant())
{
    case "inspect":
        return Inspect(args, log);
    case "convert":
        return Convert(args, log);
    case "meta":
        return Meta(args, log);
    case "audio":
        return Audio(args, log);
    case "build":
        return Build(args, log);
    case "install":
        return InstallCmd(args, log);
    case "inspect-audio":
        return InspectAudio(args);
    default:
        Console.Error.WriteLine($"Unknown command: {args[0]}");
        return 2;
}

static int Audio(string[] args, ILog log)
{
    if (args.Length < 2) { Console.Error.WriteLine("usage: audio <package.adx> -o <dir> (--donor <acb> | --game <SoundData>) [--base <id>] [--preview-start S] [--preview-len L]"); return 2; }
    string path = args[1];
    string outDir = GetOpt(args, "-o") ?? Path.Combine(Directory.GetCurrentDirectory(), "astro2mai_out", "SoundData");
    string? donor = GetOpt(args, "--donor");
    string? game = GetOpt(args, "--game");
    int baseId = int.TryParse(GetOpt(args, "--base"), out var b) ? b : 7000;
    double? ps = double.TryParse(GetOpt(args, "--preview-start"), out var s) ? s : null;
    double? pl = double.TryParse(GetOpt(args, "--preview-len"), out var l) ? l : null;

    AdxPackage pkg;
    try { pkg = new ZipAdxReader(log).Read(path); }
    catch (Exception ex) { log.Error("Failed to read package", ex); return 1; }

    try
    {
        if (pkg.Audio is null) { log.Error("Package has no audio track."); return 1; }

        var ffmpeg = new FfmpegDecoder(log: log);
        if (!ffmpeg.IsAvailable()) { log.Error("ffmpeg not found on PATH."); return 1; }

        if (donor is null && game is not null)
            donor = new DonorLocator(log).FindSmallest(game)?.AcbPath;
        if (donor is null) { log.Error("No donor acb (pass --donor <acb> or --game <SoundData>)."); return 1; }

        var meta = SimaiMetadataParser.Parse(pkg.MaidataText);
        IAcbMuxer muxer = args.Contains("--stub") ? new PassthroughAcbMuxer(log) : new CriAcbMuxer(log);
        var pipeline = new CriAudioPipeline(ffmpeg, new HcaEncoder(), muxer, log: log);
        var result = pipeline.Build(new AudioBuildRequest
        {
            SourceAudioPath = pkg.Audio.Path,
            BaseId = baseId,
            OutputDir = outDir,
            PreviewStartSec = ps,
            PreviewLengthSec = pl,
            FirstOffsetSec = meta.FirstOffsetSeconds,
            DonorAcbPath = donor,
        });

        Console.WriteLine();
        Console.WriteLine($"Audio for  {meta.Title}");
        Console.WriteLine("──────────────────────────────────────────────────────────────");
        Console.WriteLine($"  source dur : {result.SongDurationSec:0.0}s");
        Console.WriteLine($"  preview    : {result.PreviewStartSec:0.0}s .. +{result.PreviewLengthSec:0.0}s (cue #1)");
        Console.WriteLine($"  donor      : {Path.GetFileName(donor)}");
        Console.WriteLine($"  acb/awb    : {Path.GetFileName(result.AcbPath)} / {Path.GetFileName(result.AwbPath)}");
        var songHca = Path.ChangeExtension(result.AcbPath, ".song.hca");
        var prevHca = Path.ChangeExtension(result.AcbPath, ".preview.hca");
        if (File.Exists(songHca)) Console.WriteLine($"  song HCA   : {new FileInfo(songHca).Length / 1024} KB (valid={HcaEncoder.LooksLikeHca(File.ReadAllBytes(songHca))})");
        if (File.Exists(prevHca)) Console.WriteLine($"  preview HCA: {new FileInfo(prevHca).Length / 1024} KB (valid={HcaEncoder.LooksLikeHca(File.ReadAllBytes(prevHca))})");
        if (File.Exists(result.AcbPath)) Console.WriteLine($"  acb size   : {new FileInfo(result.AcbPath).Length} B");
        if (File.Exists(result.AwbPath)) Console.WriteLine($"  awb size   : {new FileInfo(result.AwbPath).Length / 1024} KB");
        Console.WriteLine();
        if (muxer is PassthroughAcbMuxer)
            Console.WriteLine("  NOTE: --stub used — acb/awb are placeholders, not a real package.");
        else
            Console.WriteLine("  Preview note: the full song plays (cue 0). Cue-1 preview currently uses the donor's region;\n  custom preview-start patching is the next refinement.");
        return 0;
    }
    finally { TryDelete(pkg.WorkingDirectory, log); }
}

static int Meta(string[] args, ILog log)
{
    if (args.Length < 2) { Console.Error.WriteLine("usage: meta <package.adx> [-o <dir>] [--game <dir>] [--dx|--standard]"); return 2; }
    string path = args[1];
    string outDir = GetOpt(args, "-o") ?? Path.Combine(Directory.GetCurrentDirectory(), "astro2mai_out");
    string? gameDir = GetOpt(args, "--game");

    AdxPackage pkg;
    try { pkg = new ZipAdxReader(log).Read(path); }
    catch (Exception ex) { log.Error("Failed to read package", ex); return 1; }

    try
    {
        var meta = SimaiMetadataParser.Parse(pkg.MaidataText);

        // Chart type: explicit flag, else from &cabinet (SD → standard).
        ChartKind kind = args.Contains("--dx") ? ChartKind.Dx
                       : args.Contains("--standard") ? ChartKind.Standard
                       : meta.Cabinet.Equals("SD", StringComparison.OrdinalIgnoreCase) ? ChartKind.Standard
                       : ChartKind.Dx;

        // Used-id set: scan the game data if provided, else start empty (with a warning).
        HashSet<int> used;
        if (gameDir is not null && Directory.Exists(gameDir))
        {
            var roots = EnumerateDataRoots(gameDir);
            used = MusicIdScanner.ScanUsedIds(roots);
            log.Info($"Scanned {roots.Count} data root(s); {used.Count} existing song ids.");
        }
        else
        {
            used = new HashSet<int>();
            if (gameDir is not null) log.Warn($"--game path not found: {gameDir}");
            log.Warn("No game data scanned — id allocated against an empty set (may collide on a real install).");
        }

        var alloc = new IdAllocator(used).Allocate(kind);

        // Convert every playable difficulty.
        var converter = new MaiLibConverter(log);
        var charts = new List<(SimaiDifficulty, ChartConversionResult)>();
        foreach (var d in meta.PlayableDifficulties)
        {
            try { charts.Add((d, converter.Convert(pkg.MaidataText, d.SimaiIndex))); }
            catch (ChartConversionException ex) { log.Warn($"skip {d.Slot}: {ex.Message}"); }
        }

        // Lay out the music folder.
        string musicDir = Path.Combine(outDir, "music", "music" + alloc.MusicId6);
        Directory.CreateDirectory(musicDir);
        foreach (var (d, c) in charts)
            File.WriteAllText(Path.Combine(musicDir, $"{alloc.MusicId6}_{(int)d.Slot!.Value:00}.ma2"), c.Ma2Text);

        var data = MusicXmlBuilder.Build(meta, alloc, charts);
        File.WriteAllText(Path.Combine(musicDir, "Music.xml"), MusicXml.Serialize(data));

        // Custom genre def + merged sort.
        var genreMgr = new GenreManager();
        var genreOpt = new CustomGenreOptions();
        string genreDir = Path.Combine(outDir, "musicGenre", GenreManager.GenreFolderName(genreOpt.GenreId));
        Directory.CreateDirectory(genreDir);
        File.WriteAllText(Path.Combine(genreDir, "MusicGenre.xml"), genreMgr.BuildGenreXml(genreOpt));

        string? existingSort = null;
        if (gameDir is not null)
        {
            var sortPath = FindFirst(gameDir, "MusicGenreSort.xml");
            if (sortPath is not null) existingSort = File.ReadAllText(sortPath);
        }
        File.WriteAllText(Path.Combine(outDir, "musicGenre", "MusicGenreSort.xml"), genreMgr.MergeSort(genreOpt, existingSort));

        // Report.
        Console.WriteLine();
        Console.WriteLine($"Metadata for  {meta.Title}");
        Console.WriteLine("──────────────────────────────────────────────────────────────");
        Console.WriteLine($"  type      : {kind}   (cabinet={meta.Cabinet})");
        Console.WriteLine($"  song id   : {alloc.MusicId}  (folder music{alloc.MusicId6})");
        Console.WriteLine($"  asset base: {alloc.BaseId}  (cue/movie/jacket = {alloc.BaseId6})");
        Console.WriteLine($"  genre     : {genreOpt.Name} (id {genreOpt.GenreId})");
        Console.WriteLine($"  bpm       : {data.bpm}");
        Console.WriteLine("  slot            level  lvID  notes  file");
        foreach (var n in data.notesData.Select((n, i) => (n, i)).Where(x => x.n.isEnable))
            Console.WriteLine($"  {((MaimaiDifficulty)n.i).DisplayName(),-15} {MusicLevelId.Display(n.n.level, n.n.levelDecimal),-6} {n.n.musicLevelID,-5} {n.n.maxNotes,-6} {n.n.file.path}");
        Console.WriteLine();
        Console.WriteLine($"  → wrote music{alloc.MusicId6}/Music.xml + {charts.Count} ma2 + Custom genre. Output: {outDir}");
        return 0;
    }
    finally { TryDelete(pkg.WorkingDirectory, log); }
}

// A game data dir may be StreamingAssets (contains A000, A001, …) or a single A000. Return all roots.
static List<string> EnumerateDataRoots(string gameDir)
{
    var roots = new List<string>();
    foreach (var d in Directory.EnumerateDirectories(gameDir, "A???"))
        if (Path.GetFileName(d).Length == 4 && int.TryParse(Path.GetFileName(d).AsSpan(1), out _)) roots.Add(d);
    if (roots.Count == 0) roots.Add(gameDir); // maybe gameDir itself is an A000
    return roots;
}

static string? FindFirst(string root, string fileName)
{
    try { return Directory.EnumerateFiles(root, fileName, SearchOption.AllDirectories).FirstOrDefault(); }
    catch { return null; }
}

static int Convert(string[] args, ILog log)
{
    if (args.Length < 2) { Console.Error.WriteLine("usage: convert <package.adx> [-o <dir>] [--v103|--v105] [--keep]"); return 2; }
    string path = args[1];
    bool keep = args.Contains("--keep");
    var version = args.Contains("--v103") ? Ma2FormatVersion.V103
                : args.Contains("--v105") ? Ma2FormatVersion.V105
                : Ma2FormatVersion.V104;
    string outDir = GetOpt(args, "-o") ?? Path.Combine(Directory.GetCurrentDirectory(), "astro2mai_out");

    AdxPackage pkg;
    try { pkg = new ZipAdxReader(log).Read(path); }
    catch (Exception ex) { log.Error("Failed to read package", ex); return 1; }

    try
    {
        var meta = SimaiMetadataParser.Parse(pkg.MaidataText);
        Directory.CreateDirectory(outDir);
        var converter = new MaiLibConverter(log);

        Console.WriteLine();
        Console.WriteLine($"Converting  {meta.Title}   →   ma2 {version}   [{converter.BackendName}]");
        Console.WriteLine("── charts ────────────────────────────────────────────────────");
        Console.WriteLine("  slot            level   notes   file");
        int ok = 0, fail = 0;
        foreach (var d in meta.PlayableDifficulties)
        {
            string file = $"chart_{d.Slot!.Value.Slot2()}.ma2";
            try
            {
                var r = converter.Convert(pkg.MaidataText, d.SimaiIndex, version);
                File.WriteAllText(Path.Combine(outDir, file), r.Ma2Text);
                Console.WriteLine($"  {d.Slot!.Value.DisplayName(),-15} {d.LevelText,-7} {r.NoteCount,-7} {file}");
                foreach (var w in r.Warnings) log.Warn(w);
                ok++;
            }
            catch (ChartConversionException ex)
            {
                Console.WriteLine($"  {d.Slot!.Value.DisplayName(),-15} {d.LevelText,-7} FAIL    {ex.Message}");
                fail++;
            }
        }
        Console.WriteLine();
        Console.WriteLine($"  → {ok} converted, {fail} failed.   Output: {outDir}");
        return fail == 0 ? 0 : 1;
    }
    finally
    {
        if (keep) log.Info($"Kept working dir: {pkg.WorkingDirectory}");
        else TryDelete(pkg.WorkingDirectory, log);
    }
}

static string? GetOpt(string[] args, string name)
{
    int i = Array.IndexOf(args, name);
    return (i >= 0 && i + 1 < args.Length) ? args[i + 1] : null;
}

static int Inspect(string[] args, ILog log)
{
    if (args.Length < 2) { Console.Error.WriteLine("usage: inspect <package.adx> [--keep]"); return 2; }
    string path = args[1];
    bool keep = args.Contains("--keep");

    var reader = new ZipAdxReader(log);
    AdxPackage pkg;
    try { pkg = reader.Read(path); }
    catch (Exception ex) { log.Error("Failed to read package", ex); return 1; }

    try
    {
        var meta = SimaiMetadataParser.Parse(pkg.MaidataText);

        string KB(long b) => (b / 1024.0).ToString("N0", CultureInfo.InvariantCulture) + " KB";

        Console.WriteLine();
        Console.WriteLine("══ AstroDX package ═══════════════════════════════════════════");
        Console.WriteLine($"  source     : {Path.GetFileName(pkg.SourcePath)}");
        Console.WriteLine($"  container  : {pkg.ContainerFormat}");
        Console.WriteLine($"  song folder: {pkg.SongFolderName}");
        Console.WriteLine($"  songs      : {pkg.SongCount}");
        Console.WriteLine($"  maidata    : {pkg.MaidataEncoding}, {pkg.MaidataText.Length:N0} chars");
        Console.WriteLine();
        Console.WriteLine("── assets ────────────────────────────────────────────────────");
        Console.WriteLine($"  audio : {Describe(pkg.Audio, KB)}");
        Console.WriteLine($"  jacket: {Describe(pkg.Jacket, KB)}");
        Console.WriteLine($"  movie : {Describe(pkg.Movie, KB)}");
        var others = pkg.AllAssets.Where(a => a.Kind == AdxAssetKind.Other).ToList();
        if (others.Count > 0)
            Console.WriteLine($"  other : {string.Join(", ", others.Select(a => Path.GetFileName(a.Path)))}");
        Console.WriteLine();
        Console.WriteLine("── metadata ──────────────────────────────────────────────────");
        Console.WriteLine($"  title    : {meta.Title}");
        Console.WriteLine($"  artist   : {meta.Artist}");
        Console.WriteLine($"  genre    : {meta.Genre}");
        Console.WriteLine($"  designer : {meta.Designer}");
        Console.WriteLine($"  bpm      : {meta.WholeBpm.ToString(CultureInfo.InvariantCulture)}");
        Console.WriteLine($"  cabinet  : {meta.Cabinet}   (→ {(meta.Cabinet.Equals("SD", StringComparison.OrdinalIgnoreCase) ? "standard" : "DX")})");
        Console.WriteLine($"  version  : {meta.SourceVersion}");
        Console.WriteLine($"  shortid  : {meta.ShortId}");
        if (meta.FirstOffsetSeconds != 0) Console.WriteLine($"  &first   : {meta.FirstOffsetSeconds} s (audio offset)");
        Console.WriteLine();
        Console.WriteLine("── difficulties ──────────────────────────────────────────────");
        Console.WriteLine("  inote  slot(ma2)     level    designer            chart");
        foreach (var d in meta.Difficulties)
        {
            string slot = d.Slot is { } s ? $"{s.DisplayName()}(_{s.Slot2()})" : "(none/Easy)";
            Console.WriteLine($"  {d.SimaiIndex,-6} {slot,-15} {d.LevelText,-8} {Trunc(d.Designer, 18),-18}  {(d.HasChart ? "yes" : "—")}");
        }
        int playable = meta.PlayableDifficulties.Count();
        Console.WriteLine();
        Console.WriteLine($"  → {playable} playable difficult{(playable == 1 ? "y" : "ies")} will be converted.");

        if (pkg.Warnings.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine("── warnings ──────────────────────────────────────────────────");
            foreach (var w in pkg.Warnings) Console.WriteLine($"  ! {w}");
        }
        Console.WriteLine("══════════════════════════════════════════════════════════════");
        return 0;
    }
    finally
    {
        if (keep) log.Info($"Kept working dir: {pkg.WorkingDirectory}");
        else TryDelete(pkg.WorkingDirectory, log);
    }
}

static string Describe(AdxAsset? a, Func<long, string> kb)
    => a is null ? "(none)" : $"{Path.GetFileName(a.Path)}  ({kb(a.SizeBytes)})";

static string Trunc(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";

static void TryDelete(string dir, ILog log)
{
    try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    catch (Exception ex) { log.Warn($"Could not delete temp dir {dir}: {ex.Message}"); }
}
