using System.Windows;
using Sunboard.Models;
using Sunboard.Views;

namespace Sunboard.Services;

/// <summary>
/// WPF modal launcher for <see cref="AudioTrimWindow"/>.
/// </summary>
public sealed class AudioTrimDialogService : IAudioTrimDialogService
{
    private readonly IAudioService _audioService;

    public AudioTrimDialogService(IAudioService audioService)
    {
        _audioService = audioService ?? throw new ArgumentNullException(nameof(audioService));
    }

    public AudioTrimDialogResult ShowTrimDialog(SoundItem sound, bool isNewImport = false)
    {
        ArgumentNullException.ThrowIfNull(sound);

        var dialog = new AudioTrimWindow(_audioService, sound, isNewImport)
        {
            Owner = Application.Current?.MainWindow
        };

        bool? accepted = dialog.ShowDialog();
        return accepted == true
            ? new AudioTrimDialogResult(true, dialog.SelectedStartSeconds, dialog.SelectedEndSeconds, dialog.TotalDurationSeconds)
            : new AudioTrimDialogResult(false, sound.TrimStartSeconds, sound.TrimEndSeconds, dialog.TotalDurationSeconds);
    }
}
