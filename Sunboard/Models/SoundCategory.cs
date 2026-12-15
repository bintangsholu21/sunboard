namespace Sunboard.Models;

/// <summary>
/// Represents a user-defined sound category for organizing and filtering pads.
/// </summary>
public sealed class SoundCategory
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string Color { get; set; } = "#F59E0B";
}
