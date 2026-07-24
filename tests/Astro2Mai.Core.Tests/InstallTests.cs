using Astro2Mai.Core.Install;
using Xunit;

namespace Astro2Mai.Core.Tests;

public class InstallTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "a2m_inst_" + Guid.NewGuid().ToString("N")[..8]);

    private (string game, string staging) Setup()
    {
        string game = Path.Combine(_root, "game", "Package");
        string sa = Path.Combine(game, "Sinmai_Data", "StreamingAssets", "A000", "music");
        Directory.CreateDirectory(sa);
        Directory.CreateDirectory(Path.Combine(game, "LocalAssets"));

        string staging = Path.Combine(_root, "staging");
        string opt = Path.Combine(staging, "A100", "music", "music007000");
        Directory.CreateDirectory(opt);
        File.WriteAllText(Path.Combine(opt, "Music.xml"), "<MusicData/>");
        File.WriteAllText(Path.Combine(opt, "007000_03.ma2"), "VERSION 1.04.00");
        Directory.CreateDirectory(Path.Combine(staging, "LocalAssets"));
        File.WriteAllBytes(Path.Combine(staging, "LocalAssets", "007000.mp4"), new byte[16]);
        return (game, staging);
    }

    [Fact]
    public void LocatesGamePaths()
    {
        var (game, _) = Setup();
        var paths = GameLocator.Locate(game);
        Assert.EndsWith("StreamingAssets", paths.StreamingAssets);
        Assert.EndsWith("LocalAssets", paths.LocalAssets);
        Assert.NotNull(paths.A000);
    }

    [Fact]
    public void InstallsOptionFolderAndLocalAssets()
    {
        var (game, staging) = Setup();
        var paths = GameLocator.Locate(game);
        var res = new Installer().Install(staging, "A100", paths, musicId: 7000);

        Assert.True(File.Exists(Path.Combine(paths.StreamingAssets, "A100", "music", "music007000", "Music.xml")));
        Assert.True(File.Exists(Path.Combine(paths.LocalAssets, "007000.mp4")));
        Assert.NotEmpty(res.Installed);
    }

    [Fact]
    public void RefusesToClobberWithoutOverwrite()
    {
        var (game, staging) = Setup();
        var paths = GameLocator.Locate(game);
        new Installer().Install(staging, "A100", paths, musicId: 7000);

        // Second install without overwrite → throws.
        Assert.Throws<InvalidOperationException>(() => new Installer().Install(staging, "A100", paths, musicId: 7000));

        // With overwrite → succeeds and makes a backup.
        var res = new Installer().Install(staging, "A100", paths, musicId: 7000, new InstallOptions { Overwrite = true });
        Assert.NotEmpty(res.BackedUp);
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }
}
