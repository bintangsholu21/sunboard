namespace Sunboard.Models;

/// <summary>
/// Represents a persisted sound entry in the user's Sunboard library.
/// </summary>
public sealed class SoundItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public string? Shortcut { get; set; }
    public string? CategoryId { get; set; }
    public string TileColor { get; set; } = "#F59E0B";
    public string Icon { get; set; } = "📢";
    public double? DurationSeconds { get; set; }
    public double? TrimStartSeconds { get; set; }
    public double? TrimEndSeconds { get; set; }
    public float Volume { get; set; } = 1.0f;
    public bool IsEnabled { get; set; } = true;
    public DateTimeOffset DateAdded { get; set; } = DateTimeOffset.UtcNow;
}
