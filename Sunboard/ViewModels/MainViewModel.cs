using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using Sunboard.Commands;
using Sunboard.Models;
using Sunboard.Services;

namespace Sunboard.ViewModels;

public enum BannerSeverity
{
    Info,
    Warning,
    Error
}

public sealed record VoiceLimitPolicyOption(VoiceLimitPolicy Value, string Label)
{
    public override string ToString() => Label;
}

public sealed record OutputRoutingOption(OutputRoutingMode Value, string Label)
{
    public override string ToString() => Label;
}

public sealed record CategoryOption(string Key, string Name)
{
    public override string ToString() => Name;
}

public sealed class CategoryFilterItem : ViewModelBase
{
    private bool _isSelected;

    public CategoryFilterItem(string? categoryId, string name, bool isSelected, ICommand selectCommand)
    {
        CategoryId = categoryId;
        Name = name;
        _isSelected = isSelected;
        SelectCommand = selectCommand;
    }

    public string? CategoryId { get; }
    public string Name { get; }
    public ICommand SelectCommand { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

/// <summary>
/// Main ViewModel coordinating soundboard grid, audio controls, library operations, tray/startup, and settings persistence.
/// </summary>
public sealed class MainViewModel : ViewModelBase, IDisposable
{
    private const int DeckPageSize = 12;

    private readonly ISoundLibraryService _libraryService;
    private readonly IAudioService _audioService;
    private readonly IAudioDeviceService _audioDeviceService;
    private readonly ISettingsService _settingsService;
    private readonly IFileDialogService _fileDialogService;
    private readonly IShortcutService _shortcutService;
    private readonly IKeyboardHookService _hookService;
    private readonly IShortcutCaptureDialogService _captureDialogService;
    private readonly IAudioTrimDialogService _trimDialogService;
    private readonly IStartupService _startupService;
    private readonly ITrayService _trayService;
    private readonly ILoggingService _logging;
    private readonly DispatcherTimer _saveDebounceTimer;

    private string _activeSection = "Soundboard";
    private string _searchQuery = string.Empty;
    private string? _activeCategoryFilterId;
    private string _newCategoryName = string.Empty;
    private float _masterVolume;
    private bool _isMuted;
    private int _maxSimultaneousVoices;
    private VoiceLimitPolicy _voiceLimitPolicy;
    private bool _stopPreviousOnPlay;
    private OutputRoutingMode _outputRoutingMode;
    private string _selectedPrimaryKey = AudioDeviceInfo.DefaultSentinelId;
    private string _selectedSecondaryKey = AudioDeviceInfo.NoneSentinelId;
    private string? _savedPrimaryDeviceName;
    private string? _savedSecondaryDeviceName;
    private AudioOutputStatus _latestOutputStatus;
    private bool _isRefreshingDevices;
    private bool _isShortcutsPaused;
    private bool _minimizeToTray;
    private bool _closeToTray;
    private bool _startMinimizedToTray;
    private bool _startWithWindows;
    private bool _copyImportedSoundsToLibrary;
    private int _currentPage = 1;
    private int _totalPages = 1;
    private SoundTileViewModel? _selectedSound;
    private int _activePlaybackCount;
    private int _filteredCount;
    private bool _isImporting;
    private string? _statusBannerMessage;
    private BannerSeverity _statusBannerSeverity = BannerSeverity.Info;
    private bool _isStatusBannerVisible;
    private bool _hasPendingSave;
    private bool _disposed;

    public MainViewModel(
        ISoundLibraryService libraryService,
        IAudioService audioService,
        IAudioDeviceService audioDeviceService,
        ISettingsService settingsService,
        IFileDialogService fileDialogService,
        IShortcutService shortcutService,
        IKeyboardHookService hookService,
        IShortcutCaptureDialogService captureDialogService,
        IAudioTrimDialogService trimDialogService,
        IStartupService startupService,
        ITrayService trayService,
        ILoggingService logging)
    {
        _libraryService = libraryService ?? throw new ArgumentNullException(nameof(libraryService));
        _audioService = audioService ?? throw new ArgumentNullException(nameof(audioService));
        _audioDeviceService = audioDeviceService ?? throw new ArgumentNullException(nameof(audioDeviceService));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _fileDialogService = fileDialogService ?? throw new ArgumentNullException(nameof(fileDialogService));
        _shortcutService = shortcutService ?? throw new ArgumentNullException(nameof(shortcutService));
        _hookService = hookService ?? throw new ArgumentNullException(nameof(hookService));
        _captureDialogService = captureDialogService ?? throw new ArgumentNullException(nameof(captureDialogService));
        _trimDialogService = trimDialogService ?? throw new ArgumentNullException(nameof(trimDialogService));
        _startupService = startupService ?? throw new ArgumentNullException(nameof(startupService));
        _trayService = trayService ?? throw new ArgumentNullException(nameof(trayService));
        _logging = logging ?? throw new ArgumentNullException(nameof(logging));

        _masterVolume = Math.Clamp(_libraryService.CurrentSettings.MasterVolume, 0f, 1f);
        _isMuted = _libraryService.CurrentSettings.IsMuted;
        _maxSimultaneousVoices = Math.Clamp(_libraryService.CurrentSettings.MaxSimultaneousVoices, 1, 32);
        _voiceLimitPolicy = _libraryService.CurrentSettings.VoiceLimitPolicy;
        _stopPreviousOnPlay = _libraryService.CurrentSettings.StopPreviousOnPlay;
        _outputRoutingMode = _libraryService.CurrentSettings.OutputRoutingMode;
        _selectedPrimaryKey = string.IsNullOrWhiteSpace(_libraryService.CurrentSettings.SelectedPrimaryDeviceId)
            ? AudioDeviceInfo.DefaultSentinelId
            : _libraryService.CurrentSettings.SelectedPrimaryDeviceId!;
        _selectedSecondaryKey = string.IsNullOrWhiteSpace(_libraryService.CurrentSettings.SelectedSecondaryDeviceId)
            ? AudioDeviceInfo.NoneSentinelId
            : _libraryService.CurrentSettings.SelectedSecondaryDeviceId!;
        _savedPrimaryDeviceName = _libraryService.CurrentSettings.SelectedPrimaryDeviceName;
        _savedSecondaryDeviceName = _libraryService.CurrentSettings.SelectedSecondaryDeviceName;
        _latestOutputStatus = _audioService.OutputStatus;

        _minimizeToTray = _libraryService.CurrentSettings.MinimizeToTray;
        _closeToTray = _libraryService.CurrentSettings.CloseToTray;
        _startMinimizedToTray = _libraryService.CurrentSettings.StartMinimizedToTray;
        _startWithWindows = _startupService.IsStartupEnabled();
        _copyImportedSoundsToLibrary = _libraryService.CurrentSettings.CopyImportedSoundsToLibrary;

        PrimaryOutputDevices = [];
        SecondaryOutputDevices = [];
        CategoryFilters = [];
        EditableCategories = [];
        ManagedCategories = [];

        _audioService.SetMasterVolume(_masterVolume);
        _audioService.SetMuted(_isMuted);
        _audioService.ConfigurePlaybackLimits(_maxSimultaneousVoices, _voiceLimitPolicy);
        _audioService.SetStopPreviousOnPlay(_stopPreviousOnPlay);
        _audioService.PlaybackStateChanged += OnPlaybackStateChanged;
        _audioService.AudioErrorOccurred += OnAudioErrorOccurred;
        _audioService.OutputStatusChanged += OnAudioOutputStatusChanged;
        _audioDeviceService.DevicesChanged += OnAudioDevicesChanged;
        _hookService.ShortcutTriggered += OnShortcutTriggered;
        _shortcutService.BindingsChanged += OnShortcutBindingsChanged;
        _trayService.StopAllRequested += OnTrayStopAllRequested;
        _trayService.ToggleMuteRequested += OnTrayToggleMuteRequested;
        _trayService.ToggleShortcutsRequested += OnTrayToggleShortcutsRequested;

        Sounds = [];
        CurrentPageSlots = [];
        PageDots = [];
        GlobalShortcutBindings = [];
        foreach (SoundItem item in _libraryService.Sounds)
        {
            Sounds.Add(CreateTileViewModel(item));
            _audioService.SetSoundVolume(item.Id, item.Volume);
        }

        FilteredSounds = CollectionViewSource.GetDefaultView(Sounds);
        FilteredSounds.Filter = FilterSound;

        ImportSoundsCommand = new AsyncRelayCommand(
            ImportSoundsAsync,
            () => !IsImporting,
            ex => ShowBanner($"Gagal mengimpor file: {ex.Message}", BannerSeverity.Error));
        StopAllCommand = new RelayCommand(StopAll, () => ActivePlaybackCount > 0);
        ToggleMuteCommand = new RelayCommand(ToggleMute);
        NavigateCommand = new RelayCommand<string>(Navigate);
        DismissBannerCommand = new RelayCommand(DismissBanner);
        RefreshLibraryCommand = new RelayCommand(RefreshLibraryStatus);
        OpenSettingsFolderCommand = new RelayCommand(OpenSettingsFolder);
        ClearSearchCommand = new RelayCommand(() => SearchQuery = string.Empty, () => !string.IsNullOrEmpty(SearchQuery));
        TogglePauseShortcutsCommand = new RelayCommand(TogglePauseShortcuts, () => GlobalShortcutsEnabled);
        ToggleStopPreviousOnPlayCommand = new RelayCommand(() => StopPreviousOnPlay = !StopPreviousOnPlay);
        ResetDefaultShortcutsCommand = new RelayCommand(ResetDefaultShortcuts);
        ClearAudioCacheCommand = new RelayCommand(ClearAudioCache);
        RefreshAudioDevicesCommand = new RelayCommand(() => RefreshAudioDevices(showFeedbackBanner: true));
        OpenAudioSettingsCommand = new RelayCommand(() => ActiveSection = "Settings");
        CycleOutputRoutingModeCommand = new RelayCommand(CycleOutputRoutingMode);
        SelectCategoryFilterCommand = new RelayCommand<string?>(SelectCategoryFilter);
        AddCategoryCommand = new RelayCommand(AddCategory, () => !string.IsNullOrWhiteSpace(NewCategoryName));
        DeleteCategoryCommand = new RelayCommand<string>(DeleteCategory);
        OpenLibraryFolderCommand = new RelayCommand(OpenLibraryFolder);
        PreviousPageCommand = new RelayCommand(() => CurrentPage--, () => CurrentPage > 1);
        NextPageCommand = new RelayCommand(() => CurrentPage++, () => CurrentPage < TotalPages);
        GoToPageCommand = new RelayCommand<int>(page =>
        {
            if (page >= 1)
            {
                CurrentPage = page;
            }
        });

        RefreshCategoryLists();
        UpdateCounts();
        RefreshShortcutViews();
        RefreshAudioDevices(showFeedbackBanner: false);
        ApplyOutputRoutingToService(persist: false);
        SyncTrayState();
        SelectedSound = Sounds.FirstOrDefault();

        _saveDebounceTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(350)
        };
        _saveDebounceTimer.Tick += OnSaveDebounceTick;

        if (!string.IsNullOrWhiteSpace(_libraryService.StartupWarning))
        {
            ShowBanner(_libraryService.StartupWarning, BannerSeverity.Warning);
        }
        else if (HasOutputWarning)
        {
            ShowBanner(OutputHealthSummaryText, BannerSeverity.Warning);
        }
        else if (GlobalShortcutsEnabled && !_hookService.IsHookActive && !string.IsNullOrWhiteSpace(_hookService.LastHookError))
        {
            ShowBanner(_hookService.LastHookError!, BannerSeverity.Warning);
        }
    }

    public ObservableCollection<SoundTileViewModel> Sounds { get; }
    public ObservableCollection<DeckSlotViewModel> CurrentPageSlots { get; }
    public ObservableCollection<PageDotViewModel> PageDots { get; }
    public ObservableCollection<ShortcutBindingViewModel> GlobalShortcutBindings { get; }
    public ObservableCollection<AudioDeviceInfo> PrimaryOutputDevices { get; }
    public ObservableCollection<AudioDeviceInfo> SecondaryOutputDevices { get; }
    public ObservableCollection<CategoryFilterItem> CategoryFilters { get; }
    public ObservableCollection<CategoryOption> EditableCategories { get; }
    public ObservableCollection<SoundCategory> ManagedCategories { get; }
    public ICollectionView FilteredSounds { get; }

    public IReadOnlyList<OutputRoutingOption> OutputRoutingModes { get; } =
    [
        new(OutputRoutingMode.MainOnly, "Main Output Only"),
        new(OutputRoutingMode.SecondaryOnly, "Secondary Output Only"),
        new(OutputRoutingMode.Both, "Both Outputs (Main + Secondary)")
    ];

    public IReadOnlyList<string> AccentColorPalette { get; } =
    [
        "#F59E0B", "#8B5CF6", "#3B82F6", "#10B981",
        "#EF4444", "#EC4899", "#06B6D4", "#F97316"
    ];

    public IReadOnlyList<string> IconPalette { get; } =
    [
        "📢", "🎵", "🎙️", "😂", "🚨", "👏",
        "🔔", "🔥", "⚡", "💥", "🥁", "✨"
    ];

    public string AppVersion => "v1.0.0";
    public string SettingsFilePath => _settingsService.SettingsFilePath;
    public string LogDirectoryPath => _logging.LogDirectoryPath;
    public string LibraryDirectoryPath => _libraryService.EffectiveLibraryDirectory;
    public string StartupShortcutPath => _startupService.StartupShortcutPath;

    public bool MinimizeToTray
    {
        get => _minimizeToTray;
        set
        {
            if (SetProperty(ref _minimizeToTray, value))
            {
                _libraryService.UpdateTrayAndStartupSettings(value, CloseToTray, StartMinimizedToTray, StartWithWindows);
            }
        }
    }

    public bool CloseToTray
    {
        get => _closeToTray;
        set
        {
            if (SetProperty(ref _closeToTray, value))
            {
                _libraryService.UpdateTrayAndStartupSettings(MinimizeToTray, value, StartMinimizedToTray, StartWithWindows);
            }
        }
    }

    public bool StartMinimizedToTray
    {
        get => _startMinimizedToTray;
        set
        {
            if (SetProperty(ref _startMinimizedToTray, value))
            {
                _libraryService.UpdateTrayAndStartupSettings(MinimizeToTray, CloseToTray, value, StartWithWindows);
                if (StartWithWindows)
                {
                    StartupOperationResult res = _startupService.SetStartupEnabled(true, value);
                    if (!res.Succeeded)
                    {
                        ShowBanner(res.ErrorMessage ?? "Gagal memperbarui argumen startup.", BannerSeverity.Warning);
                    }
                }
            }
        }
    }

    public bool StartWithWindows
    {
        get => _startWithWindows;
        set
        {
            if (_startWithWindows == value)
            {
                return;
            }

            StartupOperationResult result = _startupService.SetStartupEnabled(value, StartMinimizedToTray);
            if (!result.Succeeded)
            {
                ShowBanner(result.ErrorMessage ?? "Gagal mengatur startup Windows.", BannerSeverity.Error);
                OnPropertyChanged();
                return;
            }

            _startWithWindows = value;
            OnPropertyChanged();
            _libraryService.UpdateTrayAndStartupSettings(MinimizeToTray, CloseToTray, StartMinimizedToTray, value);
            ShowBanner(
                value ? "Sunboard akan dijalankan otomatis saat login Windows." : "Auto-start saat login Windows dinonaktifkan.",
                BannerSeverity.Info);
        }
    }

    public bool CopyImportedSoundsToLibrary
    {
        get => _copyImportedSoundsToLibrary;
        set
        {
            if (SetProperty(ref _copyImportedSoundsToLibrary, value))
            {
                _libraryService.UpdateLibraryCopySettings(value);
            }
        }
    }

    public string NewCategoryName
    {
        get => _newCategoryName;
        set
        {
            if (SetProperty(ref _newCategoryName, value))
            {
                ((RelayCommand)AddCategoryCommand).RaiseCanExecuteChanged();
            }
        }
    }

    public OutputRoutingMode OutputRoutingMode
    {
        get => _outputRoutingMode;
        set
        {
            if (!SetProperty(ref _outputRoutingMode, value))
            {
                return;
            }

            ApplyOutputRoutingToService(persist: true);
        }
    }

    public bool IsMainOutputActive
    {
        get => OutputRoutingMode is OutputRoutingMode.MainOnly or OutputRoutingMode.Both;
        set
        {
            if (value == IsMainOutputActive)
            {
                return;
            }

            if (value)
            {
                OutputRoutingMode = OutputRoutingMode.Both;
            }
            else if (OutputRoutingMode == OutputRoutingMode.Both)
            {
                OutputRoutingMode = OutputRoutingMode.SecondaryOnly;
            }
            else
            {
                ShowBanner("Minimal satu output (Main atau Secondary) harus aktif.", BannerSeverity.Warning);
                OnPropertyChanged();
            }
        }
    }

    public bool IsSecondaryOutputActive
    {
        get => OutputRoutingMode is OutputRoutingMode.SecondaryOnly or OutputRoutingMode.Both;
        set
        {
            if (value == IsSecondaryOutputActive)
            {
                return;
            }

            if (value)
            {
                OutputRoutingMode = OutputRoutingMode == OutputRoutingMode.MainOnly
                    ? OutputRoutingMode.Both
                    : OutputRoutingMode.SecondaryOnly;
            }
            else if (OutputRoutingMode == OutputRoutingMode.Both)
            {
                OutputRoutingMode = OutputRoutingMode.MainOnly;
            }
            else
            {
                OutputRoutingMode = OutputRoutingMode.MainOnly;
            }
        }
    }

    public bool IsBothRoutingActive => OutputRoutingMode == OutputRoutingMode.Both;

    public string RoutingModeShortTooltip => OutputRoutingMode switch
    {
        OutputRoutingMode.MainOnly => "Mode saat ini: Main Output Only (klik untuk ganti ke Both)",
        OutputRoutingMode.Both => "Mode saat ini: Both Outputs — Dual Routing aktif (klik untuk ganti ke Secondary Only)",
        OutputRoutingMode.SecondaryOnly => "Mode saat ini: Secondary Output Only (klik untuk ganti ke Main Only)",
        _ => "Ganti mode routing output"
    };

    public string SelectedPrimarySelectionKey
    {
        get => _selectedPrimaryKey;
        set
        {
            if (_isRefreshingDevices || string.IsNullOrWhiteSpace(value) ||
                string.Equals(_selectedPrimaryKey, value, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _selectedPrimaryKey = value;
            AudioDeviceInfo? selected = PrimaryOutputDevices.FirstOrDefault(d =>
                string.Equals(d.SelectionKey, value, StringComparison.OrdinalIgnoreCase));
            _savedPrimaryDeviceName = selected?.Id is null ? null : selected.Name;
            OnPropertyChanged();
            ApplyOutputRoutingToService(persist: true);
        }
    }

    public string SelectedSecondarySelectionKey
    {
        get => _selectedSecondaryKey;
        set
        {
            if (_isRefreshingDevices || string.IsNullOrWhiteSpace(value) ||
                string.Equals(_selectedSecondaryKey, value, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _selectedSecondaryKey = value;
            AudioDeviceInfo? selected = SecondaryOutputDevices.FirstOrDefault(d =>
                string.Equals(d.SelectionKey, value, StringComparison.OrdinalIgnoreCase));
            _savedSecondaryDeviceName = selected?.Id is null ? null : selected.Name;
            OnPropertyChanged();
            ApplyOutputRoutingToService(persist: true);
        }
    }

    public bool HasOutputWarning
    {
        get
        {
            bool primaryNeedsCheck = OutputRoutingMode is OutputRoutingMode.MainOnly or OutputRoutingMode.Both;
            bool secondaryNeedsCheck = OutputRoutingMode is OutputRoutingMode.SecondaryOnly or OutputRoutingMode.Both;

            if (primaryNeedsCheck && (!_latestOutputStatus.IsPrimaryHealthy || IsSelectedDeviceUnavailable(PrimaryOutputDevices, _selectedPrimaryKey)))
            {
                return true;
            }

            if (secondaryNeedsCheck && (!_latestOutputStatus.IsSecondaryHealthy || IsSelectedDeviceUnavailable(SecondaryOutputDevices, _selectedSecondaryKey)))
            {
                return true;
            }

            return false;
        }
    }

    public string OutputHealthSummaryText
    {
        get
        {
            var issues = new List<string>();
            bool checkPrimary = OutputRoutingMode is OutputRoutingMode.MainOnly or OutputRoutingMode.Both;
            bool checkSecondary = OutputRoutingMode is OutputRoutingMode.SecondaryOnly or OutputRoutingMode.Both;

            if (checkPrimary)
            {
                if (IsSelectedDeviceUnavailable(PrimaryOutputDevices, _selectedPrimaryKey))
                {
                    issues.Add($"Main Output tidak tersedia: {_savedPrimaryDeviceName ?? "Unknown device"}");
                }
                else if (!_latestOutputStatus.IsPrimaryHealthy && !string.IsNullOrWhiteSpace(_latestOutputStatus.PrimaryWarning))
                {
                    issues.Add(_latestOutputStatus.PrimaryWarning!);
                }
            }

            if (checkSecondary)
            {
                if (_selectedSecondaryKey == AudioDeviceInfo.NoneSentinelId)
                {
                    issues.Add("Secondary Output belum dipilih.");
                }
                else if (IsSelectedDeviceUnavailable(SecondaryOutputDevices, _selectedSecondaryKey))
                {
                    issues.Add($"Secondary Output tidak tersedia: {_savedSecondaryDeviceName ?? "Unknown device"}");
                }
                else if (!_latestOutputStatus.IsSecondaryHealthy && !string.IsNullOrWhiteSpace(_latestOutputStatus.SecondaryWarning))
                {
                    issues.Add(_latestOutputStatus.SecondaryWarning!);
                }
            }

            if (issues.Count > 0)
            {
                return string.Join(" • ", issues);
            }

            return OutputRoutingMode switch
            {
                OutputRoutingMode.MainOnly => $"Siap: {GetSelectedLabel(PrimaryOutputDevices, _selectedPrimaryKey, "Default Windows Output")}",
                OutputRoutingMode.SecondaryOnly => $"Siap: {GetSelectedLabel(SecondaryOutputDevices, _selectedSecondaryKey, "Secondary Output")}",
                OutputRoutingMode.Both => $"Dual Output aktif: {GetSelectedLabel(PrimaryOutputDevices, _selectedPrimaryKey, "Default")} + {GetSelectedLabel(SecondaryOutputDevices, _selectedSecondaryKey, "Secondary")}",
                _ => "Output siap"
            };
        }
    }

    public string OutputModeText
    {
        get
        {
            string primaryShort = ShortenDeviceLabel(GetSelectedLabel(PrimaryOutputDevices, _selectedPrimaryKey, "Default Output"), 22);
            string secondaryShort = ShortenDeviceLabel(GetSelectedLabel(SecondaryOutputDevices, _selectedSecondaryKey, "No Secondary"), 22);

            return OutputRoutingMode switch
            {
                OutputRoutingMode.MainOnly => primaryShort,
                OutputRoutingMode.SecondaryOnly => $"2nd: {secondaryShort}",
                OutputRoutingMode.Both => $"Both: {primaryShort} + {secondaryShort}",
                _ => primaryShort
            };
        }
    }

    public IReadOnlyList<VoiceLimitPolicyOption> VoiceLimitPolicies { get; } =
    [
        new(VoiceLimitPolicy.StopOldest, "Stop oldest voice"),
        new(VoiceLimitPolicy.RejectNew, "Reject new trigger")
    ];

    public int MaxSimultaneousVoices
    {
        get => _maxSimultaneousVoices;
        set
        {
            int clamped = Math.Clamp(value, 1, 32);
            if (!SetProperty(ref _maxSimultaneousVoices, clamped))
            {
                return;
            }

            _audioService.ConfigurePlaybackLimits(clamped, VoiceLimitPolicy);
            _libraryService.UpdatePlaybackLimits(clamped, VoiceLimitPolicy, saveImmediately: false);
            OnPropertyChanged(nameof(MaxSimultaneousVoicesText));
            OnPropertyChanged(nameof(ActivePlaybackText));
            ScheduleDebouncedSave();
        }
    }

    public string MaxSimultaneousVoicesText => $"{MaxSimultaneousVoices} voices";

    public VoiceLimitPolicy VoiceLimitPolicy
    {
        get => _voiceLimitPolicy;
        set
        {
            if (!SetProperty(ref _voiceLimitPolicy, value))
            {
                return;
            }

            _audioService.ConfigurePlaybackLimits(MaxSimultaneousVoices, value);
            _libraryService.UpdatePlaybackLimits(MaxSimultaneousVoices, value, saveImmediately: true);
        }
    }

    public bool StopPreviousOnPlay
    {
        get => _stopPreviousOnPlay;
        set
        {
            if (!SetProperty(ref _stopPreviousOnPlay, value))
            {
                return;
            }

            _audioService.SetStopPreviousOnPlay(value);
            _libraryService.UpdateStopPreviousOnPlay(value);
            OnPropertyChanged(nameof(IsOverlapLimitEditable));
            OnPropertyChanged(nameof(StopPreviousToggleText));
            OnPropertyChanged(nameof(StopPreviousTooltip));
        }
    }

    public bool IsOverlapLimitEditable => !StopPreviousOnPlay;

    public string StopPreviousToggleText => StopPreviousOnPlay ? "Single Sound" : "Overlap Sounds";

    public string StopPreviousTooltip => StopPreviousOnPlay
        ? "Mode Single Sound aktif: memutar sound baru otomatis menghentikan sound sebelumnya (klik untuk ganti ke Overlap)"
        : "Mode Overlap aktif: beberapa sound dapat berbunyi bersamaan (klik untuk ganti ke Single Sound)";

    public string AudioCacheSummaryText
    {
        get
        {
            AudioCacheStats stats = _audioService.GetCacheStats();
            double usedMb = stats.CachedBytes / (1024.0 * 1024.0);
            double maxMb = stats.MaxCacheBytes / (1024.0 * 1024.0);
            return $"{stats.CachedSoundCount} cached • {usedMb:F1} MB / {maxMb:F0} MB";
        }
    }

    public bool GlobalShortcutsEnabled
    {
        get => _shortcutService.GlobalShortcutsEnabled;
        set
        {
            if (_shortcutService.GlobalShortcutsEnabled == value)
            {
                return;
            }

            _shortcutService.SetGlobalShortcutsEnabled(value);
            if (value && !_hookService.IsHookActive)
            {
                _hookService.Start();
            }

            OnPropertyChanged();
            OnPropertyChanged(nameof(ShortcutStatusText));
            OnPropertyChanged(nameof(SidebarStatusText));
            OnPropertyChanged(nameof(ShortcutToggleButtonText));
            ((RelayCommand)TogglePauseShortcutsCommand).RaiseCanExecuteChanged();
            SyncTrayState();
        }
    }

    public bool IsShortcutsPaused
    {
        get => _isShortcutsPaused;
        set
        {
            if (SetProperty(ref _isShortcutsPaused, value))
            {
                _hookService.IsPaused = value;
                OnPropertyChanged(nameof(ShortcutStatusText));
                OnPropertyChanged(nameof(SidebarStatusText));
                OnPropertyChanged(nameof(ShortcutToggleButtonText));
                SyncTrayState();
            }
        }
    }

    public string SidebarStatusText
    {
        get
        {
            if (!GlobalShortcutsEnabled)
            {
                return "Running";
            }

            if (!_hookService.IsHookActive)
            {
                return "Hook Error";
            }

            return IsShortcutsPaused ? "Shortcuts Paused" : "Shortcuts Active";
        }
    }

    public SoundTileViewModel? SelectedSound
    {
        get => _selectedSound;
        set
        {
            if (ReferenceEquals(_selectedSound, value))
            {
                return;
            }

            if (_selectedSound is not null)
            {
                _selectedSound.IsSelected = false;
            }

            _selectedSound = value;

            if (_selectedSound is not null)
            {
                _selectedSound.IsSelected = true;
            }

            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedSound));
        }
    }

    public bool HasSelectedSound => SelectedSound is not null;

    public int CurrentPage
    {
        get => _currentPage;
        set
        {
            int clamped = Math.Clamp(value, 1, Math.Max(1, TotalPages));
            if (!SetProperty(ref _currentPage, clamped))
            {
                return;
            }

            RebuildDeckPage();
            OnPropertyChanged(nameof(PageSummaryText));
            ((RelayCommand)PreviousPageCommand).RaiseCanExecuteChanged();
            ((RelayCommand)NextPageCommand).RaiseCanExecuteChanged();
        }
    }

    public int TotalPages
    {
        get => _totalPages;
        private set
        {
            if (SetProperty(ref _totalPages, value))
            {
                OnPropertyChanged(nameof(PageSummaryText));
                ((RelayCommand)PreviousPageCommand).RaiseCanExecuteChanged();
                ((RelayCommand)NextPageCommand).RaiseCanExecuteChanged();
            }
        }
    }

    public string PageSummaryText => $"Page {CurrentPage} / {TotalPages}";

    public string ShortcutStatusText
    {
        get
        {
            if (!GlobalShortcutsEnabled)
            {
                return "Shortcuts: Disabled";
            }

            if (!_hookService.IsHookActive)
            {
                return "Shortcuts: Hook Error";
            }

            return IsShortcutsPaused ? "Shortcuts: Paused" : "Shortcuts: Active";
        }
    }

    public string ShortcutToggleButtonText => !GlobalShortcutsEnabled
        ? "Shortcuts Off"
        : IsShortcutsPaused
            ? "Resume Shortcuts"
            : "Pause Shortcuts";

    public string ActiveSection
    {
        get => _activeSection;
        set
        {
            if (SetProperty(ref _activeSection, value))
            {
                OnPropertyChanged(nameof(SectionTitle));
                OnPropertyChanged(nameof(IsSoundboardVisible));
                OnPropertyChanged(nameof(IsLibraryVisible));
                OnPropertyChanged(nameof(IsSettingsVisible));
                OnPropertyChanged(nameof(IsSearchBarVisible));
            }
        }
    }

    public string SectionTitle => ActiveSection switch
    {
        "Library" => "Sound Library",
        "Settings" => "Settings",
        _ => "Soundboard"
    };

    public bool IsSoundboardVisible => ActiveSection == "Soundboard";
    public bool IsLibraryVisible => ActiveSection == "Library";
    public bool IsSettingsVisible => ActiveSection == "Settings";
    public bool IsSearchBarVisible => ActiveSection is "Soundboard" or "Library";

    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (SetProperty(ref _searchQuery, value))
            {
                _currentPage = 1;
                OnPropertyChanged(nameof(CurrentPage));
                FilteredSounds.Refresh();
                UpdateCounts();
                ((RelayCommand)ClearSearchCommand).RaiseCanExecuteChanged();
            }
        }
    }

    public float MasterVolume
    {
        get => _masterVolume;
        set
        {
            float clamped = Math.Clamp(value, 0f, 1f);
            if (Math.Abs(_masterVolume - clamped) < 0.001f)
            {
                return;
            }

            _masterVolume = clamped;
            OnPropertyChanged();
            OnPropertyChanged(nameof(MasterVolumePercentText));

            _audioService.SetMasterVolume(clamped);
            _libraryService.UpdateMasterSettings(clamped, IsMuted, saveImmediately: false);
            ScheduleDebouncedSave();
        }
    }

    public string MasterVolumePercentText => $"{Math.Round(MasterVolume * 100)}%";

    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            if (SetProperty(ref _isMuted, value))
            {
                OnPropertyChanged(nameof(MuteButtonText));
                _audioService.SetMuted(value);
                _libraryService.UpdateMasterSettings(MasterVolume, value, saveImmediately: true);
                SyncTrayState();
            }
        }
    }

    public string MuteButtonText => IsMuted ? "Muted" : "Mute";

    public int ActivePlaybackCount
    {
        get => _activePlaybackCount;
        private set
        {
            if (SetProperty(ref _activePlaybackCount, value))
            {
                ((RelayCommand)StopAllCommand).RaiseCanExecuteChanged();
                OnPropertyChanged(nameof(HasActivePlayback));
                OnPropertyChanged(nameof(ActivePlaybackText));
                SyncTrayState();
            }
        }
    }

    public bool HasActivePlayback => ActivePlaybackCount > 0;
    public string ActivePlaybackText => ActivePlaybackCount == 0
        ? "Idle"
        : $"{ActivePlaybackCount} / {MaxSimultaneousVoices} playing";

    public int TotalSoundsCount => Sounds.Count;
    public bool HasSounds => Sounds.Count > 0;
    public bool HasFilteredSounds => _filteredCount > 0;
    public string SoundsCountText => Sounds.Count == 1 ? "1 sound" : $"{Sounds.Count} sounds";

    public bool IsImporting
    {
        get => _isImporting;
        private set
        {
            if (SetProperty(ref _isImporting, value))
            {
                ((AsyncRelayCommand)ImportSoundsCommand).RaiseCanExecuteChanged();
            }
        }
    }

    public string? StatusBannerMessage
    {
        get => _statusBannerMessage;
        private set => SetProperty(ref _statusBannerMessage, value);
    }

    public BannerSeverity StatusBannerSeverity
    {
        get => _statusBannerSeverity;
        private set => SetProperty(ref _statusBannerSeverity, value);
    }

    public bool IsStatusBannerVisible
    {
        get => _isStatusBannerVisible;
        private set => SetProperty(ref _isStatusBannerVisible, value);
    }

    public ICommand ImportSoundsCommand { get; }
    public ICommand StopAllCommand { get; }
    public ICommand ToggleMuteCommand { get; }
    public ICommand NavigateCommand { get; }
    public ICommand DismissBannerCommand { get; }
    public ICommand RefreshLibraryCommand { get; }
    public ICommand OpenSettingsFolderCommand { get; }
    public ICommand ClearSearchCommand { get; }
    public ICommand TogglePauseShortcutsCommand { get; }
    public ICommand ToggleStopPreviousOnPlayCommand { get; }
    public ICommand ResetDefaultShortcutsCommand { get; }
    public ICommand ClearAudioCacheCommand { get; }
    public ICommand RefreshAudioDevicesCommand { get; }
    public ICommand OpenAudioSettingsCommand { get; }
    public ICommand CycleOutputRoutingModeCommand { get; }
    public ICommand SelectCategoryFilterCommand { get; }
    public ICommand AddCategoryCommand { get; }
    public ICommand DeleteCategoryCommand { get; }
    public ICommand OpenLibraryFolderCommand { get; }
    public ICommand PreviousPageCommand { get; }
    public ICommand NextPageCommand { get; }
    public ICommand GoToPageCommand { get; }

    private void Navigate(string? section)
    {
        if (!string.IsNullOrWhiteSpace(section))
        {
            ActiveSection = section;
        }
    }

    private async Task ImportSoundsAsync()
    {
        IReadOnlyList<string> selectedFiles = _fileDialogService.PickAudioFiles(multiselect: true);
        if (selectedFiles.Count == 0)
        {
            return;
        }

        IsImporting = true;
        try
        {
            SoundImportResult result = await _libraryService.ImportFilesAsync(selectedFiles);

            SoundTileViewModel? lastAddedTile = null;
            foreach (SoundItem added in result.AddedSounds)
            {
                SoundTileViewModel tile = CreateTileViewModel(added);
                Sounds.Add(tile);
                _audioService.SetSoundVolume(added.Id, added.Volume);
                lastAddedTile = tile;
            }

            if (lastAddedTile is not null)
            {
                SelectedSound = lastAddedTile;
            }

            FilteredSounds.Refresh();
            UpdateCounts();
            RefreshShortcutViews();

            if (result.AddedSounds.Count == 1 && lastAddedTile is not null &&
                (lastAddedTile.Model.DurationSeconds ?? 0) > 0.5)
            {
                AudioTrimDialogResult trimResult = _trimDialogService.ShowTrimDialog(lastAddedTile.Model, isNewImport: true);
                if (trimResult.Confirmed &&
                    _libraryService.UpdateSoundTrimRange(
                        lastAddedTile.Id,
                        trimResult.TrimStartSeconds,
                        trimResult.TrimEndSeconds,
                        trimResult.TotalDurationSeconds))
                {
                    lastAddedTile.SyncTrimRange(
                        lastAddedTile.Model.TrimStartSeconds,
                        lastAddedTile.Model.TrimEndSeconds,
                        lastAddedTile.Model.DurationSeconds);
                }
            }

            BuildImportBanner(result);
        }
        finally
        {
            IsImporting = false;
        }
    }

    private void BuildImportBanner(SoundImportResult result)
    {
        var parts = new List<string>();
        if (result.AddedSounds.Count > 0)
        {
            parts.Add($"{result.AddedSounds.Count} sound ditambahkan");
        }

        if (result.DuplicatePaths.Count > 0)
        {
            parts.Add($"{result.DuplicatePaths.Count} duplikat dilewati");
        }

        if (result.FailedFiles.Count > 0)
        {
            SoundImportFailure firstFail = result.FailedFiles[0];
            string firstFile = Path.GetFileName(firstFail.FilePath);
            parts.Add($"{result.FailedFiles.Count} gagal ({firstFile}: {firstFail.Reason})");
        }

        if (parts.Count == 0)
        {
            return;
        }

        BannerSeverity severity = result.FailedFiles.Count > 0
            ? (result.AddedSounds.Count > 0 ? BannerSeverity.Warning : BannerSeverity.Error)
            : (result.DuplicatePaths.Count > 0 && result.AddedSounds.Count == 0 ? BannerSeverity.Warning : BannerSeverity.Info);

        ShowBanner(string.Join(" • ", parts), severity);
    }

    private async Task PlayTileAsync(SoundTileViewModel tile)
    {
        tile.RefreshFileStatus();
        if (tile.IsFileMissing)
        {
            ShowBanner(
                $"File '{tile.FileName}' tidak ditemukan. Gunakan Relink untuk menunjuk lokasi file yang baru.",
                BannerSeverity.Warning);
            return;
        }

        PlaybackResult result = await _audioService.PlayAsync(tile.Model);
        if (!result.Succeeded)
        {
            tile.RefreshFileStatus();
            ShowBanner(result.ErrorMessage ?? "Gagal memutar audio.", BannerSeverity.Error);
        }
    }

    private void StopTile(SoundTileViewModel tile)
    {
        _audioService.Stop(tile.Id);
    }

    private void StopAll()
    {
        _audioService.StopAll();
    }

    private void ToggleMute()
    {
        IsMuted = !IsMuted;
    }

    private void OnTileVolumeChanged(SoundTileViewModel tile, float volume)
    {
        _audioService.SetSoundVolume(tile.Id, volume);
        _libraryService.UpdateSoundVolume(tile.Id, volume, saveImmediately: false);
        ScheduleDebouncedSave();
    }

    private void RemoveTile(SoundTileViewModel tile)
    {
        _audioService.Stop(tile.Id);
        _shortcutService.RemoveBindingsForSound(tile.Id);
        if (_libraryService.RemoveSound(tile.Id))
        {
            int removedIndex = Sounds.IndexOf(tile);
            Sounds.Remove(tile);
            if (ReferenceEquals(SelectedSound, tile))
            {
                SelectedSound = Sounds.Count == 0
                    ? null
                    : Sounds[Math.Clamp(removedIndex, 0, Sounds.Count - 1)];
            }

            FilteredSounds.Refresh();
            UpdateCounts();
            RefreshShortcutViews();
            ShowBanner($"'{tile.Name}' dihapus dari Sunboard (file asli tidak dihapus).", BannerSeverity.Info);
        }
    }

    private void RelinkTile(SoundTileViewModel tile)
    {
        string? newPath = _fileDialogService.PickSingleAudioFile($"Relink audio file for '{tile.Name}'");
        if (string.IsNullOrWhiteSpace(newPath))
        {
            return;
        }

        string oldPath = tile.FilePath;
        SoundUpdateResult result = _libraryService.RelinkSound(tile.Id, newPath);
        if (!result.Succeeded)
        {
            ShowBanner(result.ErrorMessage ?? "Gagal melakukan relink file.", BannerSeverity.Error);
            return;
        }

        _audioService.InvalidateCacheForPath(oldPath);
        tile.FilePath = result.UpdatedSound!.FilePath;
        tile.SyncTrimRange(
            result.UpdatedSound.TrimStartSeconds,
            result.UpdatedSound.TrimEndSeconds,
            result.UpdatedSound.DurationSeconds);
        OnPropertyChanged(nameof(AudioCacheSummaryText));
        ShowBanner($"'{tile.Name}' berhasil di-relink ke '{tile.FileName}'.", BannerSeverity.Info);
    }

    private void RevealInExplorer(SoundTileViewModel tile)
    {
        tile.RefreshFileStatus();
        try
        {
            if (File.Exists(tile.FilePath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{tile.FilePath}\"",
                    UseShellExecute = true
                });
            }
            else
            {
                string? folder = Path.GetDirectoryName(tile.FilePath);
                if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = folder,
                        UseShellExecute = true
                    });
                }
                else
                {
                    ShowBanner("File dan folder asalnya tidak ditemukan di disk.", BannerSeverity.Warning);
                }
            }
        }
        catch (Exception ex)
        {
            _logging.Warning($"Failed to reveal file '{tile.FilePath}': {ex.Message}");
            ShowBanner("Tidak dapat membuka Windows Explorer untuk file ini.", BannerSeverity.Warning);
        }
    }

    private void RefreshLibraryStatus()
    {
        int missingCount = 0;
        foreach (SoundTileViewModel tile in Sounds)
        {
            tile.RefreshFileStatus();
            if (tile.IsFileMissing)
            {
                missingCount++;
            }
        }

        ShowBanner(
            missingCount == 0
                ? "Semua file audio di library tersedia."
                : $"{missingCount} file audio tidak ditemukan di lokasi sebelumnya.",
            missingCount == 0 ? BannerSeverity.Info : BannerSeverity.Warning);
    }

    private void OpenSettingsFolder()
    {
        try
        {
            Directory.CreateDirectory(_settingsService.AppDataDirectory);
            Process.Start(new ProcessStartInfo
            {
                FileName = _settingsService.AppDataDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _logging.Warning($"Failed to open settings folder: {ex.Message}");
            ShowBanner($"Tidak dapat membuka folder data: {ex.Message}", BannerSeverity.Warning);
        }
    }

    private void OnPlaybackStateChanged(object? sender, PlaybackStateChangedEventArgs e)
    {
        Dispatcher? dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            ApplyPlaybackState(e);
            return;
        }

        dispatcher.BeginInvoke(() => ApplyPlaybackState(e));
    }

    private void ApplyPlaybackState(PlaybackStateChangedEventArgs e)
    {
        ActivePlaybackCount = e.ActivePlaybackCount;
        OnPropertyChanged(nameof(AudioCacheSummaryText));

        SoundTileViewModel? tile = Sounds.FirstOrDefault(s => s.Id == e.SoundId);
        if (tile is not null)
        {
            tile.IsPlaying = e.IsPlaying;
        }
    }

    private void OnAudioErrorOccurred(object? sender, string message)
    {
        Dispatcher? dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            ShowBanner(message, BannerSeverity.Warning);
            return;
        }

        dispatcher.BeginInvoke(() => ShowBanner(message, BannerSeverity.Warning));
    }

    private void ClearAudioCache()
    {
        _audioService.ClearCache();
        OnPropertyChanged(nameof(AudioCacheSummaryText));
        ShowBanner("Cache audio decoded telah dibersihkan.", BannerSeverity.Info);
    }

    private void OnAudioDevicesChanged(object? sender, EventArgs e)
    {
        Dispatcher? dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            RefreshAudioDevices(showFeedbackBanner: false);
            return;
        }

        dispatcher.BeginInvoke(() => RefreshAudioDevices(showFeedbackBanner: false));
    }

    private void OnAudioOutputStatusChanged(object? sender, AudioOutputStatus status)
    {
        Dispatcher? dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            _latestOutputStatus = status;
            NotifyOutputPropertiesChanged();
            return;
        }

        dispatcher.BeginInvoke(() =>
        {
            _latestOutputStatus = status;
            NotifyOutputPropertiesChanged();
        });
    }

    private void RefreshAudioDevices(bool showFeedbackBanner)
    {
        _isRefreshingDevices = true;
        try
        {
            IReadOnlyList<AudioDeviceInfo> activeDevices = _audioDeviceService.GetActiveOutputDevices();

            PrimaryOutputDevices.Clear();
            PrimaryOutputDevices.Add(new AudioDeviceInfo(null, "Default Windows Output", IsDefault: true, IsAvailable: true));
            foreach (AudioDeviceInfo dev in activeDevices)
            {
                PrimaryOutputDevices.Add(dev);
            }

            if (_selectedPrimaryKey != AudioDeviceInfo.DefaultSentinelId &&
                !PrimaryOutputDevices.Any(d => string.Equals(d.SelectionKey, _selectedPrimaryKey, StringComparison.OrdinalIgnoreCase)))
            {
                PrimaryOutputDevices.Add(new AudioDeviceInfo(
                    _selectedPrimaryKey,
                    _savedPrimaryDeviceName ?? "Disconnected Device",
                    IsDefault: false,
                    IsAvailable: false));
            }
            else
            {
                AudioDeviceInfo? match = PrimaryOutputDevices.FirstOrDefault(d =>
                    d.Id is not null && string.Equals(d.SelectionKey, _selectedPrimaryKey, StringComparison.OrdinalIgnoreCase));
                if (match is not null)
                {
                    _savedPrimaryDeviceName = match.Name;
                }
            }

            SecondaryOutputDevices.Clear();
            SecondaryOutputDevices.Add(new AudioDeviceInfo(null, "None (Not Selected)", IsDefault: false, IsAvailable: true));
            foreach (AudioDeviceInfo dev in activeDevices)
            {
                SecondaryOutputDevices.Add(dev);
            }

            if (_selectedSecondaryKey != AudioDeviceInfo.NoneSentinelId &&
                !SecondaryOutputDevices.Any(d => string.Equals(d.SelectionKey, _selectedSecondaryKey, StringComparison.OrdinalIgnoreCase)))
            {
                SecondaryOutputDevices.Add(new AudioDeviceInfo(
                    _selectedSecondaryKey,
                    _savedSecondaryDeviceName ?? "Disconnected Device",
                    IsDefault: false,
                    IsAvailable: false));
            }
            else
            {
                AudioDeviceInfo? match = SecondaryOutputDevices.FirstOrDefault(d =>
                    d.Id is not null && string.Equals(d.SelectionKey, _selectedSecondaryKey, StringComparison.OrdinalIgnoreCase));
                if (match is not null)
                {
                    _savedSecondaryDeviceName = match.Name;
                }
            }

            OnPropertyChanged(nameof(SelectedPrimarySelectionKey));
            OnPropertyChanged(nameof(SelectedSecondarySelectionKey));
            NotifyOutputPropertiesChanged();

            if (showFeedbackBanner)
            {
                ShowBanner($"Ditemukan {activeDevices.Count} perangkat output audio aktif.", BannerSeverity.Info);
            }
        }
        finally
        {
            _isRefreshingDevices = false;
        }
    }

    private void ApplyOutputRoutingToService(bool persist)
    {
        string? primaryId = _selectedPrimaryKey == AudioDeviceInfo.DefaultSentinelId ? null : _selectedPrimaryKey;
        string? secondaryId = _selectedSecondaryKey == AudioDeviceInfo.NoneSentinelId ? null : _selectedSecondaryKey;

        _audioService.ConfigureOutputRouting(OutputRoutingMode, primaryId, secondaryId);
        _latestOutputStatus = _audioService.OutputStatus;

        if (persist)
        {
            _libraryService.UpdateOutputRouting(
                OutputRoutingMode,
                primaryId,
                _savedPrimaryDeviceName,
                secondaryId,
                _savedSecondaryDeviceName);
        }

        NotifyOutputPropertiesChanged();
    }

    private void CycleOutputRoutingMode()
    {
        OutputRoutingMode = OutputRoutingMode switch
        {
            OutputRoutingMode.MainOnly => OutputRoutingMode.Both,
            OutputRoutingMode.Both => OutputRoutingMode.SecondaryOnly,
            _ => OutputRoutingMode.MainOnly
        };
    }

    private void NotifyOutputPropertiesChanged()
    {
        OnPropertyChanged(nameof(OutputRoutingMode));
        OnPropertyChanged(nameof(IsMainOutputActive));
        OnPropertyChanged(nameof(IsSecondaryOutputActive));
        OnPropertyChanged(nameof(IsBothRoutingActive));
        OnPropertyChanged(nameof(RoutingModeShortTooltip));
        OnPropertyChanged(nameof(HasOutputWarning));
        OnPropertyChanged(nameof(OutputHealthSummaryText));
        OnPropertyChanged(nameof(OutputModeText));
    }

    private static bool IsSelectedDeviceUnavailable(IEnumerable<AudioDeviceInfo> list, string selectionKey)
    {
        AudioDeviceInfo? item = list.FirstOrDefault(d =>
            string.Equals(d.SelectionKey, selectionKey, StringComparison.OrdinalIgnoreCase));
        return item is not null && !item.IsAvailable;
    }

    private static string GetSelectedLabel(IEnumerable<AudioDeviceInfo> list, string selectionKey, string fallback)
    {
        AudioDeviceInfo? item = list.FirstOrDefault(d =>
            string.Equals(d.SelectionKey, selectionKey, StringComparison.OrdinalIgnoreCase));
        return item?.DisplayName ?? fallback;
    }

    private static string ShortenDeviceLabel(string label, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(label) || label.Length <= maxLen)
        {
            return label;
        }

        return label[..(maxLen - 1)] + "…";
    }

    private bool FilterSound(object obj)
    {
        if (obj is not SoundTileViewModel tile)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(SearchQuery))
        {
            return MatchesCategoryFilter(tile);
        }

        string query = SearchQuery.Trim();
        bool matchesText = tile.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                           tile.FileName.Contains(query, StringComparison.OrdinalIgnoreCase);
        return matchesText && MatchesCategoryFilter(tile);
    }

    private bool MatchesCategoryFilter(SoundTileViewModel tile)
    {
        if (string.IsNullOrWhiteSpace(_activeCategoryFilterId))
        {
            return true;
        }

        return string.Equals(tile.CategoryId, _activeCategoryFilterId, StringComparison.Ordinal);
    }

    private void UpdateCounts()
    {
        List<SoundTileViewModel> filteredList = FilteredSounds.Cast<SoundTileViewModel>().ToList();
        _filteredCount = filteredList.Count;
        TotalPages = Math.Max(1, (int)Math.Ceiling(_filteredCount / (double)DeckPageSize));
        if (_currentPage > TotalPages)
        {
            _currentPage = TotalPages;
            OnPropertyChanged(nameof(CurrentPage));
        }

        RebuildDeckPage(filteredList);

        OnPropertyChanged(nameof(TotalSoundsCount));
        OnPropertyChanged(nameof(HasSounds));
        OnPropertyChanged(nameof(HasFilteredSounds));
        OnPropertyChanged(nameof(SoundsCountText));
        OnPropertyChanged(nameof(PageSummaryText));
        ((RelayCommand)PreviousPageCommand).RaiseCanExecuteChanged();
        ((RelayCommand)NextPageCommand).RaiseCanExecuteChanged();
    }

    private void RebuildDeckPage(List<SoundTileViewModel>? precomputedFiltered = null)
    {
        List<SoundTileViewModel> filtered = precomputedFiltered ?? FilteredSounds.Cast<SoundTileViewModel>().ToList();

        CurrentPageSlots.Clear();
        int startIndex = (CurrentPage - 1) * DeckPageSize;
        for (int i = 0; i < DeckPageSize; i++)
        {
            int itemIndex = startIndex + i;
            SoundTileViewModel? sound = itemIndex < filtered.Count ? filtered[itemIndex] : null;
            CurrentPageSlots.Add(new DeckSlotViewModel(i + 1, sound, ImportSoundsCommand));
        }

        PageDots.Clear();
        for (int page = 1; page <= TotalPages; page++)
        {
            PageDots.Add(new PageDotViewModel(page, page == CurrentPage, GoToPageCommand));
        }
    }

    private SoundTileViewModel CreateTileViewModel(SoundItem item) =>
        new(
            item,
            PlayTileAsync,
            StopTile,
            OnTileVolumeChanged,
            RemoveTile,
            RelinkTile,
            RevealInExplorer,
            AssignTileShortcut,
            ClearTileShortcut,
            SelectTile,
            OnTileRenamed,
            OnTileAppearanceChanged,
            OnTileCategoryChanged,
            CopyTileToLibrary,
            EditTileTrimRange,
            ResetTileTrimRange);

    private void SelectTile(SoundTileViewModel tile)
    {
        SelectedSound = tile;
    }

    private void OnTileRenamed(SoundTileViewModel tile, string newName)
    {
        if (_libraryService.RenameSound(tile.Id, newName))
        {
            RefreshShortcutViews();
        }
    }

    private void OnTileAppearanceChanged(SoundTileViewModel tile, string color, string icon)
    {
        _libraryService.UpdateSoundAppearance(tile.Id, color, icon);
    }

    private void OnTileCategoryChanged(SoundTileViewModel tile, string? categoryId)
    {
        if (_libraryService.UpdateSoundCategory(tile.Id, categoryId))
        {
            FilteredSounds.Refresh();
            UpdateCounts();
        }
    }

    private void CopyTileToLibrary(SoundTileViewModel tile)
    {
        SoundUpdateResult result = _libraryService.CopySoundToLibrary(tile.Id);
        if (!result.Succeeded)
        {
            ShowBanner(result.ErrorMessage ?? "Gagal menyalin file ke folder library.", BannerSeverity.Error);
            return;
        }

        tile.FilePath = result.UpdatedSound!.FilePath;
        ShowBanner($"'{tile.Name}' disalin ke folder Library Sunboard (file sumber tetap utuh).", BannerSeverity.Info);
    }

    private void EditTileTrimRange(SoundTileViewModel tile)
    {
        tile.RefreshFileStatus();
        if (tile.IsFileMissing)
        {
            ShowBanner($"File '{tile.FileName}' tidak ditemukan.", BannerSeverity.Warning);
            return;
        }

        AudioTrimDialogResult outcome = _trimDialogService.ShowTrimDialog(tile.Model, isNewImport: false);
        if (!outcome.Confirmed)
        {
            return;
        }

        if (_libraryService.UpdateSoundTrimRange(
                tile.Id,
                outcome.TrimStartSeconds,
                outcome.TrimEndSeconds,
                outcome.TotalDurationSeconds))
        {
            tile.SyncTrimRange(
                tile.Model.TrimStartSeconds,
                tile.Model.TrimEndSeconds,
                tile.Model.DurationSeconds);

            ShowBanner(
                tile.HasTrimRange
                    ? $"Rentang '{tile.Name}' disimpan: {tile.TrimRangeSummaryText}."
                    : $"Rentang '{tile.Name}' dikembalikan ke Full Audio.",
                BannerSeverity.Info);
        }
    }

    private void ResetTileTrimRange(SoundTileViewModel tile)
    {
        if (_libraryService.UpdateSoundTrimRange(tile.Id, null, null))
        {
            tile.SyncTrimRange(null, null);
            ShowBanner($"Rentang '{tile.Name}' direset ke Full Audio.", BannerSeverity.Info);
        }
    }

    private void SelectCategoryFilter(string? categoryId)
    {
        _activeCategoryFilterId = string.IsNullOrWhiteSpace(categoryId) ? null : categoryId;
        _currentPage = 1;
        OnPropertyChanged(nameof(CurrentPage));

        foreach (CategoryFilterItem item in CategoryFilters)
        {
            item.IsSelected = string.Equals(item.CategoryId, _activeCategoryFilterId, StringComparison.Ordinal);
        }

        FilteredSounds.Refresh();
        UpdateCounts();
    }

    private void AddCategory()
    {
        SoundCategory? created = _libraryService.AddCategory(NewCategoryName);
        if (created is null)
        {
            ShowBanner("Nama kategori kosong atau sudah ada.", BannerSeverity.Warning);
            return;
        }

        NewCategoryName = string.Empty;
        RefreshCategoryLists();
        ShowBanner($"Kategori '{created.Name}' ditambahkan.", BannerSeverity.Info);
    }

    private void DeleteCategory(string? categoryId)
    {
        if (string.IsNullOrWhiteSpace(categoryId))
        {
            return;
        }

        if (!_libraryService.RemoveCategory(categoryId))
        {
            return;
        }

        foreach (SoundTileViewModel tile in Sounds)
        {
            if (string.Equals(tile.CategoryId, categoryId, StringComparison.Ordinal))
            {
                tile.SyncCategorySilently(null);
            }
        }

        if (string.Equals(_activeCategoryFilterId, categoryId, StringComparison.Ordinal))
        {
            _activeCategoryFilterId = null;
        }

        RefreshCategoryLists();
        FilteredSounds.Refresh();
        UpdateCounts();
        ShowBanner("Kategori dihapus (sound tetap tersimpan sebagai Uncategorized).", BannerSeverity.Info);
    }

    private void RefreshCategoryLists()
    {
        IReadOnlyList<SoundCategory> categories = _libraryService.Categories;

        CategoryFilters.Clear();
        CategoryFilters.Add(new CategoryFilterItem(
            null,
            "All",
            _activeCategoryFilterId is null,
            SelectCategoryFilterCommand));

        foreach (SoundCategory cat in categories)
        {
            CategoryFilters.Add(new CategoryFilterItem(
                cat.Id,
                cat.Name,
                string.Equals(_activeCategoryFilterId, cat.Id, StringComparison.Ordinal),
                SelectCategoryFilterCommand));
        }

        EditableCategories.Clear();
        EditableCategories.Add(new CategoryOption(SoundTileViewModel.UncategorizedKey, "Uncategorized"));
        foreach (SoundCategory cat in categories)
        {
            EditableCategories.Add(new CategoryOption(cat.Id, cat.Name));
        }

        ManagedCategories.Clear();
        foreach (SoundCategory cat in categories)
        {
            ManagedCategories.Add(cat);
        }
    }

    private void OpenLibraryFolder()
    {
        try
        {
            Directory.CreateDirectory(_libraryService.EffectiveLibraryDirectory);
            Process.Start(new ProcessStartInfo
            {
                FileName = _libraryService.EffectiveLibraryDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _logging.Warning($"Failed to open library folder: {ex.Message}");
            ShowBanner($"Tidak dapat membuka folder library: {ex.Message}", BannerSeverity.Warning);
        }
    }

    private void SyncTrayState()
    {
        Dispatcher? dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            _trayService.UpdateState(IsMuted, GlobalShortcutsEnabled, IsShortcutsPaused, ActivePlaybackCount);
            return;
        }

        dispatcher.BeginInvoke(() =>
            _trayService.UpdateState(IsMuted, GlobalShortcutsEnabled, IsShortcutsPaused, ActivePlaybackCount));
    }

    private void OnTrayStopAllRequested(object? sender, EventArgs e)
    {
        Dispatcher? dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            StopAll();
            return;
        }

        dispatcher.BeginInvoke(StopAll);
    }

    private void OnTrayToggleMuteRequested(object? sender, EventArgs e)
    {
        Dispatcher? dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            ToggleMute();
            return;
        }

        dispatcher.BeginInvoke(ToggleMute);
    }

    private void OnTrayToggleShortcutsRequested(object? sender, EventArgs e)
    {
        Dispatcher? dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            if (GlobalShortcutsEnabled)
            {
                TogglePauseShortcuts();
            }
            return;
        }

        dispatcher.BeginInvoke(() =>
        {
            if (GlobalShortcutsEnabled)
            {
                TogglePauseShortcuts();
            }
        });
    }

    private void TogglePauseShortcuts()
    {
        IsShortcutsPaused = !IsShortcutsPaused;
    }

    private void ResetDefaultShortcuts()
    {
        _shortcutService.ResetToDefaultNumpadMappings();
        ShowBanner("Mapping numpad default berhasil dikembalikan.", BannerSeverity.Info);
    }

    private void AssignTileShortcut(SoundTileViewModel tile)
    {
        ShortcutBinding? existingCustom = _shortcutService.Bindings.FirstOrDefault(b =>
            b.Action == ShortcutAction.PlaySound &&
            string.Equals(b.TargetSoundId, tile.Id, StringComparison.Ordinal));

        ShortcutCaptureOutcome outcome = _captureDialogService.ShowCaptureDialog(
            $"Shortcut untuk: {tile.Name}",
            existingCustom?.DisplayText ?? tile.ShortcutText,
            existingCustom?.Id,
            allowClear: existingCustom is not null);

        if (!outcome.Confirmed)
        {
            return;
        }

        if (outcome.Cleared)
        {
            ClearTileShortcut(tile);
            return;
        }

        if (string.IsNullOrWhiteSpace(outcome.Key))
        {
            return;
        }

        ShortcutOperationResult result = _shortcutService.AssignSoundShortcut(tile.Id, outcome.Key, outcome.Modifiers);
        if (!result.Succeeded)
        {
            ShowBanner(result.ErrorMessage ?? "Gagal menetapkan shortcut.", BannerSeverity.Error);
            return;
        }

        ShowBanner($"Shortcut '{result.Binding!.DisplayText}' ditetapkan untuk '{tile.Name}'.", BannerSeverity.Info);
    }

    private void ClearTileShortcut(SoundTileViewModel tile)
    {
        if (_shortcutService.ClearSoundShortcut(tile.Id))
        {
            ShowBanner($"Shortcut khusus untuk '{tile.Name}' dihapus.", BannerSeverity.Info);
        }
    }

    private void EditGlobalBinding(ShortcutBindingViewModel bindingVm)
    {
        ShortcutCaptureOutcome outcome = _captureDialogService.ShowCaptureDialog(
            $"Shortcut untuk: {bindingVm.ActionLabel}",
            bindingVm.DisplayText,
            bindingVm.Id,
            allowClear: false);

        if (!outcome.Confirmed || string.IsNullOrWhiteSpace(outcome.Key))
        {
            return;
        }

        ShortcutOperationResult result = _shortcutService.UpdateBindingShortcut(bindingVm.Id, outcome.Key, outcome.Modifiers);
        if (!result.Succeeded)
        {
            ShowBanner(result.ErrorMessage ?? "Gagal memperbarui shortcut.", BannerSeverity.Error);
            return;
        }

        ShowBanner($"Shortcut '{bindingVm.ActionLabel}' diubah menjadi '{result.Binding!.DisplayText}'.", BannerSeverity.Info);
    }

    private void ToggleGlobalBindingEnabled(ShortcutBindingViewModel bindingVm, bool isEnabled)
    {
        ShortcutOperationResult result = _shortcutService.SetBindingEnabled(bindingVm.Id, isEnabled);
        if (!result.Succeeded)
        {
            bindingVm.SyncEnabledSilently(!isEnabled);
            ShowBanner(result.ErrorMessage ?? "Gagal mengubah status shortcut.", BannerSeverity.Warning);
        }
    }

    private void OnShortcutBindingsChanged(object? sender, EventArgs e)
    {
        Dispatcher? dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            RefreshShortcutViews();
            return;
        }

        dispatcher.BeginInvoke(RefreshShortcutViews);
    }

    private void RefreshShortcutViews()
    {
        for (int i = 0; i < Sounds.Count; i++)
        {
            SoundTileViewModel tile = Sounds[i];
            EffectiveShortcutInfo info = _shortcutService.GetEffectiveShortcutForSound(tile.Id, i);
            tile.UpdateShortcutDisplay(info.DisplayText, info.IsCustom);
        }

        GlobalShortcutBindings.Clear();
        foreach (ShortcutBinding binding in _shortcutService.Bindings.Where(b => b.Action != ShortcutAction.PlaySound))
        {
            string actionLabel = binding.Action switch
            {
                ShortcutAction.PlaySlot => $"Sound Slot {binding.SlotIndex}",
                ShortcutAction.StopAll => "Stop All",
                ShortcutAction.ToggleMute => "Mute / Unmute",
                ShortcutAction.VolumeUp => "Master Volume Up",
                ShortcutAction.VolumeDown => "Master Volume Down",
                ShortcutAction.RandomSound => "Random Sound",
                _ => binding.Action.ToString()
            };

            string targetDesc = binding.Action == ShortcutAction.PlaySlot
                ? _shortcutService.GetTargetLabel(binding)
                : "Global Control";

            GlobalShortcutBindings.Add(new ShortcutBindingViewModel(
                binding,
                actionLabel,
                targetDesc,
                ToggleGlobalBindingEnabled,
                EditGlobalBinding));
        }

        OnPropertyChanged(nameof(ShortcutStatusText));
    }

    private void OnShortcutTriggered(object? sender, ShortcutTriggeredEventArgs e)
    {
        Dispatcher? dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            ExecuteShortcutAction(e.Binding);
            return;
        }

        dispatcher.BeginInvoke(() => ExecuteShortcutAction(e.Binding));
    }

    private void ExecuteShortcutAction(ShortcutBinding binding)
    {
        switch (binding.Action)
        {
            case ShortcutAction.PlaySound:
                SoundTileViewModel? targetTile = Sounds.FirstOrDefault(s =>
                    string.Equals(s.Id, binding.TargetSoundId, StringComparison.Ordinal));
                if (targetTile is not null)
                {
                    _ = PlayTileAsync(targetTile);
                }
                break;

            case ShortcutAction.PlaySlot:
                if (binding.SlotIndex is >= 1 && binding.SlotIndex <= Sounds.Count)
                {
                    _ = PlayTileAsync(Sounds[binding.SlotIndex.Value - 1]);
                }
                break;

            case ShortcutAction.StopAll:
                StopAll();
                break;

            case ShortcutAction.ToggleMute:
                ToggleMute();
                break;

            case ShortcutAction.VolumeUp:
                MasterVolume = Math.Clamp(MasterVolume + 0.05f, 0f, 1f);
                break;

            case ShortcutAction.VolumeDown:
                MasterVolume = Math.Clamp(MasterVolume - 0.05f, 0f, 1f);
                break;

            case ShortcutAction.RandomSound:
                List<SoundTileViewModel> playable = Sounds.Where(s =>
                {
                    s.RefreshFileStatus();
                    return !s.IsFileMissing;
                }).ToList();

                if (playable.Count > 0)
                {
                    int idx = Random.Shared.Next(playable.Count);
                    _ = PlayTileAsync(playable[idx]);
                }
                break;
        }
    }

    private void ScheduleDebouncedSave()
    {
        _hasPendingSave = true;
        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Start();
    }

    private void OnSaveDebounceTick(object? sender, EventArgs e)
    {
        _saveDebounceTimer.Stop();
        FlushPendingSave();
    }

    private void FlushPendingSave()
    {
        if (!_hasPendingSave)
        {
            return;
        }

        _hasPendingSave = false;
        try
        {
            _libraryService.SaveNow();
        }
        catch (Exception ex)
        {
            _logging.Error("Failed to save settings.", ex);
            ShowBanner("Gagal menyimpan perubahan pengaturan ke disk.", BannerSeverity.Error);
        }
    }

    private void ShowBanner(string message, BannerSeverity severity)
    {
        StatusBannerMessage = message;
        StatusBannerSeverity = severity;
        IsStatusBannerVisible = true;
    }

    private void DismissBanner()
    {
        IsStatusBannerVisible = false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Tick -= OnSaveDebounceTick;
        _audioService.PlaybackStateChanged -= OnPlaybackStateChanged;
        _audioService.AudioErrorOccurred -= OnAudioErrorOccurred;
        _audioService.OutputStatusChanged -= OnAudioOutputStatusChanged;
        _audioDeviceService.DevicesChanged -= OnAudioDevicesChanged;
        _hookService.ShortcutTriggered -= OnShortcutTriggered;
        _shortcutService.BindingsChanged -= OnShortcutBindingsChanged;
        _trayService.StopAllRequested -= OnTrayStopAllRequested;
        _trayService.ToggleMuteRequested -= OnTrayToggleMuteRequested;
        _trayService.ToggleShortcutsRequested -= OnTrayToggleShortcutsRequested;
        FlushPendingSave();
    }
}
