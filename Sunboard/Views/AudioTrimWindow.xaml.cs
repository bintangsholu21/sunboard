using System.Collections.ObjectModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Sunboard.Models;
using Sunboard.Services;
using Sunboard.ViewModels;

namespace Sunboard.Views;

/// <summary>
/// Interactive modal dialog for configuring non-destructive start/end playback seconds with live waveform preview.
/// </summary>
public partial class AudioTrimWindow : Window
{
    private const string PreviewSoundId = "__trim_preview__";
    private const double MinClipSeconds = 0.1;
    private const int WaveformBarCount = 72;
    private const int DwmwaUseImmersiveDarkMode = 20;

    private readonly IAudioService _audioService;
    private readonly SoundItem _sourceSound;
    private readonly bool _isNewImport;
    private readonly ObservableCollection<WaveformBarItem> _bars = [];

    private double _totalDurationSeconds;
    private double _startSeconds;
    private double _endSeconds;
    private bool _isUpdatingUi;
    private bool _isPreviewPlaying;

    public AudioTrimWindow(IAudioService audioService, SoundItem sound, bool isNewImport)
    {
        _audioService = audioService ?? throw new ArgumentNullException(nameof(audioService));
        _sourceSound = sound ?? throw new ArgumentNullException(nameof(sound));
        _isNewImport = isNewImport;

        InitializeComponent();

        SoundTitleText.Text = sound.Name;
        CancelOrFullButton.Content = isNewImport ? "Use Full Audio" : "Cancel";
        WaveformItemsControl.ItemsSource = _bars;

        for (int i = 0; i < WaveformBarCount; i++)
        {
            _bars.Add(new WaveformBarItem(i, 20, true));
        }

        _totalDurationSeconds = Math.Max(0.2, sound.DurationSeconds ?? 1.0);
        _startSeconds = Math.Clamp(sound.TrimStartSeconds ?? 0.0, 0.0, Math.Max(0.0, _totalDurationSeconds - MinClipSeconds));
        _endSeconds = sound.TrimEndSeconds is > 0
            ? Math.Clamp(sound.TrimEndSeconds.Value, _startSeconds + MinClipSeconds, _totalDurationSeconds)
            : _totalDurationSeconds;

        ApplyBoundsToUi();

        Loaded += OnLoaded;
        Closed += OnClosed;
    }

    public double? SelectedStartSeconds { get; private set; }
    public double? SelectedEndSeconds { get; private set; }
    public double TotalDurationSeconds => _totalDurationSeconds;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        try
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                int enabled = 1;
                DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int));
            }
        }
        catch
        {
            // Safe fallback on older Windows builds.
        }
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _audioService.PlaybackStateChanged += OnPlaybackStateChanged;

        AudioWaveformPreview? preview = await _audioService.ExtractWaveformAsync(_sourceSound.FilePath, WaveformBarCount);
        if (preview is null)
        {
            WaveformHintText.Text = "Waveform tidak dapat dimuat; slider dan input detik tetap berfungsi penuh.";
            return;
        }

        bool preserveFullEnd = _sourceSound.TrimEndSeconds is null &&
                               Math.Abs(_endSeconds - _totalDurationSeconds) < 0.05;

        if (preview.Duration.TotalSeconds > 0.1)
        {
            _totalDurationSeconds = Math.Round(preview.Duration.TotalSeconds, 3);
        }

        _startSeconds = Math.Clamp(_sourceSound.TrimStartSeconds ?? 0.0, 0.0, Math.Max(0.0, _totalDurationSeconds - MinClipSeconds));
        _endSeconds = preserveFullEnd || _sourceSound.TrimEndSeconds is null
            ? _totalDurationSeconds
            : Math.Clamp(_sourceSound.TrimEndSeconds.Value, _startSeconds + MinClipSeconds, _totalDurationSeconds);

        for (int i = 0; i < Math.Min(_bars.Count, preview.Peaks.Count); i++)
        {
            _bars[i].HeightPx = Math.Max(6, preview.Peaks[i] * 82.0);
        }

        WaveformHintText.Text = "Klik kiri pada grafik untuk set Detik Mulai • Klik kanan untuk set Detik Selesai.";
        ApplyBoundsToUi();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _audioService.PlaybackStateChanged -= OnPlaybackStateChanged;
        _audioService.Stop(PreviewSoundId);
    }

    private void OnPlaybackStateChanged(object? sender, PlaybackStateChangedEventArgs e)
    {
        if (!string.Equals(e.SoundId, PreviewSoundId, StringComparison.Ordinal))
        {
            return;
        }

        Dispatcher.BeginInvoke(() =>
        {
            _isPreviewPlaying = e.IsPlaying;
            PreviewButton.Content = _isPreviewPlaying ? "■ Stop Preview" : "▶ Preview Clip";
        });
    }

    private void OnStartSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isUpdatingUi)
        {
            return;
        }

        SetRange(e.NewValue, _endSeconds, preferMovingEnd: true);
    }

    private void OnEndSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isUpdatingUi)
        {
            return;
        }

        SetRange(_startSeconds, e.NewValue, preferMovingEnd: false);
    }

    private void OnWaveformBarLeftClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: WaveformBarItem bar })
        {
            double ratio = bar.Index / (double)Math.Max(1, _bars.Count - 1);
            SetRange(ratio * _totalDurationSeconds, _endSeconds, preferMovingEnd: true);
            e.Handled = true;
        }
    }

    private void OnWaveformBarRightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: WaveformBarItem bar })
        {
            double ratio = (bar.Index + 1) / (double)Math.Max(1, _bars.Count);
            SetRange(_startSeconds, ratio * _totalDurationSeconds, preferMovingEnd: false);
            e.Handled = true;
        }
    }

    private void OnPreset3sClick(object sender, RoutedEventArgs e) => ApplyLimitPreset(3.0);
    private void OnPreset5sClick(object sender, RoutedEventArgs e) => ApplyLimitPreset(5.0);
    private void OnPreset10sClick(object sender, RoutedEventArgs e) => ApplyLimitPreset(10.0);

    private void OnPresetFullClick(object sender, RoutedEventArgs e)
    {
        SetRange(0.0, _totalDurationSeconds, preferMovingEnd: false);
    }

    private void ApplyLimitPreset(double maxSeconds)
    {
        double targetEnd = Math.Min(_totalDurationSeconds, _startSeconds + maxSeconds);
        SetRange(_startSeconds, targetEnd, preferMovingEnd: false);
    }

    private void OnNudgeStartDownClick(object sender, RoutedEventArgs e) =>
        SetRange(_startSeconds - 0.5, _endSeconds, preferMovingEnd: true);

    private void OnNudgeStartUpClick(object sender, RoutedEventArgs e) =>
        SetRange(_startSeconds + 0.5, _endSeconds, preferMovingEnd: true);

    private void OnNudgeEndDownClick(object sender, RoutedEventArgs e) =>
        SetRange(_startSeconds, _endSeconds - 0.5, preferMovingEnd: false);

    private void OnNudgeEndUpClick(object sender, RoutedEventArgs e) =>
        SetRange(_startSeconds, _endSeconds + 0.5, preferMovingEnd: false);

    private void OnStartTextBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitStartText();
            e.Handled = true;
        }
    }

    private void OnStartTextBoxLostFocus(object sender, RoutedEventArgs e) => CommitStartText();

    private void OnEndTextBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitEndText();
            e.Handled = true;
        }
    }

    private void OnEndTextBoxLostFocus(object sender, RoutedEventArgs e) => CommitEndText();

    private void CommitStartText()
    {
        if (TryParseSeconds(StartSecondsTextBox.Text, out double val))
        {
            SetRange(val, _endSeconds, preferMovingEnd: true);
        }
        else
        {
            ApplyBoundsToUi();
        }
    }

    private void CommitEndText()
    {
        if (TryParseSeconds(EndSecondsTextBox.Text, out double val))
        {
            SetRange(_startSeconds, val, preferMovingEnd: false);
        }
        else
        {
            ApplyBoundsToUi();
        }
    }

    private static bool TryParseSeconds(string? text, out double seconds)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            seconds = 0;
            return false;
        }

        string cleaned = text.Trim().Replace(',', '.');
        return double.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out seconds) && seconds >= 0;
    }

    private void SetRange(double rawStart, double rawEnd, bool preferMovingEnd)
    {
        double minClip = Math.Min(MinClipSeconds, _totalDurationSeconds);
        double start = Math.Clamp(rawStart, 0.0, Math.Max(0.0, _totalDurationSeconds - minClip));
        double end = Math.Clamp(rawEnd, minClip, _totalDurationSeconds);

        if (end < start + minClip)
        {
            if (preferMovingEnd)
            {
                end = Math.Min(_totalDurationSeconds, start + minClip);
                if (end < start + minClip)
                {
                    start = Math.Max(0.0, end - minClip);
                }
            }
            else
            {
                start = Math.Max(0.0, end - minClip);
            }
        }

        _startSeconds = Math.Round(start, 2);
        _endSeconds = Math.Round(end, 2);
        StatusText.Text = string.Empty;
        ApplyBoundsToUi();
    }

    private void ApplyBoundsToUi()
    {
        _isUpdatingUi = true;
        try
        {
            StartSlider.Maximum = _totalDurationSeconds;
            EndSlider.Maximum = _totalDurationSeconds;
            StartSlider.Value = _startSeconds;
            EndSlider.Value = _endSeconds;

            StartSecondsTextBox.Text = _startSeconds.ToString("F2", CultureInfo.InvariantCulture);
            EndSecondsTextBox.Text = _endSeconds.ToString("F2", CultureInfo.InvariantCulture);
            StartFormattedText.Text = FormatTime(_startSeconds);
            EndFormattedText.Text = FormatTime(_endSeconds);

            double clipSeconds = Math.Max(0.0, _endSeconds - _startSeconds);
            TotalDurationBadgeText.Text = $"Total: {FormatTime(_totalDurationSeconds)}";
            ClipDurationBadgeText.Text = $"Clip: {FormatTime(clipSeconds)}";

            for (int i = 0; i < _bars.Count; i++)
            {
                double barMidSeconds = ((i + 0.5) / _bars.Count) * _totalDurationSeconds;
                _bars[i].IsInRange = barMidSeconds >= _startSeconds - 0.01 && barMidSeconds <= _endSeconds + 0.01;
            }
        }
        finally
        {
            _isUpdatingUi = false;
        }
    }

    private async void OnPreviewClick(object sender, RoutedEventArgs e)
    {
        if (_isPreviewPlaying)
        {
            _audioService.Stop(PreviewSoundId);
            return;
        }

        bool isFull = _startSeconds <= 0.005 && _endSeconds >= _totalDurationSeconds - 0.02;
        var previewSound = new SoundItem
        {
            Id = PreviewSoundId,
            Name = _sourceSound.Name,
            FilePath = _sourceSound.FilePath,
            Volume = _sourceSound.Volume,
            TrimStartSeconds = isFull ? null : _startSeconds,
            TrimEndSeconds = isFull ? null : _endSeconds
        };

        PlaybackResult result = await _audioService.PlayAsync(previewSound);
        if (!result.Succeeded)
        {
            StatusText.Text = result.ErrorMessage ?? "Gagal memutar preview clip.";
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        _audioService.Stop(PreviewSoundId);
        DialogResult = false;
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        _audioService.Stop(PreviewSoundId);

        bool isFull = _startSeconds <= 0.005 && _endSeconds >= _totalDurationSeconds - 0.02;
        SelectedStartSeconds = isFull ? null : _startSeconds;
        SelectedEndSeconds = isFull ? null : _endSeconds;
        DialogResult = true;
    }

    private static string FormatTime(double seconds)
    {
        var ts = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return ts.TotalHours >= 1
            ? ts.ToString(@"hh\:mm\:ss\.f")
            : ts.ToString(@"mm\:ss\.f");
    }

    private sealed class WaveformBarItem : ViewModelBase
    {
        private double _heightPx;
        private bool _isInRange;

        public WaveformBarItem(int index, double heightPx, bool isInRange)
        {
            Index = index;
            _heightPx = heightPx;
            _isInRange = isInRange;
        }

        public int Index { get; }

        public double HeightPx
        {
            get => _heightPx;
            set => SetProperty(ref _heightPx, value);
        }

        public bool IsInRange
        {
            get => _isInRange;
            set => SetProperty(ref _isInRange, value);
        }
    }
}
