using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MySqlConnector;
using NUnit.Framework;
using SpotifyBasicApi2025.Controllers;
using SpotifyBasicApi2025.Entities;
using SpotifyBasicApi2025.Entities.Context;
using SpotifyBasicApi2025.Models;
using SpotifyBasicApi2025.Services;

namespace SpotifyBasicApi2025.Tests;

public sealed class SpotifyAccountAdminTests
{
    private static readonly DateTimeOffset Today = new(2026, 12, 13, 14, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task AdminSeesOnlyAccountSummariesAndTagTotals()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateSqliteContext(connection);
        await db.Database.EnsureCreatedAsync();
        await SeedLibraryAsync(db);

        db.AppUsers.AddRange(
            new AppUser { Nick = "admin", IsAdmin = true, Sessions = { Session("admin") } },
            new AppUser { Nick = "guest", Sessions = { Session("guest") } });
        db.SpotifyActivityDays.AddRange(Activity("current", Today), Activity("current", Today.AddDays(-29)),
            Activity("current", Today.AddDays(-30)), Activity("legacy", Today.AddDays(-31)));
        await db.SaveChangesAsync();

        var http = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        var token = new TokenManagerService(http, new EphemeralDataProtectionProvider());
        var admin = new SpotifyAccountsAdminController(new AppUserAuthService(db, http), new UserService(db, null!, token),
            new SpotifyAccountAdminService(db, new TestClock(Today)));

        foreach (var cookie in new[] { "", "app_user_session=guest" })
        {
            http.HttpContext = new DefaultHttpContext();
            http.HttpContext.Request.Headers.Cookie = cookie;
            Assert.That((await admin.GetAccounts(default)).Result, Is.TypeOf<UnauthorizedObjectResult>());
            Assert.That((await admin.GetTags("current", default)).Result, Is.TypeOf<UnauthorizedObjectResult>());
        }

        http.HttpContext = new DefaultHttpContext();
        http.HttpContext.Request.Headers.Cookie = "app_user_session=admin";
        var result = (OkObjectResult)(await admin.GetAccounts(default)).Result!;
        var accounts = (List<SpotifyAccountAdminModel>)result.Value!;
        Assert.That(accounts.Select(account => account.SpotifyId), Is.EqualTo(new[] { "current", "legacy", "new" }));
        Assert.That(accounts.All(account => !account.IsCurrentAccount), Is.True);
        var current = accounts[0];
        Assert.That(current.LastUsedAtUtc, Is.EqualTo(Today));
        Assert.That(current.ActiveDaysLast30, Is.EqualTo(2));
        Assert.That(new[] { current.Artists.Count, current.Albums.Count, current.Tracks.Count, current.Playlists.Count },
            Is.EqualTo(new[] { 1, 1, 1, 1 }));
        Assert.That(current.Albums.LastSyncAtUtc, Is.EqualTo(Today.AddDays(-2)));
        Assert.That(current.TagCount, Is.EqualTo(2));
        Assert.That(current.TagAssignmentCount, Is.EqualTo(1));
        Assert.That(accounts[1].ActiveDaysLast30, Is.Zero);
        Assert.That(accounts[2].ActiveDaysLast30, Is.Null);

        token.SetToken(new SpotifyTokenResponse { AccessToken = "current", ExpiresIn = 3600 });
        token.TryCacheSpotifyUserId(token.GetUserSessionSnapshot()!.Value.Version, "current");
        var withSpotify = (List<SpotifyAccountAdminModel>)((OkObjectResult)(await admin.GetAccounts(default)).Result!).Value!;
        Assert.That(withSpotify.Where(account => account.IsCurrentAccount).Select(account => account.SpotifyId), Is.EqualTo(new[] { "current" }));

        var tags = (List<SpotifyAccountTagCount>)((OkObjectResult)(await admin.GetTags("current", default)).Result!).Value!;
        Assert.That(tags, Is.EqualTo(new[] { new SpotifyAccountTagCount("Ambient", 1), new SpotifyAccountTagCount("Jazz", 0) }));
        Assert.That(((OkObjectResult)(await admin.GetTags("legacy", default)).Result!).Value,
            Is.EqualTo(new[] { new SpotifyAccountTagCount("Rock", 0) }));
        Assert.That((await admin.GetTags("owner-only", default)).Result, Is.TypeOf<NotFoundResult>());
        Assert.That(JsonSerializer.Serialize(new { accounts, tags }),
            Does.Not.Contain("private-item").And.Not.Contain("private-email").And.Not.Contain("Strength"));

        token.SetToken(new SpotifyTokenResponse { AccessToken = "owner-only", ExpiresIn = 3600 });
        token.TryCacheSpotifyUserId(token.GetUserSessionSnapshot()!.Value.Version, "owner-only");
        var verifiedOwner = (List<SpotifyAccountAdminModel>)((OkObjectResult)(await admin.GetAccounts(default)).Result!).Value!;
        Assert.That(verifiedOwner.Where(account => account.IsCurrentAccount).Select(account => account.SpotifyId), Is.EqualTo(new[] { "owner-only" }));
        Assert.That(((OkObjectResult)(await admin.GetTags("owner-only", default)).Result!).Value, Is.Empty);
    }

    [Test]
    public async Task AdminPageRendersTheApiContractAndHandlesDeniedAccess()
    {
        var emptyLibrary = new SpotifyAccountLibraryCount(0, null);
        var accounts = new[] { new SpotifyAccountAdminModel("account-id", "Account name", true, Today, Today, 2,
            emptyLibrary, new SpotifyAccountLibraryCount(12, Today), emptyLibrary, emptyLibrary, 3, 5) };
        var allowAccess = true;
        using var handler = new SpotifyHandler(request =>
        {
            Assert.That(request.RequestUri!.AbsolutePath, Is.EqualTo("/api/admin/spotify-accounts"));
            return allowAccess
                ? Json(JsonSerializer.Serialize(accounts, new JsonSerializerOptions(JsonSerializerDefaults.Web)))
                : new HttpResponseMessage(HttpStatusCode.Unauthorized);
        });
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("https://app.test/") };
        await using var services = new ServiceCollection().AddLogging().AddSingleton(http)
            .AddSingleton<NavigationManager, AdminNavigation>().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        async Task<string> Render() => await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var component = await renderer.RenderComponentAsync<Frontend.Pages.AdminSpotifyAccounts>();
            return System.Net.WebUtility.HtmlDecode(component.ToHtmlString());
        });

        Assert.That(await Render(), Does.Contain("Konta systemowe").And.Contain("Account name").And.Contain("account-id")
            .And.Contain("To konto").And.Contain("3 tagów · 5 użyć").And.Contain("Brak danych"));
        allowAccess = false;
        Assert.That(await Render(), Does.Contain("tylko dla administratora").And.Not.Contain("account-id"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task OAuthExchangeRecordsTheNewIdentityAndRefreshPreservesLoginDate(bool delayProfile)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateSqliteContext(connection);
        await db.Database.EnsureCreatedAsync();
        var failProfile = delayProfile;
        using var handler = new SpotifyHandler(request =>
        {
            if (request.RequestUri!.Host == "accounts.spotify.com")
                return Json("""{"access_token":"new-access","refresh_token":"new-refresh","expires_in":3600}""");
            return failProfile
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("unavailable") }
                : Json($$"""{"id":"{{request.Headers.Authorization?.Parameter}}","display_name":"New account"}""");
        });
        using var authHttp = new HttpClient(handler, disposeHandler: false);

        var http = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        var token = new TokenManagerService(http, new EphemeralDataProtectionProvider());
        token.SetToken(new SpotifyTokenResponse { AccessToken = "previous-access", RefreshToken = "previous-refresh", ExpiresIn = 3600 });
        token.TryCacheSpotifyUserId(token.GetUserSessionSnapshot()!.Value.Version, "previous-account");
        var authService = new AuthService(new ConfigurationBuilder().Build(), authHttp, token);
        var api = new SpotifyApiService(new SpotifyRequestService(handler, token, authService), db);
        var userService = new UserService(db, api, token);
        var auth = new AuthController(authService, token, userService);

        Assert.That(await auth.ExchangeCode("code"), Is.TypeOf<OkObjectResult>());
        var sessionCookie = http.HttpContext!.Response.Headers.SetCookie.Single()!.Split(';')[0];
        http.HttpContext = new DefaultHttpContext();
        http.HttpContext.Request.Headers.Cookie = sessionCookie;
        if (delayProfile)
        {
            Assert.That(await db.SpUsers.CountAsync(), Is.Zero);
            Assert.That(token.GetUserSessionSnapshot()!.Value.PendingLoginAtUtc, Is.Not.Null);
            failProfile = false;
            Assert.That(await userService.GetCurrentUserIdAsync(), Is.EqualTo("new-access"));
        }
        var user = await db.SpUsers.AsNoTracking().SingleAsync();
        Assert.That(user.Id, Is.EqualTo("new-access"));
        Assert.That(user.ProfileConfirmed, Is.True);
        Assert.That(user.LastSpotifyLoginAtUtc, Is.Not.Null);
        Assert.That(token.GetUserSessionSnapshot()!.Value.PendingLoginAtUtc, Is.Null);

        Assert.That(await auth.RefreshCurrentToken(), Is.TypeOf<OkObjectResult>());
        Assert.That(await userService.GetCurrentUserIdAsync(), Is.EqualTo(user.Id));
        Assert.That((await db.SpUsers.AsNoTracking().SingleAsync()).LastSpotifyLoginAtUtc, Is.EqualTo(user.LastSpotifyLoginAtUtc));
        Assert.That(await db.SpotifyActivityDays.CountAsync(), Is.Zero);
    }

    [TestCase("artists")]
    [TestCase("albums")]
    [TestCase("tracks")]
    [TestCase("playlists")]
    public async Task SyncDatesRequireCompleteDataAndEmptyLibrariesStillSync(string category)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateSqliteContext(connection);
        await db.Database.EnsureCreatedAsync();
        await SeedLibraryAsync(db);

        var failSecondPage = true;
        var includeTrack = false;
        var secondPageRequests = 0;
        using var handler = new SpotifyHandler(request =>
        {
            var uri = request.RequestUri!;
            if (uri.AbsolutePath == "/v1/me") return Json("""{"id":"current"}""");
            if (uri.Query.Contains("offset=50") || uri.Query.Contains("after=next"))
            {
                secondPageRequests++;
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("unavailable") };
            }
            if (includeTrack)
                return Json("""{"items":[{"added_at":"2026-12-01T14:00:00Z","track":{"id":"new-track","name":"New Track"}}],"total":1}""");
            return Json(category == "artists"
                ? (failSecondPage ? """{"artists":{"items":[],"next":"page2","cursors":{"after":"next"}}}""" : """{"artists":{"items":[]}}""")
                : (failSecondPage ? """{"items":[],"next":"https://api.spotify.com/v1/me/tracks?offset=50","total":51}""" : """{"items":[],"total":0}"""));
        });
        var token = NewToken("current");
        var api = new SpotifyApiService(new SpotifyRequestService(handler, token, null!), db);
        Func<Task<object>> sync = category switch
        {
            "artists" => api.SyncUserArtists,
            "albums" => api.SyncUserSavedAlbums,
            "tracks" => api.SyncUserSavedTracks,
            _ => api.SyncUserPlaylists
        };
        var admin = new SpotifyAccountAdminService(db, new TestClock(Today));

        async Task<SpotifyAccountLibraryCount> Stats()
        {
            var account = (await admin.GetAccountsAsync("current", default)).Single(entry => entry.IsCurrentAccount);
            return category switch { "artists" => account.Artists, "albums" => account.Albums, "tracks" => account.Tracks, _ => account.Playlists };
        }

        var before = await Stats();
        Assert.That(before.Count, Is.EqualTo(1));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await sync());
        Assert.That(secondPageRequests, Is.EqualTo(1));
        Assert.That(await Stats(), Is.EqualTo(before));

        failSecondPage = false;
        await sync();
        var after = await Stats();
        Assert.That(after.Count, Is.Zero);
        Assert.That(after.LastSyncAtUtc, Is.Not.Null.And.Not.EqualTo(before.LastSyncAtUtc));
        Assert.That((await db.SpUsers.AsNoTracking().SingleAsync(user => user.Id == "current")).LastSpotifyLoginAtUtc, Is.Null);

        if (category == "tracks")
        {
            includeTrack = true;
            await sync();
            Assert.That((await Stats()).Count, Is.EqualTo(1));
            Assert.That(await db.LibTrackUserAssigns.AnyAsync(assign => assign.UserId == "current" && assign.TrackId == "new-track"), Is.True);
        }
    }

    [TestCase("pending")]
    [TestCase("partially-applied")]
    [TestCase("applied-without-history")]
    public async Task MySqlMigrationAndActivityUseOneRowPerAccountAndUtcDay(string migrationState)
    {
        var configured = Environment.GetEnvironmentVariable("SPOTIFY_TEST_MYSQL_CONNECTION");
        if (string.IsNullOrWhiteSpace(configured))
            Assert.Ignore("Set SPOTIFY_TEST_MYSQL_CONNECTION for a local test server; the test creates and removes its own database.");

        var connectionString = new MySqlConnectionStringBuilder(configured!) { Database = "", Pooling = false };
        await using var server = new MySqlConnection(connectionString.ConnectionString);
        await server.OpenAsync();
        var database = "codex_spact_" + Guid.NewGuid().ToString("N");
        await using (var create = new MySqlCommand($"CREATE DATABASE `{database}`", server))
            await create.ExecuteNonQueryAsync();
        try
        {
            connectionString.Database = database;
            await using var db = new DatabaseContext(new DbContextOptionsBuilder<DatabaseContext>()
                .UseMySql(connectionString.ConnectionString, new MySqlServerVersion(new Version(8, 0, 36)),
                    options => options.EnableRetryOnFailure()).Options);
            await db.GetService<IMigrator>().MigrateAsync("20260913000001_AddTagAssignmentHistoryImageUrl");
            await db.Database.ExecuteSqlRawAsync("INSERT INTO `SpUsers` (`Id`, `DisplayName`, `CreatedAt`, `UpdatedAt`, `Followers`) VALUES ('preexisting', 'Legacy', UTC_TIMESTAMP(), UTC_TIMESTAMP(), 0)");
            const string migrationId = "20261213123754_AddSpotifyAccountActivity";
            var originalSyncAt = Today.AddDays(-10).UtcDateTime;
            if (migrationState == "partially-applied")
            {
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE `SpUsers` ADD `LastAlbumsSyncAtUtc` datetime(6) NULL");
                await db.Database.ExecuteSqlRawAsync("ALTER DATABASE COLLATE utf8mb4_unicode_ci");
            }
            else if (migrationState == "applied-without-history")
            {
                await db.Database.MigrateAsync();
                db.SpotifyActivityDays.Add(Activity("preexisting", Today));
                await db.SaveChangesAsync();
                await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM `__EFMigrationsHistory` WHERE `MigrationId` = {migrationId}");
            }

            if (migrationState != "pending")
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE `SpUsers` SET `LastAlbumsSyncAtUtc` = {originalSyncAt} WHERE `Id` = 'preexisting'");

            db.Database.Migrate();
            Assert.That(await db.Database.GetAppliedMigrationsAsync(), Does.Contain(migrationId));
            var legacy = await db.SpUsers.AsNoTracking().SingleAsync(user => user.Id == "preexisting");
            Assert.That(legacy.ProfileConfirmed, Is.False);
            Assert.That(legacy.LastSpotifyLoginAtUtc, Is.Null);
            Assert.That(legacy.LastAlbumsSyncAtUtc, Is.EqualTo(migrationState == "pending" ? null : originalSyncAt));
            if (migrationState == "applied-without-history")
            {
                var existingDay = await db.SpotifyActivityDays.AsNoTracking().SingleAsync(day => day.UserId == "preexisting");
                Assert.That(existingDay.LastUsedAtUtc, Is.EqualTo(Today.UtcDateTime));
            }
            await SeedLibraryAsync(db);

            var activityAt = new DateTimeOffset(DateTime.UtcNow.Date.AddHours(14));
            var clock = new TestClock(activityAt);
            var token = NewToken("current", expiresIn: 3 * 24 * 3600);
            var activity = new SpotifyActivityController(new UserService(db, null!, token), token, null!, db, clock);
            foreach (var at in new[] { activityAt, activityAt.AddMinutes(-1), activityAt.AddMinutes(3), activityAt.AddDays(1) })
            {
                clock.Now = at;
                Assert.That(await activity.Record(default), Is.TypeOf<NoContentResult>());
            }

            var days = await db.SpotifyActivityDays.Where(day => day.UserId == "current").OrderBy(day => day.DayUtc).ToListAsync();
            Assert.That(days.Select(day => day.LastUsedAtUtc), Is.EqualTo(new[] { activityAt.AddMinutes(3).UtcDateTime, activityAt.AddDays(1).UtcDateTime }));
            var report = new SpotifyAccountAdminService(db, clock);
            var accounts = await report.GetAccountsAsync("current", default);
            Assert.That(accounts.Where(account => account.SpotifyId != "preexisting").Select(account => account.SpotifyId),
                Is.EqualTo(new[] { "current", "legacy", "new" }));
            Assert.That(accounts.Single(account => account.IsCurrentAccount).ActiveDaysLast30, Is.EqualTo(2));
            Assert.That((await report.GetTagsAsync("current", "current", default))!.Select(tag => tag.AssignmentCount), Is.EqualTo(new[] { 1, 0 }));

            if (migrationState == "partially-applied")
                await VerifyMixedCollationReportAsync(db, report);
        }
        finally
        {
            await using var drop = new MySqlCommand($"DROP DATABASE `{database}`", server);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static async Task VerifyMixedCollationReportAsync(DatabaseContext db, SpotifyAccountAdminService report)
    {
        var usersCollation = await db.Database.SqlQueryRaw<string>("""
            SELECT COLLATION_NAME AS `Value` FROM INFORMATION_SCHEMA.COLUMNS
            WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'SpUsers' AND COLUMN_NAME = 'Id'
            """).SingleAsync();
        var otherCollation = usersCollation == "utf8mb4_unicode_ci" ? "utf8mb4_general_ci" : "utf8mb4_unicode_ci";
#pragma warning disable EF1003 // The fixture uses one of two fixed SQL collation identifiers.
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE `LibTagAssignmentHistories` MODIFY `UserId` varchar(255) COLLATE " + otherCollation + " NOT NULL");
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE `LibSavedFilters` MODIFY `UserId` varchar(64) COLLATE " + otherCollation + " NOT NULL");
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE `AiUsageMetrics` MODIFY `UserId` varchar(128) COLLATE " + otherCollation + " NOT NULL");
#pragma warning restore EF1003

        var accountsWithOlderData = new[] { "tag-history-only", "saved-filter-only", "ai-usage-only" };
        db.SpUsers.AddRange(accountsWithOlderData.Select(id => new SpUser { Id = id, DisplayName = id }));
        db.LibTagAssignmentHistories.Add(new LibTagAssignmentHistory { UserId = "tag-history-only", Action = "removed" });
        db.LibSavedFilters.Add(new LibSavedFilter { UserId = "saved-filter-only", Scope = "albums", Name = "Albums", PayloadJson = "{}" });
        db.AiUsageMetrics.Add(new AiUsageMetric { UserId = "ai-usage-only", Outcome = "success" });
        await db.SaveChangesAsync();

        var accounts = await report.GetAccountsAsync("current", default);
        Assert.That(accounts.Select(account => account.SpotifyId),
            Does.Contain("tag-history-only").And.Contain("saved-filter-only").And.Contain("ai-usage-only").And.Not.Contain("owner-only"));
        foreach (var id in accountsWithOlderData)
            Assert.That(await report.GetTagsAsync(id, "current", default), Is.Empty);
        Assert.That(await report.GetTagsAsync("owner-only", "current", default), Is.Null);
    }

    private static async Task SeedLibraryAsync(DatabaseContext db)
    {
        db.SpUsers.AddRange(new SpUser { Id = "current", DisplayName = "Current", ProfileConfirmed = true, Email = "private-email", LastAlbumsSyncAtUtc = Today.AddDays(-2).UtcDateTime },
            new SpUser { Id = "legacy", DisplayName = "Legacy" }, new SpUser { Id = "new", DisplayName = "New", ProfileConfirmed = true },
            new SpUser { Id = "owner-only", DisplayName = "Owner only" });
        db.SpArtists.Add(new SpArtist { Id = "artist" });
        db.SpAlbums.Add(new SpAlbum { Id = "album" });
        db.SpTracks.Add(new SpTrack { Id = "track" });
        db.SpPlaylists.AddRange(new SpPlaylist { Id = "playlist", OwnerId = "current" }, new SpPlaylist { Id = "other-playlist", OwnerId = "owner-only" });
        db.LibArtistUserAssigns.Add(new LibArtistUserAssign { UserId = "current", ArtistId = "artist" });
        db.LibAlbumUserAssigns.Add(new LibAlbumUserAssign { UserId = "current", AlbumId = "album" });
        db.LibTrackUserAssigns.Add(new LibTrackUserAssign { UserId = "current", TrackId = "track" });
        var group = new LibTagGroup { Name = "Genre", UserId = "current" };
        var tag = new LibTag { Name = "Ambient", TagGroup = group };
        db.LibTags.AddRange(tag, new LibTag { Name = "Jazz", TagGroup = group },
            new LibTag { Name = "Rock", TagGroup = new LibTagGroup { Name = "Genre", UserId = "legacy" } });
        db.LibTagAssigns.Add(new LibTagAssign { UserId = "current", Tag = tag, SpotifyItemId = "private-item", ItemType = "track", Strength = 5 });
        await db.SaveChangesAsync();
    }

    private static DatabaseContext CreateSqliteContext(SqliteConnection connection) =>
        new(new DbContextOptionsBuilder<DatabaseContext>().UseSqlite(connection).Options);

    private static AppUserSession Session(string value) => new()
    {
        TokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))), ExpiresAtUtc = DateTime.UtcNow.AddHours(1)
    };

    private static SpotifyActivityDay Activity(string user, DateTimeOffset at) => new()
    {
        UserId = user, DayUtc = DateOnly.FromDateTime(at.UtcDateTime), LastUsedAtUtc = at.UtcDateTime
    };

    private static TokenManagerService NewToken(string user, int expiresIn = 3600)
    {
        var token = new TokenManagerService(new HttpContextAccessor { HttpContext = new DefaultHttpContext() }, new EphemeralDataProtectionProvider());
        token.SetToken(new SpotifyTokenResponse { AccessToken = "access", ExpiresIn = expiresIn });
        token.TryCacheSpotifyUserId(token.GetUserSessionSnapshot()!.Value.Version, user);
        return token;
    }

    private static HttpResponseMessage Json(string content) => new(HttpStatusCode.OK) { Content = new StringContent(content) };

    private sealed class TestClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class AdminNavigation : NavigationManager
    {
        public AdminNavigation() => Initialize("https://app.test/", "https://app.test/admin-spotify-accounts");
    }

    private sealed class SpotifyHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false) { BaseAddress = new Uri("https://api.spotify.com/v1/") };
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(respond(request));
    }
}
