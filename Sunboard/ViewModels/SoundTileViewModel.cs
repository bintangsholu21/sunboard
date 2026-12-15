using System.IO;
using System.Windows.Input;
using Sunboard.Commands;
using Sunboard.Models;

namespace Sunboard.ViewModels;

/// <summary>
/// ViewModel representing a single Stream Deck sound pad, library row, and inspector target.
/// </summary>
public sealed class SoundTileViewModel : ViewModelBase
{
    public const string UncategorizedKey = "__NONE__";

    private readonly Func<SoundTileViewModel, Task> _playAction;
    private readonly Action<SoundTileViewModel> _stopAction;
    private readonly Action<SoundTileViewModel, float> _volumeChangedAction;
    private readonly Action<SoundTileViewModel> _removeAction;
    private readonly Action<SoundTileViewModel> _relinkAction;
    private readonly Action<SoundTileViewModel> _revealAction;
    private readonly Action<SoundTileViewModel> _assignShortcutAction;
    private readonly Action<SoundTileViewModel> _clearShortcutAction;
    private readonly Action<SoundTileViewModel> _selectAction;
    private readonly Action<SoundTileViewModel, string> _renameAction;
    private readonly Action<SoundTileViewModel, string, string> _appearanceChangedAction;
    private readonly Action<SoundTileViewModel, string?> _categoryChangedAction;
    private readonly Action<SoundTileViewModel> _copyToLibraryAction;
    private readonly Action<SoundTileViewModel>? _editTrimAction;
    private readonly Action<SoundTileViewModel>? _resetTrimAction;

    private string _name;
    private string _filePath;
    private string _tileColor;
    private string _icon;
    private string? _categoryId;
    private float _volume;
    private bool _isPlaying;
    private bool _isSelected;
    private bool _isFileMissing;
    private bool _isVolumePopupOpen;
    private string? _shortcutText;
    private bool _hasCustomShortcut;

    public SoundTileViewModel(
        SoundItem model,
        Func<SoundTileViewModel, Task> playAction,
        Action<SoundTileViewModel> stopAction,
        Action<SoundTileViewModel, float> volumeChangedAction,
        Action<SoundTileViewModel> removeAction,
        Action<SoundTileViewModel> relinkAction,
        Action<SoundTileViewModel> revealAction,
        Action<SoundTileViewModel> assignShortcutAction,
        Action<SoundTileViewModel> clearShortcutAction,
        Action<SoundTileViewModel> selectAction,
        Action<SoundTileViewModel, string> renameAction,
        Action<SoundTileViewModel, string, string> appearanceChangedAction,
        Action<SoundTileViewModel, string?> categoryChangedAction,
        Action<SoundTileViewModel> copyToLibraryAction,
        Action<SoundTileViewModel>? editTrimAction = null,
        Action<SoundTileViewModel>? resetTrimAction = null)
    {
        Model = model ?? throw new ArgumentNullException(nameof(model));
        _playAction = playAction ?? throw new ArgumentNullException(nameof(playAction));
        _stopAction = stopAction ?? throw new ArgumentNullException(nameof(stopAction));
        _volumeChangedAction = volumeChangedAction ?? throw new ArgumentNullException(nameof(volumeChangedAction));
        _removeAction = removeAction ?? throw new ArgumentNullException(nameof(removeAction));
        _relinkAction = relinkAction ?? throw new ArgumentNullException(nameof(relinkAction));
        _revealAction = revealAction ?? throw new ArgumentNullException(nameof(revealAction));
        _assignShortcutAction = assignShortcutAction ?? throw new ArgumentNullException(nameof(assignShortcutAction));
        _clearShortcutAction = clearShortcutAction ?? throw new ArgumentNullException(nameof(clearShortcutAction));
        _selectAction = selectAction ?? throw new ArgumentNullException(nameof(selectAction));
        _renameAction = renameAction ?? throw new ArgumentNullException(nameof(renameAction));
        _appearanceChangedAction = appearanceChangedAction ?? throw new ArgumentNullException(nameof(appearanceChangedAction));
        _categoryChangedAction = categoryChangedAction ?? throw new ArgumentNullException(nameof(categoryChangedAction));
        _copyToLibraryAction = copyToLibraryAction ?? throw new ArgumentNullException(nameof(copyToLibraryAction));
        _editTrimAction = editTrimAction;
        _resetTrimAction = resetTrimAction;

        _name = model.Name;
        _filePath = model.FilePath;
        _tileColor = string.IsNullOrWhiteSpace(model.TileColor) ? "#F59E0B" : model.TileColor;
        _icon = string.IsNullOrWhiteSpace(model.Icon) ? "📢" : model.Icon;
        _categoryId = string.IsNullOrWhiteSpace(model.CategoryId) ? null : model.CategoryId;
        _volume = Math.Clamp(model.Volume, 0f, 1f);
        _isFileMissing = !File.Exists(model.FilePath);

        PlayCommand = new AsyncRelayCommand(() =>
        {
            _selectAction(this);
            return _playAction(this);
        }, allowConcurrentExecution: true);

        StopCommand = new RelayCommand(() => _stopAction(this), () => IsPlaying);
        ToggleVolumePopupCommand = new RelayCommand(() => IsVolumePopupOpen = !IsVolumePopupOpen);
        RemoveCommand = new RelayCommand(() => _removeAction(this));
        RelinkCommand = new RelayCommand(() => _relinkAction(this));
        RevealInExplorerCommand = new RelayCommand(() => _revealAction(this));
        AssignShortcutCommand = new RelayCommand(() => _assignShortcutAction(this));
        ClearShortcutCommand = new RelayCommand(() => _clearShortcutAction(this), () => HasCustomShortcut);
        SelectCommand = new RelayCommand(() => _selectAction(this));
        CopyToLibraryCommand = new RelayCommand(() => _copyToLibraryAction(this));
        EditTrimRangeCommand = new RelayCommand(() => _editTrimAction?.Invoke(this), () => !IsFileMissing && _editTrimAction is not null);
        ResetTrimRangeCommand = new RelayCommand(() => _resetTrimAction?.Invoke(this), () => HasTrimRange && _resetTrimAction is not null);

        SetColorCommand = new RelayCommand<string>(color =>
        {
            if (!string.IsNullOrWhiteSpace(color))
            {
                TileColor = color;
            }
        });

        SetIconCommand = new RelayCommand<string>(icon =>
        {
            if (!string.IsNullOrWhiteSpace(icon))
            {
                Icon = icon;
            }
        });
    }

    public SoundItem Model { get; }
    public string Id => Model.Id;
    public DateTimeOffset DateAdded => Model.DateAdded;

    public string Name
    {
        get => _name;
        set
        {
            string trimmed = value?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(trimmed) || string.Equals(_name, trimmed, StringComparison.Ordinal))
            {
                OnPropertyChanged();
                return;
            }

            _name = trimmed;
            Model.Name = trimmed;
            OnPropertyChanged();
            _renameAction(this, trimmed);
        }
    }

    public string FilePath
    {
        get => _filePath;
        set
        {
            if (SetProperty(ref _filePath, value))
            {
                Model.FilePath = value;
                OnPropertyChanged(nameof(FileName));
                OnPropertyChanged(nameof(FormatBadge));
                OnPropertyChanged(nameof(DurationOrFormatText));
                RefreshFileStatus();
            }
        }
    }

    public string FileName => Path.GetFileName(FilePath);

    public string FormatBadge
    {
        get
        {
            string ext = Path.GetExtension(FilePath);
            return string.IsNullOrWhiteSpace(ext) ? "AUDIO" : ext.TrimStart('.').ToUpperInvariant();
        }
    }

    public double? TrimStartSeconds => Model.TrimStartSeconds;
    public double? TrimEndSeconds => Model.TrimEndSeconds;
    public bool HasTrimRange => Model.TrimStartSeconds is > 0 || Model.TrimEndSeconds is > 0;

    public string TrimRangeSummaryText
    {
        get
        {
            if (!HasTrimRange)
            {
                return Model.DurationSeconds is > 0
                    ? $"Full ({FormatDuration(Model.DurationSeconds.Value)})"
                    : "Full Audio";
            }

            double start = Math.Max(0.0, Model.TrimStartSeconds ?? 0.0);
            double end = Model.TrimEndSeconds ?? Model.DurationSeconds ?? start;
            double clip = Math.Max(0.1, end - start);
            return $"{start:F1}s – {end:F1}s ({clip:F1}s)";
        }
    }

    public string DurationOrFormatText
    {
        get
        {
            if (IsFileMissing)
            {
                return "Missing";
            }

            if (HasTrimRange)
            {
                double start = Math.Max(0.0, Model.TrimStartSeconds ?? 0.0);
                double end = Model.TrimEndSeconds ?? Model.DurationSeconds ?? start;
                double clip = Math.Max(0.1, end - start);
                return $"✂ {FormatDuration(clip)}";
            }

            if (Model.DurationSeconds is > 0)
            {
                return FormatDuration(Model.DurationSeconds.Value);
            }

            return FormatBadge;
        }
    }

    private static string FormatDuration(double seconds)
    {
        var ts = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return ts.TotalHours >= 1
            ? ts.ToString(@"hh\:mm\:ss")
            : ts.ToString(@"mm\:ss");
    }

    public string TileColor
    {
        get => _tileColor;
        set
        {
            if (SetProperty(ref _tileColor, value))
            {
                Model.TileColor = value;
                _appearanceChangedAction(this, _tileColor, _icon);
            }
        }
    }

    public string Icon
    {
        get => _icon;
        set
        {
            if (SetProperty(ref _icon, value))
            {
                Model.Icon = value;
                _appearanceChangedAction(this, _tileColor, _icon);
            }
        }
    }

    public float Volume
    {
        get => _volume;
        set
        {
            float clamped = Math.Clamp(value, 0f, 1f);
            if (Math.Abs(_volume - clamped) < 0.001f)
            {
                return;
            }

            _volume = clamped;
            Model.Volume = clamped;
            OnPropertyChanged();
            OnPropertyChanged(nameof(VolumePercentText));
            _volumeChangedAction(this, clamped);
        }
    }

    public string VolumePercentText => $"{Math.Round(Volume * 100)}%";

    public bool IsPlaying
    {
        get => _isPlaying;
        set
        {
            if (SetProperty(ref _isPlaying, value))
            {
                ((RelayCommand)StopCommand).RaiseCanExecuteChanged();
                OnPropertyChanged(nameof(StatusLabel));
            }
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public bool IsFileMissing
    {
        get => _isFileMissing;
        private set
        {
            if (SetProperty(ref _isFileMissing, value))
            {
                OnPropertyChanged(nameof(StatusLabel));
                OnPropertyChanged(nameof(LibraryStatusText));
                OnPropertyChanged(nameof(DurationOrFormatText));
                ((RelayCommand)EditTrimRangeCommand).RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsVolumePopupOpen
    {
        get => _isVolumePopupOpen;
        set => SetProperty(ref _isVolumePopupOpen, value);
    }

    public string? CategoryId
    {
        get => _categoryId;
        private set
        {
            if (SetProperty(ref _categoryId, value))
            {
                Model.CategoryId = value;
                OnPropertyChanged(nameof(CategorySelectionKey));
            }
        }
    }

    public string CategorySelectionKey
    {
        get => string.IsNullOrWhiteSpace(_categoryId) ? UncategorizedKey : _categoryId!;
        set
        {
            string? targetId = string.IsNullOrWhiteSpace(value) || value == UncategorizedKey ? null : value;
            if (string.Equals(_categoryId, targetId, StringComparison.Ordinal))
            {
                return;
            }

            CategoryId = targetId;
            _categoryChangedAction(this, targetId);
        }
    }

    public void SyncCategorySilently(string? categoryId)
    {
        CategoryId = string.IsNullOrWhiteSpace(categoryId) ? null : categoryId;
    }

    public string? ShortcutText
    {
        get => _shortcutText;
        private set
        {
            if (SetProperty(ref _shortcutText, value))
            {
                OnPropertyChanged(nameof(HasShortcut));
                OnPropertyChanged(nameof(InspectorShortcutText));
            }
        }
    }

    public bool HasShortcut => !string.IsNullOrWhiteSpace(ShortcutText);
    public string InspectorShortcutText => HasShortcut ? ShortcutText! : "No shortcut";

    public bool HasCustomShortcut
    {
        get => _hasCustomShortcut;
        private set
        {
            if (SetProperty(ref _hasCustomShortcut, value))
            {
                ((RelayCommand)ClearShortcutCommand).RaiseCanExecuteChanged();
            }
        }
    }

    public string StatusLabel => IsFileMissing ? "Missing file" : IsPlaying ? "Playing" : FormatBadge;
    public string LibraryStatusText => IsFileMissing ? "Missing" : "Ready";

    public ICommand PlayCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand ToggleVolumePopupCommand { get; }
    public ICommand RemoveCommand { get; }
    public ICommand RelinkCommand { get; }
    public ICommand RevealInExplorerCommand { get; }
    public ICommand AssignShortcutCommand { get; }
    public ICommand ClearShortcutCommand { get; }
    public ICommand SelectCommand { get; }
    public ICommand CopyToLibraryCommand { get; }
    public ICommand EditTrimRangeCommand { get; }
    public ICommand ResetTrimRangeCommand { get; }
    public ICommand SetColorCommand { get; }
    public ICommand SetIconCommand { get; }

    public void RefreshFileStatus()
    {
        IsFileMissing = string.IsNullOrWhiteSpace(FilePath) || !File.Exists(FilePath);
    }

    public void SyncTrimRange(double? trimStartSeconds, double? trimEndSeconds, double? totalDurationSeconds = null)
    {
        if (totalDurationSeconds is > 0)
        {
            Model.DurationSeconds = totalDurationSeconds.Value;
        }

        Model.TrimStartSeconds = trimStartSeconds;
        Model.TrimEndSeconds = trimEndSeconds;
        OnPropertyChanged(nameof(TrimStartSeconds));
        OnPropertyChanged(nameof(TrimEndSeconds));
        OnPropertyChanged(nameof(HasTrimRange));
        OnPropertyChanged(nameof(TrimRangeSummaryText));
        OnPropertyChanged(nameof(DurationOrFormatText));
        ((RelayCommand)ResetTrimRangeCommand).RaiseCanExecuteChanged();
    }

    public void UpdateShortcutDisplay(string? displayText, bool isCustom)
    {
        ShortcutText = displayText;
        HasCustomShortcut = isCustom;
    }
}
