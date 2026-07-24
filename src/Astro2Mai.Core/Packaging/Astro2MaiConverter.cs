using Astro2Mai.Core.Abstractions;
using Astro2Mai.Core.Adx;
using Astro2Mai.Core.Audio;
using Astro2Mai.Core.Charts;
using Astro2Mai.Core.Images;
using Astro2Mai.Core.Metadata;
using Astro2Mai.Core.Metadata.Serialize;
using Astro2Mai.Core.Model;
using Astro2Mai.Core.Simai;
using Astro2Mai.Core.Video;

namespace Astro2Mai.Core.Packaging;

/// <summary>
/// End-to-end orchestrator: AstroDX .adx → staged maimai option package (Stages 1–5). GUI-agnostic;
/// the CLI and the WPF app both call <see cref="Convert"/>. Never touches the game install (that is
/// the installer's job); everything is written into the staging directory.
/// </summary>
public sealed class Astro2MaiConverter
{
    private readonly ILog _log;
    private readonly IChartConverter _charts;

    public Astro2MaiConverter(ILog? log = null, IChartConverter? charts = null)
    {
        _log = log ?? new ConsoleLog(false);
        _charts = charts ?? new MaiLibConverter(_log);
    }

    public ConversionResult Convert(string adxPath, ConversionOptions opt)
    {
        var reader = new ZipAdxReader(_log);
        var pkg = reader.Read(adxPath);
        try
        {
            return ConvertPackage(pkg, opt);
        }
        finally
        {
            try { if (Directory.Exists(pkg.WorkingDirectory)) Directory.Delete(pkg.WorkingDirectory, true); }
            catch { /* keep on failure */ }
        }
    }

    private ConversionResult ConvertPackage(AdxPackage pkg, ConversionOptions opt)
    {
        var meta = SimaiMetadataParser.Parse(pkg.MaidataText);

        // Chart type
        var kind = opt.ChartKindOverride
            ?? (meta.Cabinet.Equals("SD", StringComparison.OrdinalIgnoreCase) ? ChartKind.Standard : ChartKind.Dx);

        // Existing ids
        var used = new HashSet<int>();
        if (opt.GameDataDir is not null && Directory.Exists(opt.GameDataDir))
        {
            used = MusicIdScanner.ScanUsedIds(EnumerateDataRoots(opt.GameDataDir));
            _log.Info($"Scanned {used.Count} existing song ids.");
        }

        var allocator = new IdAllocator(used);
        MusicIdAllocation alloc = opt.ForcedMusicId is int forced
            ? (allocator.IsFree(forced)
                ? new MusicIdAllocation { MusicId = forced, BaseId = IdAllocator.AssetBaseOf(forced), Kind = forced >= 10000 ? ChartKind.Dx : ChartKind.Standard }
                : throw new InvalidOperationException($"Forced id {forced} collides with an existing song or asset base."))
            : allocator.Allocate(kind, opt.IdBandStart, opt.IdBandEnd);

        var layout = new PackageLayout(opt.OutputDir, opt.OptionFolder, alloc, opt.Genre.GenreId);
        var result = new ConversionResult
        {
            Allocation = alloc,
            Metadata = meta,
            Mode = opt.Mode,
            StagingDir = opt.OutputDir,
            OptionFolderPath = layout.OptionDir,
        };
        result.Warnings.AddRange(pkg.Warnings);

        // Stage 2: charts
        Directory.CreateDirectory(layout.MusicDir);
        var charts = new List<(SimaiDifficulty diff, ChartConversionResult conv)>();
        var skipReasons = new List<string>();
        bool anyUnsupported = false;
        foreach (var d0 in meta.PlayableDifficulties)
        {
            // Apply optional GUI/CLI overrides (level / designer) over the parsed values.
            var d = d0;
            if (opt.DifficultyOverrides.TryGetValue(d0.Slot!.Value, out var e))
                d = new SimaiDifficulty
                {
                    SimaiIndex = d0.SimaiIndex,
                    Slot = d0.Slot,
                    Level = e.Level,
                    LevelDecimal = e.LevelDecimal,
                    Designer = string.IsNullOrWhiteSpace(e.Designer) ? d0.Designer : e.Designer,
                    HasChart = d0.HasChart,
                    LevelText = d0.LevelText,
                    InoteRaw = d0.InoteRaw,
                };
            try
            {
                var conv = _charts.Convert(pkg.MaidataText, d.SimaiIndex, opt.Ma2Version);
                File.WriteAllText(layout.Ma2Path((int)d.Slot!.Value), conv.Ma2Text);
                result.Add(layout.Ma2Path((int)d.Slot!.Value), "ma2");
                charts.Add((d, conv));
                result.Difficulties.Add((d.Slot!.Value, d.Level, d.LevelDecimal, conv.NoteCount));
                result.Warnings.AddRange(conv.Warnings);
            }
            catch (ChartConversionException ex)
            {
                result.Warnings.Add($"Chart {d.Slot} skipped: {ex.Message}");
                skipReasons.Add($"{d.Slot}: {ex.Message}");
                anyUnsupported |= ex.Unsupported;
            }
        }
        if (charts.Count == 0)
        {
            // Give the real reason(s) — not just "nothing converted". When every difficulty uses
            // AstroDX-only notation (e.g. touch-zone slides), say so plainly so the user knows it's a
            // maimai format limitation, not a tool failure.
            string detail = skipReasons.Count > 0
                ? " Reason: " + string.Join("; ", skipReasons)
                : "";
            string hint = anyUnsupported
                ? " This chart relies on AstroDX effects (touch-zone slides) that the maimai DX chart" +
                  " format does not support, so it cannot be converted to a playable maimai chart."
                : "";
            throw new InvalidOperationException($"No difficulties converted — cannot build a package.{detail}{hint}");
        }

        // Stage 2b: lead-in normalisation (official convention, mirrored from MaiChartManager's importer):
        // the first note must not sit in bar 0 — bar 0 is the lead-in where official tracks carry their
        // 4-beat count-in. If any difficulty starts in bar 0, shift EVERY chart +1 bar (audio is shared)
        // and prepend matching audio (with the count-in ticks) below. Also resolve the real chart BPM here:
        // charts without &wholebpm otherwise produce "BPM 0" metadata.
        double chartBpm = meta.WholeBpm > 0 ? meta.WholeBpm : Ma2Shifter.FirstBpm(charts[0].conv.Ma2Text);
        int shiftBars = charts.Any(c => Ma2Shifter.FirstNoteBar(c.conv.Ma2Text) == 0) ? 1 : 0;
        double barSec = chartBpm > 0 ? 240.0 / chartBpm : 0; // 4/4 assumed (matches our MET_DEF output)
        if (shiftBars > 0 && barSec > 0)
        {
            foreach (var c in charts)
            {
                if (c.diff.Slot is not { } slot) continue;
                string shifted = Ma2Shifter.ShiftBars(c.conv.Ma2Text, shiftBars);
                File.WriteAllText(layout.Ma2Path((int)slot), shifted);
            }
            _log.Info($"Charts shifted +{shiftBars} bar ({barSec:0.00}s) so the first note starts at bar 1; audio gets a matching lead-in.");
        }
        else if (shiftBars > 0)
        {
            result.Warnings.Add("Chart starts at bar 0 but the BPM could not be determined — no lead-in applied.");
            shiftBars = 0;
        }

        // Stage 3: metadata. The song is bucketed into the custom VERSION tab via AddVersion.id.
        // Build the base MusicBuildOptions (the GUI may supply title/artist/genre overrides via
        // opt.MusicOptions), then ALWAYS overlay the custom-version AddVersion/Version when BuildCategory
        // is on — otherwise a caller-supplied MusicOptions would keep the stale default AddVersion (24)
        // and the song would never land in the Custom version tab.
        var mbo = opt.MusicOptions ?? new MusicBuildOptions { GenreId = opt.Genre.GenreId, GenreName = opt.Genre.Name };
        if (opt.BuildCategory)
            mbo = mbo with
            {
                AddVersion = new Metadata.Serialize.IdStr(opt.Version.VersionId, opt.Version.Name),
                Version = opt.Version.VersionCode,
            };
        var data = MusicXmlBuilder.Build(meta, alloc, charts, mbo, fallbackBpm: chartBpm);
        File.WriteAllText(layout.MusicXmlPath, MusicXml.Serialize(data));
        result.Add(layout.MusicXmlPath, "Music.xml");

        var genreMgr = new GenreManager();
        Directory.CreateDirectory(layout.GenreDir);
        File.WriteAllText(layout.GenreXmlPath, genreMgr.BuildGenreXml(opt.Genre));
        result.Add(layout.GenreXmlPath, "MusicGenre.xml");
        string? existingSort = FindFirst(opt.GameDataDir, "MusicGenreSort.xml");
        File.WriteAllText(layout.GenreSortPath, genreMgr.MergeSort(opt.Genre, existingSort is null ? null : File.ReadAllText(existingSort)));
        result.Add(layout.GenreSortPath, "MusicGenreSort.xml");

        // Stage 3b: custom VERSION category (so the song appears under a "Custom" version, sorted newest)
        // plus a loose tab-title image (AquaMai LoadLocalImages) so the tab shows "Custom" not the Others plate.
        if (opt.BuildCategory)
        {
            var verMgr = new VersionManager();
            Directory.CreateDirectory(layout.VersionDir(opt.Version.VersionId));
            File.WriteAllText(layout.VersionXmlPath(opt.Version.VersionId), verMgr.BuildVersionXml(opt.Version));
            result.Add(layout.VersionXmlPath(opt.Version.VersionId), "MusicVersion.xml");
            try
            {
                var tab = new Images.TabTitleImage(opt.FfmpegPath, log: _log);
                tab.Build(layout.TabTitlePath(opt.Version.FileName), opt.Version.NameTwoLine, opt.Version.Color);
                result.Add(layout.TabTitlePath(opt.Version.FileName), "tabtitle");
                // Also drop a global copy so it works whether AquaMai scans the option dir or LocalAssets.
                Directory.CreateDirectory(layout.LocalAssetsDir);
                File.Copy(layout.TabTitlePath(opt.Version.FileName), layout.LocalAssetsTabTitlePath(opt.Version.FileName), true);
                result.Add(layout.LocalAssetsTabTitlePath(opt.Version.FileName), "tabtitle");
            }
            catch (Exception ex) { result.Warnings.Add($"Tab-title image not built: {ex.Message} (Custom tab will show the default 'Others' plate)."); }
        }

        // Stage 4: audio
        if (opt.BuildAudio)
        {
            string? donor = opt.DonorAcbPath ?? LocateDonor(opt);
            if (donor is null)
                result.Warnings.Add("No donor acb found — audio not built (song will use fallback audio in-game). Pass a donor or game SoundData.");
            else
            {
                try
                {
                    var ffmpeg = new FfmpegDecoder(opt.FfmpegPath, log: _log);
                    var pipeline = new CriAudioPipeline(ffmpeg, new HcaEncoder(), new CriAcbMuxer(_log), log: _log);
                    var audio = pipeline.Build(new AudioBuildRequest
                    {
                        SourceAudioPath = pkg.Audio!.Path,
                        BaseId = alloc.BaseId,
                        OutputDir = layout.SoundDataDir,
                        PreviewStartSec = opt.PreviewStartSec,
                        PreviewLengthSec = opt.PreviewLengthSec,
                        FirstOffsetSec = meta.FirstOffsetSeconds,
                        // Align chart t=0 with audio t=0: prepend the bar-shift, minus simai's &first
                        // (positive &first = the chart's beat 1 sits that far into the source audio).
                        LeadInSec = shiftBars * barSec - meta.FirstOffsetSeconds,
                        CountInBpm = opt.CountIn && shiftBars > 0 ? chartBpm : null,
                        DonorAcbPath = donor,
                        EncryptHca = opt.EncryptHca,
                    });
                    result.Add(audio.AcbPath, "acb");
                    result.Add(audio.AwbPath, "awb");
                    result.AudioBuilt = true;
                }
                catch (Exception ex)
                {
                    result.Warnings.Add($"Audio build failed: {ex.Message}");
                }
            }
        }

        // Stage 5: jacket (backend by mode)
        if (opt.BuildJacket && pkg.Jacket is not null)
        {
            IJacketPipeline jacket = opt.Mode == OutputMode.AquaMai
                ? new AquaMaiJacketPipeline(opt.FfmpegPath, log: _log)
                : new StockJacketPipeline(opt.FfmpegPath, log: _log);
            string jacketOut = opt.Mode == OutputMode.AquaMai ? layout.JacketPngPath : layout.JacketAbPath;
            try
            {
                jacket.Build(pkg.Jacket.Path, jacketOut, opt.JacketSize);
                result.Add(jacketOut, "jacket");
                result.JacketBuilt = true;
            }
            catch (StockNotImplementedException ex) { result.Warnings.Add(ex.Message); } // becomes a validation error in Stock
            catch (Exception ex) { result.Warnings.Add($"Jacket build failed: {ex.Message}"); }
        }
        else if (opt.BuildJacket) result.Warnings.Add("No jacket image in package.");

        // Stage 5: movie — mode-aware. The play-start gate waits for the movie to reach ReadyForRendering.
        // A song with NO per-song movie falls back to the game's dummy.dat, which prepares fine (every
        // movie-less official song uses it) — so "no movie" does NOT hang. A malformed per-song USM, by
        // contrast, IS found but fails to prepare → the gate hangs forever. Therefore:
        //   • AquaMai + real video → loose H.264 mp4 (AquaMai VideoPlayer).
        //   • AquaMai + no video   → ship NOTHING: dummy.dat satisfies the gate and AquaMai's
        //                            MovieLoader.JacketAsMovie shows the jacket as the background.
        //   • Stock               → a CRI USM at MovieData/%06d.dat (needed for non-AquaMai games).
        if (opt.BuildMovie)
        {
            try
            {
                if (opt.Mode == OutputMode.AquaMai)
                {
                    if (pkg.Movie is not null)
                    {
                        new AquaMaiMoviePipeline(opt.FfmpegPath, log: _log).Build(new MovieBuildRequest
                        {
                            SourceVideoPath = pkg.Movie.Path,
                            FallbackImagePath = pkg.Jacket?.Path,
                            OutputPath = layout.AquaMaiMoviePath,
                        });
                        result.Add(layout.AquaMaiMoviePath, "movie");
                        result.MovieBuilt = true;
                    }
                    else
                    {
                        _log.Info("AquaMai + no source video: no movie file shipped — dummy.dat satisfies the play-start gate and AquaMai shows the jacket as the background (JacketAsMovie).");
                    }
                }
                else // Stock
                {
                    string? movieSrc = pkg.Movie?.Path;
                    string? jacketSrc = pkg.Jacket?.Path;
                    if (movieSrc is null && jacketSrc is null)
                        result.Warnings.Add("Stock mode: no video and no jacket — cannot build a background movie.");
                    else
                    {
                        new StockMoviePipeline(opt.FfmpegPath, log: _log).Build(new MovieBuildRequest
                        {
                            SourceVideoPath = movieSrc,
                            FallbackImagePath = jacketSrc,
                            OutputPath = layout.StockMoviePath,
                        });
                        result.Add(layout.StockMoviePath, "movie");
                        result.MovieBuilt = true;
                    }
                }
            }
            catch (Exception ex) { result.Warnings.Add($"Movie build failed ({opt.Mode}): {ex.Message}"); }
        }

        // Stage 6: validate (mode-aware)
        result.Validation = new PackageValidator().Validate(layout, data, result, opt.Mode);
        return result;
    }

    private string? LocateDonor(ConversionOptions opt)
    {
        string? soundDir = null;
        if (opt.GameDataDir is not null)
        {
            foreach (var root in EnumerateDataRoots(opt.GameDataDir))
            {
                var sd = Path.Combine(root, "SoundData");
                if (Directory.Exists(sd)) { soundDir = sd; break; }
            }
        }
        return soundDir is null ? null : new DonorLocator(_log).FindCompatible(soundDir)?.AcbPath;
    }

    internal static List<string> EnumerateDataRoots(string gameDir)
    {
        var roots = new List<string>();
        foreach (var d in Directory.EnumerateDirectories(gameDir, "A???"))
        {
            var name = Path.GetFileName(d);
            if (name.Length == 4 && int.TryParse(name.AsSpan(1), out _)) roots.Add(d);
        }
        if (roots.Count == 0) roots.Add(gameDir);
        return roots;
    }

    private static string? FindFirst(string? root, string fileName)
    {
        if (root is null || !Directory.Exists(root)) return null;
        try { return Directory.EnumerateFiles(root, fileName, SearchOption.AllDirectories).FirstOrDefault(); }
        catch { return null; }
    }
}
