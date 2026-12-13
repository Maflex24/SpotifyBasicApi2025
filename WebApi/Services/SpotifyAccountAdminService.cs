using Microsoft.EntityFrameworkCore;
using SpotifyBasicApi2025.Entities;
using SpotifyBasicApi2025.Entities.Context;
using SpotifyBasicApi2025.Models;

namespace SpotifyBasicApi2025.Services;

public sealed class SpotifyAccountAdminService(DatabaseContext context, TimeProvider timeProvider)
{
    public async Task<List<SpotifyAccountAdminModel>> GetAccountsAsync(string? currentSpotifyId, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var firstDay = today.AddDays(-29);
        var accounts = await Accounts(currentSpotifyId)
            .Select(user => new
            {
                user.Id,
                user.DisplayName,
                user.LastSpotifyLoginAtUtc,
                user.LastArtistsSyncAtUtc,
                user.LastAlbumsSyncAtUtc,
                user.LastTracksSyncAtUtc,
                user.LastPlaylistsSyncAtUtc,
                LastUsedAtUtc = context.SpotifyActivityDays.Where(day => day.UserId == user.Id)
                    .OrderByDescending(day => day.DayUtc).Select(day => (DateTime?)day.LastUsedAtUtc).FirstOrDefault(),
                ActiveDays = context.SpotifyActivityDays.Count(day => day.UserId == user.Id && day.DayUtc >= firstDay && day.DayUtc <= today),
                Artists = user.ArtistAssignments.Count,
                Albums = user.AlbumAssignments.Count,
                Tracks = user.TrackAssignments.Count,
                Playlists = user.Playlists.Count,
                Tags = context.LibTags.Count(tag => tag.TagGroup.UserId == user.Id),
                Assignments = context.LibTagAssigns.Count(assignment => assignment.UserId == user.Id && assignment.Tag.TagGroup.UserId == user.Id)
            })
            .OrderByDescending(account => account.LastUsedAtUtc)
            .ThenByDescending(account => account.LastSpotifyLoginAtUtc)
            .ThenBy(account => account.DisplayName)
            .ThenBy(account => account.Id)
            .ToListAsync(ct);

        return accounts.Select(account => new SpotifyAccountAdminModel(
            account.Id, account.DisplayName, account.Id == currentSpotifyId,
            AsUtc(account.LastSpotifyLoginAtUtc), AsUtc(account.LastUsedAtUtc),
            account.LastUsedAtUtc.HasValue ? account.ActiveDays : null,
            new(account.Artists, AsUtc(account.LastArtistsSyncAtUtc)),
            new(account.Albums, AsUtc(account.LastAlbumsSyncAtUtc)),
            new(account.Tracks, AsUtc(account.LastTracksSyncAtUtc)),
            new(account.Playlists, AsUtc(account.LastPlaylistsSyncAtUtc)),
            account.Tags, account.Assignments)).ToList();
    }

    public async Task<List<SpotifyAccountTagCount>?> GetTagsAsync(string spotifyId, string? currentSpotifyId, CancellationToken ct)
    {
        if (!await Accounts(currentSpotifyId).AnyAsync(user => user.Id == spotifyId, ct))
            return null;

        return await context.LibTags.AsNoTracking()
            .Where(tag => tag.TagGroup.UserId == spotifyId)
            .OrderBy(tag => tag.Name).ThenBy(tag => tag.Id)
            .Select(tag => new SpotifyAccountTagCount(tag.Name,
                context.LibTagAssigns.Count(assignment => assignment.TagId == tag.Id && assignment.UserId == spotifyId)))
            .ToListAsync(ct);
    }

    private IQueryable<SpUser> Accounts(string? currentSpotifyId)
    {
        // These historical tables have no foreign key to SpUsers and can have a different collation.
        var spotifyIdCollation = context.Database.IsMySql() ? "utf8mb4_bin" : "BINARY";
        return context.SpUsers.AsNoTracking().Where(user =>
            user.Id == currentSpotifyId || user.ProfileConfirmed ||
            (user.Email != null && user.Email != "") || (user.Product != null && user.Product != "") ||
            user.ArtistAssignments.Any() || user.AlbumAssignments.Any() || user.TrackAssignments.Any() ||
            user.SavedAlbums.Any() || user.SavedTracks.Any() ||
            context.LibTagGroups.Any(group => group.UserId == user.Id) ||
            context.LibTagAssigns.Any(assignment => assignment.UserId == user.Id) ||
            context.LibTagAssignmentHistories.Any(history => history.UserId == EF.Functions.Collate(user.Id, spotifyIdCollation)) ||
            context.LibPlaylistFolders.Any(folder => folder.UserId == user.Id) ||
            context.LibPlaylistFolderAssigns.Any(assignment => assignment.UserId == user.Id) ||
            context.LibSavedFilters.Any(filter => filter.UserId == EF.Functions.Collate(user.Id, spotifyIdCollation)) ||
            context.LibItemNotes.Any(note => note.UserId == user.Id) ||
            context.AiUsageMetrics.Any(metric => metric.UserId == EF.Functions.Collate(user.Id, spotifyIdCollation)) ||
            context.SpotifyActivityDays.Any(day => day.UserId == user.Id));
    }

    private static DateTimeOffset? AsUtc(DateTime? date) =>
        date.HasValue ? new DateTimeOffset(DateTime.SpecifyKind(date.Value, DateTimeKind.Utc)) : null;
}
