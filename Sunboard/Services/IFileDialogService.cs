namespace Sunboard.Services;

/// <summary>
/// Abstraction over native file selection dialogs for audio import and relinking.
/// </summary>
public interface IFileDialogService
{
    IReadOnlyList<string> PickAudioFiles(bool multiselect = true);
    string? PickSingleAudioFile(string title);
}
