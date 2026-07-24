using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Astro2Mai.App.Services;
using Astro2Mai.Core.Adx;
using Astro2Mai.Core.Charts;
using Astro2Mai.Core.Install;
using Astro2Mai.Core.Metadata;
using Astro2Mai.Core.Packaging;
using Astro2Mai.Core.Simai;
using Microsoft.Win32;

namespace Astro2Mai.App.ViewModels;

/// <summary>The main page: drop an .adx, tweak metadata, one button converts and installs.</summary>
public sealed class ConvertViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;
    private InstalledSongRecord? _known;

    public ConvertViewModel(ShellViewModel shell)
    {
        _shell = shell;
        BrowseCommand = new RelayCommand(Browse, () => !IsBusy);
        ConvertCommand = new RelayCommand(() => _ = ConvertAsync(), () => !IsBusy && IsLoaded);
        ResetCommand = new RelayCommand(Reset, () => !IsBusy);
        OpenInstalledCommand = new RelayCommand(() => OpenInExplorer(InstalledFolderPath));
        OpenStagingCommand = new RelayCommand(() => OpenInExplorer(KeptStagingPath));
        ToggleLogCommand = new RelayCommand(() => ShowLog = !ShowLog);
    }

    public RelayCommand BrowseCommand { get; }
    public RelayCommand ConvertCommand { get; }
    public RelayCommand ResetCommand { get; }
    public RelayCommand OpenInstalledCommand { get; }
    public RelayCommand OpenStagingCommand { get; }
    public RelayCommand ToggleLogCommand { get; }

    // -- package state ------------------------------------------------------
    private string _adxPath = "";
    public string AdxPath { get => _adxPath; set => Set(ref _adxPath, value); }
    public string AdxFileName => Path.GetFileName(_adxPath);

    private bool _isLoaded;
    public bool IsLoaded { get => _isLoaded; set { if (Set(ref _isLoaded, value)) { Raise(nameof(NotLoaded)); RefreshCommands(); } } }
    public bool NotLoaded => !_isLoaded;

    private string _title = "";
    public string Title { get => _title; set => Set(ref _title, value); }
    private string _artist = "";
    public string Artist { get => _artist; set => Set(ref _artist, value); }
    private string _sortName = "";
    public string SortName { get => _sortName; set => Set(ref _sortName, value); }

    private BitmapImage? _jacketImage;
    public BitmapImage? JacketImage { get => _jacketImage; set { if (Set(ref _jacketImage, value)) Raise(nameof(HasJacketImage)); } }
    public bool HasJacketImage => _jacketImage is not null;

    public ObservableCollection<DifficultyRow> Difficulties { get; } = new();

    private bool _hasAudio, _hasJacket, _hasMovie;
    public bool HasAudio { get => _hasAudio; set => Set(ref _hasAudio, value); }
    public bool HasJacket { get => _hasJacket; set => Set(ref _hasJacket, value); }
    public bool HasMovie { get => _hasMovie; set => Set(ref _hasMovie, value); }
    private string _audioChip = "", _movieChip = "";
    public string AudioChip { get => _audioChip; set => Set(ref _audioChip, value); }
    public string MovieChip { get => _movieChip; set => Set(ref _movieChip, value); }

    private int _chartKindIndex; // 0 auto, 1 standard, 2 dx
    public int ChartKindIndex { get => _chartKindIndex; set => Set(ref _chartKindIndex, value); }
    private string _previewStartText = "";
    public string PreviewStartText { get => _previewStartText; set => Set(ref _previewStartText, value); }
    private string _previewLenText = "";
    public string PreviewLenText { get => _previewLenText; set => Set(ref _previewLenText, value); }

    private bool _installAsNew;
    public bool InstallAsNew { get => _installAsNew; set => Set(ref _installAsNew, value); }
    public bool HasKnownInstall => _known is not null;
    private string _updateBannerText = "";
    public string UpdateBannerText { get => _updateBannerText; set => Set(ref _updateBannerText, value); }

    // -- run state ----------------------------------------------------------
    private bool _isBusy;
    public bool IsBusy { get => _isBusy; set { if (Set(ref _isBusy, value)) RefreshCommands(); } }

    private string _statusText = "";
    public string StatusText { get => _statusText; set => Set(ref _statusText, value); }

    private bool _showLog;
    public bool ShowLog { get => _showLog; set => Set(ref _showLog, value); }
    private string _log = "";
    public string Log { get => _log; set => Set(ref _log, value); }

    private bool _showSuccess;
    public bool ShowSuccess { get => _showSuccess; set => Set(ref _showSuccess, value); }
    private string _successTitle = "";
    public string SuccessTitle { get => _successTitle; set => Set(ref _successTitle, value); }
    private string _successDetail = "";
    public string SuccessDetail { get => _successDetail; set => Set(ref _successDetail, value); }
    public string InstalledFolderPath { get; private set; } = "";

    private bool _showFailure;
    public bool ShowFailure { get => _showFailure; set => Set(ref _showFailure, value); }
    private string _failureTitle = "";
    public string FailureTitle { get => _failureTitle; set => Set(ref _failureTitle, value); }
    private string _failureDetail = "";
    public string FailureDetail { get => _failureDetail; set => Set(ref _failureDetail, value); }
    public string KeptStagingPath { get; private set; } = "";
    public bool HasKeptStaging => KeptStagingPath.Length > 0;

    public string ModePillText => ResolveMode() == OutputMode.AquaMai ? "AquaMai mode" : "Stock mode";

    public void OnGameChanged() => Raise(nameof(ModePillText));

    // -- actions ------------------------------------------------------------
    private void Browse()
    {
        var dlg = new OpenFileDialog { Filter = "AstroDX package (*.adx;*.zip)|*.adx;*.zip|All files (*.*)|*.*" };
        var last = _shell.Settings.LastAdxDir;
        if (!string.IsNullOrWhiteSpace(last) && Directory.Exists(last)) dlg.InitialDirectory = last;
        if (dlg.ShowDialog() == true) LoadPath(dlg.FileName);
    }

    public async void LoadPath(string path)
    {
        if (IsBusy || !File.Exists(path)) return;
        IsBusy = true;
        ClearResult();
        StatusText = "Reading package...";
        Log = "";
        try
        {
            var log = new UiLog(AppendLog);
            var loaded = await Task.Run(() =>
            {
                var pkg = new ZipAdxReader(log).Read(path);
                try
                {
                    var meta = SimaiMetadataParser.Parse(pkg.MaidataText);
                    byte[]? jacket = pkg.Jacket is not null && File.Exists(pkg.Jacket.Path)
                        ? File.ReadAllBytes(pkg.Jacket.Path) : null;
                    return (meta,
                        audio: pkg.Audio is null ? null : $"{pkg.Audio.SizeBytes / 1024.0 / 1024.0:0.#} MB",
                        hasJacket: pkg.Jacket is not null,
                        movie: pkg.Movie is null ? null : $"{pkg.Movie.SizeBytes / 1024.0 / 1024.0:0.#} MB",
                        jacket,
                        warnings: pkg.Warnings.ToList());
                }
                finally { try { if (Directory.Exists(pkg.WorkingDirectory)) Directory.Delete(pkg.WorkingDirectory, true); } catch { } }
            });

            AdxPath = path;
            Raise(nameof(AdxFileName));
            _shell.Settings.LastAdxDir = Path.GetDirectoryName(path);
            _shell.SaveSettings();

            Title = loaded.meta.Title;
            Artist = loaded.meta.Artist;
            SortName = loaded.meta.Title;
            ChartKindIndex = 0;
            PreviewStartText = "";
            PreviewLenText = "";

            Difficulties.Clear();
            foreach (var d in loaded.meta.PlayableDifficulties)
                Difficulties.Add(new DifficultyRow
                {
                    SimaiIndex = d.SimaiIndex,
                    Slot = d.Slot!.Value,
                    LevelText = d.LevelText,
                    Designer = d.Designer,
                });

            HasAudio = loaded.audio is not null;
            AudioChip = loaded.audio is null ? "No audio" : $"Audio  {loaded.audio}";
            HasJacket = loaded.hasJacket;
            HasMovie = loaded.movie is not null;
            MovieChip = loaded.movie is null ? "No video" : $"Video  {loaded.movie}";
            JacketImage = loaded.jacket is null ? null : ToBitmap(loaded.jacket);
            foreach (var w in loaded.warnings) AppendLog("! " + w);

            DetectKnownInstall();
            InstallAsNew = false;
            IsLoaded = true;
            StatusText = $"Ready - {Difficulties.Count} difficult{(Difficulties.Count == 1 ? "y" : "ies")} found.";
        }
        catch (Exception ex)
        {
            StatusText = "Could not read that package: " + ex.Message;
            AppendLog("x " + ex);
            IsLoaded = false;
        }
        finally { IsBusy = false; }
    }

    private void DetectKnownInstall()
    {
        _known = null;
        var game = _shell.Game;
        if (game?.Paths is not null)
        {
            _known = _shell.Settings.InstalledSongs
                .Where(r => string.Equals(r.Title.Trim(), Title.Trim(), StringComparison.OrdinalIgnoreCase))
                .Where(r => Directory.Exists(Path.Combine(game.Paths.StreamingAssets, r.OptionFolder)))
                .OrderByDescending(r => r.InstalledUtc)
                .FirstOrDefault();
        }
        UpdateBannerText = _known is null ? "" :
            $"Already installed as ID {_known.MusicId} in {_known.OptionFolder}. Converting again updates it in place (a backup is kept).";
        Raise(nameof(HasKnownInstall));
    }

    private async Task ConvertAsync()
    {
        var game = _shell.Game;
        if (game?.Paths is null) { StatusText = "Set up your game folder first (Settings)."; return; }

        // ffmpeg is needed for audio + video conversion
        string? ffmpeg = GameEnvironment.FindFfmpeg(_shell.Settings.FfmpegPath);
        if (ffmpeg is null && (HasAudio || HasMovie))
        {
            Fail("ffmpeg not found", "Audio and video conversion need ffmpeg. Install it or point to it in Settings > Tools.");
            return;
        }

        IsBusy = true;
        ClearResult();
        ShowLog = false;
        StatusText = "Converting...";

        bool replace = _known is not null && !InstallAsNew;
        string title = Title, artist = Artist, sortName = SortName;
        var known = _known;
        var mode = ResolveMode();
        var rows = Difficulties.ToList();
        string adx = AdxPath;
        var settings = _shell.Settings;
        int chartKindIndex = ChartKindIndex;
        double? prevStart = double.TryParse(PreviewStartText, out var ps) ? ps : null;
        double? prevLen = double.TryParse(PreviewLenText, out var pl) ? pl : null;

        string staging = "";
        List<(string from, string to)>? backupMoves = null;
        var log = new UiLog(AppendLog);

        try
        {
            var (result, install, optionFolder, recMode) = await Task.Run(() =>
            {
                var paths = GameLocator.Locate(settings.GameDir!);
                staging = GameEnvironment.NewStagingDir(title);

                // Updating an existing install: move it aside first so its id frees up.
                if (replace && known is not null)
                {
                    log.Info($"updating existing install - moving {known.OptionFolder} to backups");
                    backupMoves = GameEnvironment.MoveInstallToBackup(paths, known, "replace");
                }

                string option = replace && known is not null
                    ? known.OptionFolder
                    : GameEnvironment.NextFreeOptionFolder(paths);

                var opt = new ConversionOptions
                {
                    Mode = mode,
                    OutputDir = staging,
                    GameDataDir = paths.StreamingAssets,
                    DonorAcbPath = null, // auto-located from the game's SoundData
                    OptionFolder = option,
                    FfmpegPath = ffmpeg ?? settings.FfmpegPath,
                    ChartKindOverride = chartKindIndex switch { 1 => ChartKind.Standard, 2 => ChartKind.Dx, _ => null },
                    PreviewStartSec = prevStart,
                    PreviewLengthSec = prevLen,
                    ForcedMusicId = replace ? known!.MusicId : null,
                    Genre = new CustomGenreOptions { GenreId = settings.GenreId, Name = settings.GenreName },
                };
                opt.MusicOptions = new MusicBuildOptions
                {
                    GenreId = settings.GenreId,
                    GenreName = settings.GenreName,
                    TitleOverride = title,
                    ArtistOverride = artist,
                    SortNameOverride = sortName,
                };
                foreach (var row in rows)
                {
                    var (lv, dec, _) = SimaiMetadataParser.ParseLevel(row.LevelText);
                    opt.DifficultyOverrides[row.Slot] = new DifficultyEdit { Level = lv, LevelDecimal = dec, Designer = row.Designer };
                }

                var conv = new Astro2MaiConverter(log).Convert(adx, opt);

                if (conv.Validation is { Ok: false })
                    throw new ConversionFailedException(conv);

                var res = new Installer(log).Install(staging, option, paths, conv.Allocation.MusicId,
                    new InstallOptions { Overwrite = replace });
                return (conv, res, option, mode);
            });

            // update note counts in the grid
            foreach (var d in result.Difficulties)
            {
                var row = Difficulties.FirstOrDefault(r => r.Slot == d.slot);
                if (row is not null) row.Notes = d.notes;
            }

            // remember / update the install record
            var rec = replace && known is not null ? known : new InstalledSongRecord();
            rec.Title = title;
            rec.Artist = artist;
            rec.MusicId = result.Allocation.MusicId;
            rec.BaseId = result.Allocation.BaseId;
            rec.OptionFolder = optionFolder;
            rec.HasMovie = result.MovieBuilt && recMode == OutputMode.AquaMai;
            rec.Mode = recMode.ToString();
            rec.InstalledUtc = DateTime.UtcNow;
            if (!replace || known is null) settings.InstalledSongs.Add(rec);
            _shell.SaveSettings();
            _known = rec;
            DetectKnownInstall();

            try { Directory.Delete(staging, true); } catch { }

            int warn = result.Warnings.Count + (result.Validation?.Warnings.Count ?? 0);
            foreach (var w in result.Warnings) AppendLog("! " + w);
            if (result.Validation is not null) foreach (var w in result.Validation.Warnings) AppendLog("! " + w);

            InstalledFolderPath = install.OptionDirInstalled;
            SuccessTitle = replace ? $"Updated - ID {result.Allocation.MusicId} in {optionFolder}" :
                                     $"Installed - ID {result.Allocation.MusicId} in {optionFolder}";
            SuccessDetail = $"Restart maimai and look under \"{settings.GenreName}\"."
                            + (warn > 0 ? $"  ({warn} warning{(warn == 1 ? "" : "s")} - see log)" : "");
            ShowSuccess = true;
            StatusText = "";
        }
        catch (Exception ex)
        {
            if (backupMoves is not null)
            {
                AppendLog("restoring previous install from backup...");
                GameEnvironment.RestoreFromBackup(backupMoves);
            }
            KeptStagingPath = Directory.Exists(staging) ? staging : "";
            Raise(nameof(HasKeptStaging));

            if (ex is ConversionFailedException cf)
            {
                var v = cf.Result.Validation!;
                Fail("Validation failed - nothing was installed",
                     string.Join("\n", v.Errors.Select(e => "- " + e)));
                foreach (var e in v.Errors) AppendLog("x " + e);
            }
            else
            {
                Fail("Conversion failed - nothing was changed", ex.Message);
                AppendLog("x " + ex);
            }
        }
        finally { IsBusy = false; }
    }

    private sealed class ConversionFailedException : Exception
    {
        public ConversionResult Result { get; }
        public ConversionFailedException(ConversionResult r) : base("validation failed") => Result = r;
    }

    private OutputMode ResolveMode() => _shell.Settings.ModeOverride switch
    {
        "Stock" => OutputMode.Stock,
        "AquaMai" => OutputMode.AquaMai,
        _ => _shell.Game?.AquaMaiDetected == true ? OutputMode.AquaMai : OutputMode.Stock,
    };

    private void Fail(string titleText, string detail)
    {
        FailureTitle = titleText;
        FailureDetail = detail;
        ShowFailure = true;
        ShowLog = true;
        StatusText = "";
    }

    private void ClearResult()
    {
        ShowSuccess = false;
        ShowFailure = false;
        KeptStagingPath = "";
        Raise(nameof(HasKeptStaging));
    }

    private void Reset()
    {
        ClearResult();
        IsLoaded = false;
        JacketImage = null;
        Difficulties.Clear();
        AdxPath = "";
        Raise(nameof(AdxFileName));
        Log = "";
        ShowLog = false;
        StatusText = "";
        _known = null;
        Raise(nameof(HasKnownInstall));
    }

    private static BitmapImage ToBitmap(byte[] bytes)
    {
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = new MemoryStream(bytes);
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    private static void OpenInExplorer(string path)
    {
        try { if (path.Length > 0) Process.Start("explorer.exe", path); } catch { }
    }

    private void AppendLog(string message)
    {
        void Do() => Log += message + Environment.NewLine;
        var app = Application.Current;
        if (app?.Dispatcher is { } d && !d.CheckAccess()) d.Invoke(Do);
        else Do();
    }

    private void RefreshCommands()
    {
        BrowseCommand.RaiseCanExecuteChanged();
        ConvertCommand.RaiseCanExecuteChanged();
        ResetCommand.RaiseCanExecuteChanged();
    }
}
