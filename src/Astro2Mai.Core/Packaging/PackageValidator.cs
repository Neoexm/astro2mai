using Astro2Mai.Core.Metadata.Serialize;

namespace Astro2Mai.Core.Packaging;

/// <summary>
/// Validates a staged package before it is reported as complete or installed: every referenced file
/// exists, the Music.xml parses and its id matches, enabled charts resolve to real ma2 files, and
/// the audio/genre files are present. Errors block; warnings are informational.
/// </summary>
public sealed class PackageValidator
{
    public ValidationReport Validate(PackageLayout layout, MusicData data, ConversionResult result, OutputMode mode = OutputMode.Stock)
    {
        var rep = new ValidationReport();

        // Music.xml
        if (!File.Exists(layout.MusicXmlPath)) rep.Errors.Add("Music.xml is missing.");
        else
        {
            try
            {
                var reloaded = MusicXml.Deserialize(File.ReadAllText(layout.MusicXmlPath));
                if (reloaded.name.id != result.Allocation.MusicId)
                    rep.Errors.Add($"Music.xml id {reloaded.name.id} != allocated {result.Allocation.MusicId}.");

                // Every enabled chart must reference an existing, non-empty ma2.
                foreach (var n in reloaded.notesData.Where(n => n.isEnable))
                {
                    string ma2 = Path.Combine(layout.MusicDir, n.file.path);
                    if (!File.Exists(ma2)) rep.Errors.Add($"Enabled chart {n.file.path} is missing.");
                    else if (!File.ReadAllText(ma2).Contains("VERSION")) rep.Errors.Add($"{n.file.path} is not a valid ma2 (no VERSION header).");
                    if (n.maxNotes <= 0) rep.Warnings.Add($"{n.file.path} has maxNotes=0 (DX score will be wrong).");
                    if (n.musicLevelID <= 0) rep.Warnings.Add($"{n.file.path} has no level id.");
                }
                if (!reloaded.notesData.Any(n => n.isEnable)) rep.Errors.Add("No enabled difficulties.");
            }
            catch (Exception ex) { rep.Errors.Add($"Music.xml does not parse: {ex.Message}"); }
        }

        // Genre + version categories
        if (!File.Exists(layout.GenreXmlPath)) rep.Warnings.Add("Custom MusicGenre.xml missing (song may not show under its genre tab).");
        int addVer = data.AddVersion?.id ?? 0;
        if (addVer > 0 && !File.Exists(layout.VersionXmlPath(addVer)))
            rep.Warnings.Add($"Music.xml AddVersion id={addVer} has no MusicVersion.xml — the Custom version tab may not appear (or the game may error). Enable category output.");

        // Movie. A song with no per-song movie falls back to the game's dummy.dat (every movie-less
        // official song uses it) — so "no movie" loads fine. In AquaMai mode a jacket-only song ships no
        // movie on purpose: dummy.dat satisfies the play-start gate and AquaMai shows the jacket. In stock
        // mode a per-song USM is expected. (A malformed/found USM is what actually hangs the game, so we
        // only ship one when we can make it well-formed.)
        if (result.MovieBuilt)
        {
            if (mode == OutputMode.Stock && !File.Exists(layout.StockMoviePath))
                rep.Errors.Add("Stock movie reported built but the MovieData .dat is missing.");
            if (mode == OutputMode.AquaMai && !File.Exists(layout.AquaMaiMoviePath))
                rep.Errors.Add("AquaMai movie reported built but the LocalAssets .mp4 is missing.");
        }
        else if (mode == OutputMode.Stock)
        {
            rep.Warnings.Add("Stock mode: no per-song movie built — the game will use dummy.dat (a plain background). Fine, but non-AquaMai games won't show the jacket as a background.");
        }

        // Audio
        if (result.AudioBuilt)
        {
            if (!File.Exists(layout.AcbPath)) rep.Errors.Add("acb reported built but missing.");
            if (!File.Exists(layout.AwbPath)) rep.Errors.Add("awb reported built but missing.");
        }
        else rep.Warnings.Add("No audio (.acb/.awb) — the song will play a fallback track in-game until audio is built.");

        // Mode-specific asset requirements.
        if (mode == OutputMode.Stock)
        {
            // Jacket must be a real AssetBundle listed in the manifest.
            if (!result.JacketBuilt)
                rep.Errors.Add("Stock mode: jacket AssetBundle not generated (UnityFS jacket .ab + AssetBundleManifest merge is not implemented yet). The stock package is INCOMPLETE. Use --mode aquamai for a working loose-PNG package, or supply a prebuilt bundle.");
            else if (!File.Exists(layout.JacketAbPath))
                rep.Errors.Add("Stock jacket reported built but the .ab is missing.");
            rep.Warnings.Add("Stock mode: the jacket bundle must be merged into the game's AssetBundleManifest at install (single active manifest, last-wins). This install step is pending.");
        }
        else // AquaMai
        {
            rep.Warnings.Add("AquaMai mode: the jacket is a loose PNG and REQUIRES AquaMai (LoadLocalImages). The Custom tab image is also a loose PNG picked up by AquaMai. The movie USM and Music.xml/version data are stock-compatible.");
            if (!result.JacketBuilt) rep.Warnings.Add("No jacket — AquaMai placeholder will show.");
        }

        return rep;
    }
}
