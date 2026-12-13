namespace SpotifyBasicApi2025.Entities;

public sealed class SpotifyActivityDay
{
    public string UserId { get; set; } = string.Empty;
    public DateOnly DayUtc { get; set; }
    public DateTime LastUsedAtUtc { get; set; }
}
