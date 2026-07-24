using System.Reflection;

namespace Astro2Mai.App.Services;

/// <summary>App identity + where the auto-updater looks for releases.</summary>
public static class AppInfo
{
    public const string Name = "Astro2Mai";

    // ── GitHub repository the updater checks for new releases ────────────────────────────────
    // CHANGE THESE to your repository. The release workflow (.github/workflows/release.yml) publishes
    // GUI/CLI zips to https://github.com/<Owner>/<Repo>/releases on every v* tag; the updater compares
    // the latest release tag against the running version below.
    public const string RepoOwner = "maimaidxer";
    public const string RepoName = "Astro2Mai";

    public static string RepoSlug => $"{RepoOwner}/{RepoName}";
    public static string ReleasesPageUrl => $"https://github.com/{RepoOwner}/{RepoName}/releases";
    public static string LatestReleaseApiUrl => $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";

    /// <summary>Credit shown in the window title/About.</summary>
    public const string Credit = "by maimaidxer (Discord)";

    /// <summary>The running assembly version (e.g. 0.1.0). Set at publish time via -p:Version=.</summary>
    public static Version CurrentVersion =>
        Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);

    public static string CurrentVersionString
    {
        get
        {
            var v = CurrentVersion;
            return $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }
}
