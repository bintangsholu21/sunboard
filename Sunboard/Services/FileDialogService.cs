using Microsoft.Win32;

namespace Sunboard.Services;

/// <summary>
/// WPF OpenFileDialog implementation for selecting audio files.
/// </summary>
public sealed class FileDialogService : IFileDialogService
{
    private const string AudioFilter =
        "Audio Files (*.wav;*.mp3;*.ogg)|*.wav;*.mp3;*.ogg|" +
        "WAV Files (*.wav)|*.wav|" +
        "MP3 Files (*.mp3)|*.mp3|" +
        "OGG Vorbis Files (*.ogg)|*.ogg|" +
        "All Files (*.*)|*.*";

    public IReadOnlyList<string> PickAudioFiles(bool multiselect = true)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import Audio Files to Sunboard",
            Filter = AudioFilter,
            Multiselect = multiselect,
            CheckFileExists = true
        };

        return dialog.ShowDialog() == true ? dialog.FileNames : [];
    }

    public string? PickSingleAudioFile(string title)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = AudioFilter,
            Multiselect = false,
            CheckFileExists = true
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
