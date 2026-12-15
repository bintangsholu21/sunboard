using System.Text.Json.Serialization;

namespace Sunboard.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum OutputRoutingMode
{
    MainOnly = 0,
    SecondaryOnly = 1,
    Both = 2
}

/// <summary>
/// Represents an audio playback endpoint (or sentinel selection such as Default / None / Unavailable).
/// </summary>
public sealed record AudioDeviceInfo(
    string? Id,
    string Name,
    bool IsDefault,
    bool IsAvailable,
    bool IsVirtualHint = false)
{
    public const string DefaultSentinelId = "__DEFAULT__";
    public const string NoneSentinelId = "__NONE__";

    public string SelectionKey => Id ?? (IsDefault ? DefaultSentinelId : NoneSentinelId);

    public string DisplayName
    {
        get
        {
            if (!IsAvailable)
            {
                return $"[Unavailable] {Name}";
            }

            if (Id is null)
            {
                return Name;
            }

            return IsDefault ? $"{Name} (Windows Default)" : Name;
        }
    }

    public override string ToString() => DisplayName;
}
