namespace Sunboard.Services;

public sealed record AudioValidationResult(bool IsValid, string? ErrorMessage, TimeSpan? Duration);

/// <summary>
/// Validates audio files by verifying extension and actual decoder compatibility.
/// </summary>
public interface IAudioFormatValidator
{
    IReadOnlyCollection<string> SupportedExtensions { get; }
    AudioValidationResult ValidateAudioFile(string filePath);
}
