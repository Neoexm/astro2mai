using Astro2Mai.Core.Abstractions;
using Astro2Mai.Core.Metadata;

namespace Astro2Mai.Core.Install;

/// <summary>Resolved paths of a maimai install.</summary>
public sealed class GamePaths
{
    public string Root { get; init; } = "";
    public string StreamingAssets { get; init; } = "";
    public string LocalAssets { get; init; } = "";
    public string? A000 { get; init; }
}

/// <summary>
/// Locates the key directories of a maimai install from a flexible root (the Package folder, the
/// Sinmai_Data folder, or StreamingAssets itself).
/// </summary>
public static class GameLocator
{
    public static GamePaths Locate(string root)
    {
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException($"Game path not found: {root}");

        string? sa = FirstExisting(
            Path.Combine(root, "Sinmai_Data", "StreamingAssets"),
            Path.Combine(root, "StreamingAssets"),
            Directory.Exists(Path.Combine(root, "A000")) ? root : null);
        if (sa is null)
            throw new InvalidOperationException($"Could not find StreamingAssets under '{root}'. Point at the Package folder or StreamingAssets.");

        // LocalAssets sits next to Sinmai.exe (typically the Package folder = two levels above StreamingAssets).
        string packageDir = Directory.GetParent(Directory.GetParent(sa)!.FullName)?.FullName ?? root;
        string la = FirstExisting(Path.Combine(packageDir, "LocalAssets"), Path.Combine(root, "LocalAssets"))
                    ?? Path.Combine(packageDir, "LocalAssets");

        return new GamePaths
        {
            Root = root,
            StreamingAssets = sa,
            LocalAssets = la,
            A000 = Directory.Exists(Path.Combine(sa, "A000")) ? Path.Combine(sa, "A000") : null,
        };
    }

    private static string? FirstExisting(params string?[] paths)
        => paths.FirstOrDefault(p => p is not null && Directory.Exists(p));
}

/// <summary>Backs up files/dirs before they are overwritten, under a timestamped backup folder.</summary>
public sealed class BackupManager
{
    public string BackupRoot { get; }
    public BackupManager(string gameRoot)
        => BackupRoot = Path.Combine(gameRoot, "_astro2mai_backups", DateTime.Now.ToString("yyyyMMdd_HHmmss"));

    public string BackupFile(string path)
    {
        Directory.CreateDirectory(BackupRoot);
        string dst = Path.Combine(BackupRoot, Path.GetFileName(path));
        File.Copy(path, dst, overwrite: true);
        return dst;
    }

    public string BackupDir(string dir)
    {
        string dst = Path.Combine(BackupRoot, Path.GetFileName(dir));
        Installer.CopyDirectory(dir, dst);
        return dst;
    }
}

public sealed class InstallResult
{
    public string OptionDirInstalled { get; set; } = "";
    public List<string> Installed { get; } = new();
    public List<string> BackedUp { get; } = new();
    public List<string> Warnings { get; } = new();
}

public sealed class InstallOptions
{
    /// <summary>Replace an existing option folder / LocalAssets file (a backup is always made first).</summary>
    public bool Overwrite { get; set; }
    /// <summary>Proceed even if the song id already exists elsewhere in the game.</summary>
    public bool IgnoreIdConflict { get; set; }
}

/// <summary>
/// Installs a staged package into a maimai install: copies the option folder into StreamingAssets and
/// the loose LocalAssets (movie) into the game's LocalAssets. Backs up anything it replaces, refuses
/// to clobber without <see cref="InstallOptions.Overwrite"/>, and uses atomic directory replacement.
/// </summary>
public sealed class Installer
{
    private readonly ILog _log;
    public Installer(ILog? log = null) => _log = log ?? new ConsoleLog(false);

    public InstallResult Install(string stagingDir, string optionFolder, GamePaths game, int? musicId = null, InstallOptions? options = null)
    {
        var opt = options ?? new InstallOptions();
        var result = new InstallResult();
        var backup = new BackupManager(game.Root);

        string srcOption = Path.Combine(stagingDir, optionFolder);
        if (!Directory.Exists(srcOption))
            throw new DirectoryNotFoundException($"Staged option folder not found: {srcOption}");

        // Id-conflict guard.
        if (musicId is int id && !opt.IgnoreIdConflict)
        {
            var used = MusicIdScanner.ScanUsedIds(GameRoots(game));
            if (used.Contains(id))
            {
                if (!opt.Overwrite)
                    throw new InvalidOperationException($"Song id {id} already exists in the game. Choose another id, or install with overwrite.");
                result.Warnings.Add($"Song id {id} already exists elsewhere — installing anyway (overwrite).");
            }
        }

        // Option folder.
        string dstOption = Path.Combine(game.StreamingAssets, optionFolder);
        if (Directory.Exists(dstOption))
        {
            if (!opt.Overwrite)
                throw new InvalidOperationException($"Option folder '{optionFolder}' already exists in the game. Use overwrite (a backup will be made) or choose another option folder.");
            string b = backup.BackupDir(dstOption);
            result.BackedUp.Add(b);
            _log.Info($"backed up existing {optionFolder} → {b}");
            Directory.Delete(dstOption, true);
        }

        // Atomic-ish: copy to a temp sibling, then move into place.
        string tmp = dstOption + ".a2m_tmp";
        if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        CopyDirectory(srcOption, tmp);
        Directory.Move(tmp, dstOption);
        foreach (var f in Directory.EnumerateFiles(dstOption, "*", SearchOption.AllDirectories)) result.Installed.Add(f);
        result.OptionDirInstalled = dstOption;
        _log.Info($"installed option folder → {dstOption}");

        // LocalAssets (movie).
        string srcLA = Path.Combine(stagingDir, "LocalAssets");
        if (Directory.Exists(srcLA))
        {
            Directory.CreateDirectory(game.LocalAssets);
            foreach (var file in Directory.EnumerateFiles(srcLA))
            {
                string dst = Path.Combine(game.LocalAssets, Path.GetFileName(file));
                if (File.Exists(dst))
                {
                    result.BackedUp.Add(backup.BackupFile(dst));
                    if (!opt.Overwrite) result.Warnings.Add($"Replaced existing LocalAssets/{Path.GetFileName(dst)} (backed up).");
                }
                File.Copy(file, dst, overwrite: true);
                result.Installed.Add(dst);
            }
        }

        return result;
    }

    private static IEnumerable<string> GameRoots(GamePaths game)
    {
        foreach (var d in Directory.EnumerateDirectories(game.StreamingAssets, "A???"))
        {
            var n = Path.GetFileName(d);
            if (n.Length == 4 && int.TryParse(n.AsSpan(1), out _)) yield return d;
        }
    }

    internal static void CopyDirectory(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var dir in Directory.EnumerateDirectories(src, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(dir.Replace(src, dst));
        foreach (var file in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
            File.Copy(file, file.Replace(src, dst), overwrite: true);
    }
}
