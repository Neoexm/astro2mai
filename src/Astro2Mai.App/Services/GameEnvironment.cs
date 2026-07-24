using System.IO;
using Astro2Mai.Core.Install;

namespace Astro2Mai.App.Services;

/// <summary>Everything the app learned about the user's maimai install from one probe.</summary>
public sealed class GameProbeResult
{
    public bool Ok { get; init; }
    public string? Error { get; init; }
    public string Root { get; init; } = "";
    public GamePaths? Paths { get; init; }
    public string PackageDir { get; init; } = "";
    public int SongCount { get; init; }
    public int OptionCount { get; init; }
    public bool DonorAvailable { get; init; }
    public bool AquaMaiDetected { get; init; }
}

/// <summary>Read-only probing of the game install plus app-owned staging locations.</summary>
public static class GameEnvironment
{
    public static string StagingRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Astro2Mai", "staging");

    /// <summary>Validates a game root and gathers songs / options / donor / AquaMai facts. Read-only.</summary>
    public static GameProbeResult Probe(string root)
    {
        try
        {
            var paths = GameLocator.Locate(root);
            string packageDir = PackageDirOf(paths);

            int songs = 0, options = 0;
            bool donor = false;
            foreach (var dataRoot in DataRoots(paths.StreamingAssets))
            {
                options++;
                string musicDir = Path.Combine(dataRoot, "music");
                if (Directory.Exists(musicDir))
                {
                    try { songs += Directory.EnumerateFiles(musicDir, "Music.xml", SearchOption.AllDirectories).Count(); }
                    catch { /* unreadable subtree */ }
                }
                if (!donor)
                {
                    string sd = Path.Combine(dataRoot, "SoundData");
                    if (Directory.Exists(sd))
                        donor = Directory.EnumerateFiles(sd, "music*.acb")
                            .Any(acb => File.Exists(Path.ChangeExtension(acb, ".awb")));
                }
            }

            if (songs == 0)
                return new GameProbeResult { Ok = false, Root = root, Error = "No songs found under that folder - it does not look like a maimai DX install." };

            return new GameProbeResult
            {
                Ok = true,
                Root = root,
                Paths = paths,
                PackageDir = packageDir,
                SongCount = songs,
                OptionCount = options,
                DonorAvailable = donor,
                AquaMaiDetected = DetectAquaMai(packageDir),
            };
        }
        catch (Exception ex)
        {
            return new GameProbeResult { Ok = false, Root = root, Error = ex.Message };
        }
    }

    public static IEnumerable<string> DataRoots(string streamingAssets)
    {
        if (!Directory.Exists(streamingAssets)) yield break;
        foreach (var d in Directory.EnumerateDirectories(streamingAssets, "A???"))
        {
            var n = Path.GetFileName(d);
            if (n.Length == 4 && int.TryParse(n.AsSpan(1), out _)) yield return d;
        }
    }

    /// <summary>The folder Sinmai.exe lives in (two levels above StreamingAssets when possible).</summary>
    public static string PackageDirOf(GamePaths paths)
        => Directory.GetParent(Directory.GetParent(paths.StreamingAssets)?.FullName ?? paths.Root)?.FullName ?? paths.Root;

    public static bool DetectAquaMai(string packageDir)
    {
        try
        {
            string mods = Path.Combine(packageDir, "Mods");
            if (Directory.Exists(mods) &&
                Directory.EnumerateFiles(mods, "AquaMai*.dll").Any()) return true;
            return Directory.Exists(Path.Combine(packageDir, "MelonLoader")) && Directory.Exists(mods);
        }
        catch { return false; }
    }

    /// <summary>Resolves the ffmpeg executable: explicit path, or a PATH scan. Null when not found.</summary>
    public static string? FindFfmpeg(string configured)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(configured) && configured.Contains(Path.DirectorySeparatorChar) && File.Exists(configured))
                return Path.GetFullPath(configured);

            string exe = string.IsNullOrWhiteSpace(configured) || !configured.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                ? "ffmpeg.exe" : Path.GetFileName(configured);
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    string cand = Path.Combine(dir.Trim(), exe);
                    if (File.Exists(cand)) return cand;
                }
                catch { /* bad PATH entry */ }
            }
        }
        catch { }
        return null;
    }

    /// <summary>First free option folder name (A100..A999) in the game.</summary>
    public static string NextFreeOptionFolder(GamePaths game, IEnumerable<string>? reserved = null)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in DataRoots(game.StreamingAssets)) used.Add(Path.GetFileName(d));
        if (reserved is not null) foreach (var r in reserved) used.Add(r);
        for (int n = 100; n <= 999; n++)
        {
            string name = $"A{n:000}";
            if (!used.Contains(name)) return name;
        }
        throw new InvalidOperationException("No free option folder (A100-A999) available.");
    }

    public static string NewStagingDir(string title)
    {
        var safe = new string(title.Where(char.IsLetterOrDigit).Take(24).ToArray());
        if (safe.Length == 0) safe = "song";
        string dir = Path.Combine(StagingRoot, $"{DateTime.Now:yyyyMMdd_HHmmss}_{safe}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static void CleanupStaging(TimeSpan olderThan)
    {
        try
        {
            if (!Directory.Exists(StagingRoot)) return;
            foreach (var d in Directory.EnumerateDirectories(StagingRoot))
            {
                try
                {
                    if (DateTime.UtcNow - Directory.GetCreationTimeUtc(d) > olderThan)
                        Directory.Delete(d, true);
                }
                catch { /* in use */ }
            }
        }
        catch { }
    }

    /// <summary>Moves an installed song out of the game into a timestamped backup folder. Returns the moves made (dst, src) for undo.</summary>
    public static List<(string from, string to)> MoveInstallToBackup(GamePaths game, InstalledSongRecord rec, string reason)
    {
        var moves = new List<(string, string)>();
        string backupRoot = Path.Combine(game.Root, "_astro2mai_backups", $"{reason}_{DateTime.Now:yyyyMMdd_HHmmss}");
        Directory.CreateDirectory(backupRoot);

        string opt = Path.Combine(game.StreamingAssets, rec.OptionFolder);
        if (Directory.Exists(opt))
        {
            string dst = Path.Combine(backupRoot, rec.OptionFolder);
            Directory.Move(opt, dst);
            moves.Add((opt, dst));
        }
        if (rec.HasMovie)
        {
            string movie = Path.Combine(game.LocalAssets, $"{rec.BaseId:000000}.mp4");
            if (File.Exists(movie))
            {
                string dst = Path.Combine(backupRoot, $"{rec.BaseId:000000}.mp4");
                File.Move(movie, dst);
                moves.Add((movie, dst));
            }
        }
        return moves;
    }

    /// <summary>Puts backed-up files back where they came from (used when a replace fails mid-way).</summary>
    public static void RestoreFromBackup(List<(string from, string to)> moves)
    {
        foreach (var (from, to) in moves)
        {
            try
            {
                if (Directory.Exists(to) && !Directory.Exists(from)) Directory.Move(to, from);
                else if (File.Exists(to) && !File.Exists(from)) File.Move(to, from);
            }
            catch { /* leave in backup */ }
        }
    }
}
