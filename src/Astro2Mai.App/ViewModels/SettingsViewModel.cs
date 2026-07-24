using System.Diagnostics;
using System.IO;
using System.Reflection;
using Astro2Mai.App.Services;
using Microsoft.Win32;

namespace Astro2Mai.App.ViewModels;

public sealed class SettingsViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;

    public SettingsViewModel(ShellViewModel shell)
    {
        _shell = shell;
        ChangeGameCommand = new RelayCommand(() => _ = ChangeGameAsync(), () => !IsBusy);
        BrowseFfmpegCommand = new RelayCommand(BrowseFfmpeg);
        OpenAppDataCommand = new RelayCommand(() => OpenFolder(SettingsService.Dir));
        OpenBackupsCommand = new RelayCommand(OpenBackups);
        RefreshFromShell();
    }

    public RelayCommand ChangeGameCommand { get; }
    public RelayCommand BrowseFfmpegCommand { get; }
    public RelayCommand OpenAppDataCommand { get; }
    public RelayCommand OpenBackupsCommand { get; }

    private bool _isBusy;
    public bool IsBusy { get => _isBusy; set { if (Set(ref _isBusy, value)) ChangeGameCommand.RaiseCanExecuteChanged(); } }

    // -- game ---------------------------------------------------------------
    private string _gamePath = "";
    public string GamePath { get => _gamePath; set => Set(ref _gamePath, value); }
    private string _gameSummary = "";
    public string GameSummary { get => _gameSummary; set => Set(ref _gameSummary, value); }
    private string _aquaMaiChip = "";
    public string AquaMaiChip { get => _aquaMaiChip; set => Set(ref _aquaMaiChip, value); }
    private bool _aquaMai;
    public bool AquaMai { get => _aquaMai; set => Set(ref _aquaMai, value); }

    // -- conversion ---------------------------------------------------------
    public int ModeIndex
    {
        get => _shell.Settings.ModeOverride switch { "Stock" => 1, "AquaMai" => 2, _ => 0 };
        set
        {
            _shell.Settings.ModeOverride = value switch { 1 => "Stock", 2 => "AquaMai", _ => "Auto" };
            _shell.SaveSettings();
            Raise();
            _shell.Convert.OnGameChanged();
        }
    }

    public string GenreName
    {
        get => _shell.Settings.GenreName;
        set
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            _shell.Settings.GenreName = value.Trim();
            _shell.SaveSettings();
            Raise();
        }
    }

    public string GenreIdText
    {
        get => _shell.Settings.GenreId.ToString();
        set
        {
            if (int.TryParse(value, out var id) && id is > 0 and < 1000)
            {
                _shell.Settings.GenreId = id;
                _shell.SaveSettings();
            }
            Raise();
        }
    }

    // -- tools --------------------------------------------------------------
    public string FfmpegPath
    {
        get => _shell.Settings.FfmpegPath;
        set
        {
            _shell.Settings.FfmpegPath = string.IsNullOrWhiteSpace(value) ? "ffmpeg" : value.Trim();
            _shell.SaveSettings();
            Raise();
            RefreshFfmpeg();
        }
    }

    private bool _ffmpegFound;
    public bool FfmpegFound { get => _ffmpegFound; set => Set(ref _ffmpegFound, value); }
    private string _ffmpegStatus = "";
    public string FfmpegStatus { get => _ffmpegStatus; set => Set(ref _ffmpegStatus, value); }

    public string VersionText
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return $"Astro2Mai {v?.Major}.{v?.Minor}  -  GPL-2.0-or-later  -  built on MaiLib, VGAudio, SonicAudioTools and WPF-UI";
        }
    }

    // -- refresh ------------------------------------------------------------
    public void RefreshFromShell()
    {
        var g = _shell.Game;
        GamePath = _shell.Settings.GameDir ?? "";
        if (g?.Ok == true)
        {
            GameSummary = $"{g.SongCount:N0} songs  -  {g.OptionCount} data folders  -  audio template {(g.DonorAvailable ? "OK" : "missing")}";
            AquaMai = g.AquaMaiDetected;
            AquaMaiChip = g.AquaMaiDetected ? "AquaMai detected" : "Stock game";
        }
        else
        {
            GameSummary = "Not validated yet";
            AquaMai = false;
            AquaMaiChip = "";
        }
        RefreshFfmpeg();
        Raise(nameof(ModeIndex));
        Raise(nameof(GenreName));
        Raise(nameof(GenreIdText));
        Raise(nameof(FfmpegPath));
    }

    private void RefreshFfmpeg()
    {
        var found = GameEnvironment.FindFfmpeg(_shell.Settings.FfmpegPath);
        FfmpegFound = found is not null;
        FfmpegStatus = found is not null ? $"Found  -  {found}" : "Not found - audio and video conversion will fail";
    }

    private async Task ChangeGameAsync()
    {
        var dlg = new OpenFolderDialog { Title = "Select your maimai DX folder" };
        if (Directory.Exists(_shell.Settings.GameDir)) dlg.InitialDirectory = _shell.Settings.GameDir;
        if (dlg.ShowDialog() != true) return;

        IsBusy = true;
        var probe = await Task.Run(() => GameEnvironment.Probe(dlg.FolderName));
        IsBusy = false;

        if (probe.Ok)
        {
            _shell.ApplyGame(probe, navigateHome: false);
            RefreshFromShell();
        }
        else
        {
            var box = new Wpf.Ui.Controls.MessageBox
            {
                Title = "Not a maimai install",
                Content = probe.Error ?? "That folder does not look like a maimai DX install.",
                CloseButtonText = "OK",
            };
            await box.ShowDialogAsync();
        }
    }

    private void BrowseFfmpeg()
    {
        var dlg = new OpenFileDialog { Filter = "ffmpeg (ffmpeg.exe)|ffmpeg.exe|Executables (*.exe)|*.exe" };
        if (dlg.ShowDialog() == true) FfmpegPath = dlg.FileName;
    }

    private void OpenBackups()
    {
        var root = _shell.Game?.Paths?.Root;
        if (root is null) return;
        string dir = Path.Combine(root, "_astro2mai_backups");
        OpenFolder(Directory.Exists(dir) ? dir : root);
    }

    private static void OpenFolder(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            Process.Start("explorer.exe", dir);
        }
        catch { }
    }
}
