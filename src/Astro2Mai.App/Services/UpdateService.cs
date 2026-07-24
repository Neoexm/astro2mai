using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Astro2Mai.App.Services;

public sealed record UpdateInfo(Version Version, string Tag, string HtmlUrl, string? GuiZipUrl, string Notes);

/// <summary>
/// Checks the project's GitHub Releases for a newer version and, on request, downloads the GUI zip and
/// applies it in place (via a tiny updater script that waits for this app to exit, swaps the files, and
/// relaunches). All failures are non-fatal: the app keeps running and can fall back to the releases page.
/// </summary>
public sealed class UpdateService
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        c.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue(AppInfo.Name, AppInfo.CurrentVersionString));
        c.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return c;
    }

    /// <summary>Returns a newer release, or null (already current / no release / offline / repo not set).</summary>
    public async Task<UpdateInfo?> CheckAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await Http.GetAsync(AppInfo.LatestReleaseApiUrl, ct);
            if (!resp.IsSuccessStatusCode) return null; // 404 = no releases yet / repo not public
            await using var s = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(s, cancellationToken: ct);
            var root = doc.RootElement;

            string tag = root.TryGetProperty("tag_name", out var t) ? (t.GetString() ?? "") : "";
            if (root.TryGetProperty("draft", out var dr) && dr.GetBoolean()) return null;
            if (root.TryGetProperty("prerelease", out var pr) && pr.GetBoolean()) return null;
            var latest = ParseVersion(tag);
            if (latest is null || latest <= AppInfo.CurrentVersion) return null;

            string html = root.TryGetProperty("html_url", out var h) ? (h.GetString() ?? AppInfo.ReleasesPageUrl) : AppInfo.ReleasesPageUrl;
            string notes = root.TryGetProperty("body", out var b) ? (b.GetString() ?? "") : "";
            string? zip = null;
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var a in assets.EnumerateArray())
                {
                    string name = a.TryGetProperty("name", out var n) ? (n.GetString() ?? "") : "";
                    if (name.Contains("GUI", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        zip = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                        break;
                    }
                }
            }
            return new UpdateInfo(latest, tag, html, zip, notes);
        }
        catch { return null; } // offline / DNS / parse — never bother the user
    }

    /// <summary>
    /// Downloads the GUI zip, extracts it, writes an updater .cmd that waits for this process to exit,
    /// copies the new files over the app folder and relaunches, then returns true so the caller can shut
    /// down. Returns false if anything went wrong (caller should open the releases page instead).
    /// </summary>
    public async Task<bool> DownloadAndApplyAsync(UpdateInfo info, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(info.GuiZipUrl)) return false;
        try
        {
            string work = Path.Combine(Path.GetTempPath(), $"astro2mai_update_{info.Tag}");
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);

            string zipPath = Path.Combine(work, "gui.zip");
            await using (var resp = await Http.GetStreamAsync(info.GuiZipUrl!, ct))
            await using (var fs = File.Create(zipPath))
                await resp.CopyToAsync(fs, ct);

            string extract = Path.Combine(work, "new");
            ZipFile.ExtractToDirectory(zipPath, extract, overwriteFiles: true);

            string appDir = AppContext.BaseDirectory.TrimEnd('\\', '/');
            int pid = Environment.ProcessId;
            string cmd = Path.Combine(work, "apply_update.cmd");
            await File.WriteAllTextAsync(cmd, $"""
                @echo off
                setlocal
                rem wait for Astro2Mai (pid {pid}) to exit
                :waitloop
                tasklist /FI "PID eq {pid}" 2>nul | find "{pid}" >nul
                if not errorlevel 1 (
                    timeout /t 1 /nobreak >nul
                    goto waitloop
                )
                xcopy "{extract}\*" "{appDir}\" /E /Y /I >nul
                start "" "{appDir}\Astro2Mai.exe"
                endlocal
                """, ct);

            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"{cmd}\"",
                UseShellExecute = true,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            return true;
        }
        catch { return false; }
    }

    public static void OpenReleasesPage()
    {
        try { Process.Start(new ProcessStartInfo(AppInfo.ReleasesPageUrl) { UseShellExecute = true }); }
        catch { /* no browser */ }
    }

    private static Version? ParseVersion(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        string s = tag.TrimStart('v', 'V').Trim();
        int dash = s.IndexOfAny(new[] { '-', '+' });
        if (dash >= 0) s = s[..dash];
        var parts = s.Split('.');
        if (parts.Length == 2) s += ".0";
        return Version.TryParse(s, out var v) ? v : null;
    }
}
