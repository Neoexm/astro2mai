using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using Astro2Mai.App.Services;

namespace Astro2Mai.App.ViewModels;

public sealed class InstalledSongVm : ObservableObject
{
    public InstalledSongRecord Record { get; }
    public InstalledSongVm(InstalledSongRecord r, bool exists)
    {
        Record = r;
        Exists = exists;
    }

    public string Title => Record.Title;
    public string Artist => string.IsNullOrWhiteSpace(Record.Artist) ? "Unknown artist" : Record.Artist;
    public string IdChip => $"ID {Record.MusicId}";
    public string FolderChip => Record.OptionFolder;
    public string ModeChip => Record.Mode;
    public string DateText => Record.InstalledUtc.ToLocalTime().ToString("d MMM yyyy");
    public bool Exists { get; }
    public bool Missing => !Exists;
}

/// <summary>Songs Astro2Mai has installed on this PC, with open / remove actions.</summary>
public sealed class LibraryViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;

    public LibraryViewModel(ShellViewModel shell)
    {
        _shell = shell;
        OpenCommand = new RelayCommandOf(Open);
        RemoveCommand = new RelayCommandOf(o => _ = RemoveAsync(o));
    }

    public ObservableCollection<InstalledSongVm> Items { get; } = new();

    private bool _isEmpty = true;
    public bool IsEmpty { get => _isEmpty; set => Set(ref _isEmpty, value); }

    public RelayCommandOf OpenCommand { get; }
    public RelayCommandOf RemoveCommand { get; }

    public void Refresh()
    {
        Items.Clear();
        var sa = _shell.Game?.Paths?.StreamingAssets;
        foreach (var r in _shell.Settings.InstalledSongs.OrderByDescending(r => r.InstalledUtc))
        {
            bool exists = sa is not null && Directory.Exists(Path.Combine(sa, r.OptionFolder));
            Items.Add(new InstalledSongVm(r, exists));
        }
        IsEmpty = Items.Count == 0;
    }

    private void Open(object? o)
    {
        if (o is not InstalledSongVm vm) return;
        var sa = _shell.Game?.Paths?.StreamingAssets;
        if (sa is null) return;
        string dir = Path.Combine(sa, vm.Record.OptionFolder);
        try { if (Directory.Exists(dir)) Process.Start("explorer.exe", dir); } catch { }
    }

    private async Task RemoveAsync(object? o)
    {
        if (o is not InstalledSongVm vm) return;
        var game = _shell.Game?.Paths;
        if (game is null) return;

        var box = new Wpf.Ui.Controls.MessageBox
        {
            Title = "Remove song",
            Content = $"Remove \"{vm.Title}\" from the game?\n\nThe files are moved into the game's _astro2mai_backups folder, not deleted.",
            PrimaryButtonText = "Remove",
            CloseButtonText = "Cancel",
            PrimaryButtonAppearance = Wpf.Ui.Controls.ControlAppearance.Danger,
        };
        var result = await box.ShowDialogAsync();
        if (result != Wpf.Ui.Controls.MessageBoxResult.Primary) return;

        try
        {
            GameEnvironment.MoveInstallToBackup(game, vm.Record, "uninstall");
        }
        catch (Exception ex)
        {
            var err = new Wpf.Ui.Controls.MessageBox { Title = "Remove failed", Content = ex.Message, CloseButtonText = "OK" };
            await err.ShowDialogAsync();
            return;
        }

        _shell.Settings.InstalledSongs.Remove(vm.Record);
        _shell.SaveSettings();
        Refresh();
    }
}
