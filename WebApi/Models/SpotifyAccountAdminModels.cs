namespace SpotifyBasicApi2025.Models;

public sealed record SpotifyAccountAdminModel(
    string SpotifyId,
    string DisplayName,
    bool IsCurrentAccount,
    DateTimeOffset? LastSpotifyLoginAtUtc,
    DateTimeOffset? LastUsedAtUtc,
    int? ActiveDaysLast30,
    SpotifyAccountLibraryCount Artists,
    SpotifyAccountLibraryCount Albums,
    SpotifyAccountLibraryCount Tracks,
    SpotifyAccountLibraryCount Playlists,
    int TagCount,
    int TagAssignmentCount);

public sealed record SpotifyAccountLibraryCount(int Count, DateTimeOffset? LastSyncAtUtc);

public sealed record SpotifyAccountTagCount(string Name, int AssignmentCount);
