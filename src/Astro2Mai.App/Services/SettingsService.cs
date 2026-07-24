using System.IO;
using System.Text.Json;

namespace Astro2Mai.App.Services;

/// <summary>One song installed into the game by Astro2Mai (used for updates and the Library page).</summary>
public sealed class InstalledSongRecord
{
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public int MusicId { get; set; }
    public int BaseId { get; set; }
    public string OptionFolder { get; set; } = "";
    public bool HasMovie { get; set; }
    public string Mode { get; set; } = "";
    public DateTime InstalledUtc { get; set; }
}

/// <summary>Persisted app settings, stored under %AppData%/Astro2Mai.</summary>
public sealed class AppSettings
{
    /// <summary>Root of the maimai install (Package / Sinmai_Data / StreamingAssets all accepted).</summary>
    public string? GameDir { get; set; }

    /// <summary>"Auto" (detect AquaMai), "Stock" or "AquaMai".</summary>
    public string ModeOverride { get; set; } = "Auto";

    public string GenreName { get; set; } = "Custom";
    public int GenreId { get; set; } = 250;
    public string FfmpegPath { get; set; } = "ffmpeg";
    public string? LastAdxDir { get; set; }

    public List<InstalledSongRecord> InstalledSongs { get; set; } = new();
}

public static class SettingsService
{
    public static string Dir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Astro2Mai");
    private static string FilePath => Path.Combine(Dir, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch { /* ignore corrupt settings */ }
        return new AppSettings();
    }

    public static void Save(AppSettings s)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* best effort */ }
    }
}
