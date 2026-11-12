using System.Reflection;
using System.Text.Json;
using Frontend.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using NUnit.Framework;
using SpotifyBasicApi2025.Controllers;
using SpotifyBasicApi2025.Entities;
using SpotifyBasicApi2025.Entities.Context;
using SpotifyBasicApi2025.Models;
using SpotifyBasicApi2025.Services;

namespace TagDateSorting.Tests;

public class TagWeightSortingTests
{
    [TestCase("album")]
    [TestCase("track")]
    [TestCase("artist")]
    public async Task EndpointsSortBySelectedWeightsBeforePaging(string type)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new DatabaseContext(new DbContextOptionsBuilder<DatabaseContext>()
            .UseSqlite(connection, options => options.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)).Options);
        await db.Database.EnsureCreatedAsync();
        await SeedAsync(db);

        var protection = new EphemeralDataProtectionProvider();
        var http = new DefaultHttpContext();
        var session = new { Token = new SpotifyTokenResponse { AccessToken = "test" }, Version = 1, CachedSpotifyUserId = "me" };
        http.Request.Headers.Cookie = "spotify_library_session=" + protection.CreateProtector("SpotifyBasicApi2025.TokenSession.v1")
            .Protect(JsonSerializer.Serialize(session));
        var token = new TokenManagerService(new HttpContextAccessor { HttpContext = http }, protection);
        var users = new UserService(db, null!, token);
        var controller = new LibraryController(new LibraryService(db, users, null!, null!), null!);

        Task<IActionResult> Get(string? mode = "equal", string? selection = "1,2,3", string order = "desc",
            bool inherited = false, int page = 1, int size = 100, string? included = "1,2,3",
            string includeMode = "or", string? excluded = null, string? quickTag = null, long? legacyTag = null) => type switch
        {
            "album" => controller.GetUserAlbums(sort: "weight", order: order, tags: quickTag, sortTagId: legacyTag,
                includeTags: included, includeMode: includeMode, excludeTags: excluded, includeArtistTags: inherited,
                page: page, pageSize: size, tagWeightMode: mode, tagWeightTags: selection),
            "track" => controller.GetUserTracks(sort: "weight", order: order, tags: quickTag, sortTagId: legacyTag,
                includeTags: included, includeMode: includeMode, excludeTags: excluded,
                page: page, pageSize: size, tagWeightMode: mode, tagWeightTags: selection),
            _ => controller.GetUserArtists(sort: "weight", order: order, tags: quickTag, sortTagId: legacyTag,
                includeTags: included, includeMode: includeMode, excludeTags: excluded,
                tagWeightMode: mode, tagWeightTags: selection)
        };

        Assert.That(Ids(await Get()), Is.EqualTo("b,a,f,e,c,d"));
        Assert.That(Ids(await Get(order: "asc")), Is.EqualTo("f,c,d,a,b,e"));
        Assert.That(Ids(await Get(selection: "1,2")), Is.EqualTo("b,a,c,d,f,e"));
        Assert.That(Ids(await Get(selection: "1", order: "asc")), Is.EqualTo("f,a,b,c,d,e"));
        Assert.That(Ids(await Get(selection: "1", includeMode: "and")), Is.EqualTo("a,b,c,d"));
        Assert.That(Ids(await Get(selection: "1", order: "asc", excluded: "2")), Is.EqualTo("f,e"));
        Assert.That(Ids(await Get(selection: "1", quickTag: "1", included: null)), Is.EqualTo("a,b,c,d,f"));
        Assert.That(Ids(await Get("priority", "1:desc,2:asc,3:asc")), Is.EqualTo("c,d,a,b,f,e"));
        Assert.That(Ids(await Get("priority", "2:asc,1:desc,3:desc")), Is.EqualTo("a,c,d,b,f,e"));

        var legacy = await Get(null, null, legacyTag: 1);
        Assert.That(legacy, Is.InstanceOf<OkObjectResult>());
        var legacyRows = JsonSerializer.SerializeToElement(((OkObjectResult)legacy).Value).GetProperty("items");
        Assert.That(legacyRows[0].GetProperty("TagStrength").GetSingle(), Is.EqualTo(4f));

        Assert.That(await Get(selection: "4", excluded: "4"), Is.InstanceOf<BadRequestObjectResult>());
        Assert.That(await Get("priority", "1:desc,1:asc"), Is.InstanceOf<BadRequestObjectResult>());
        Assert.That(await Get("priority", "1:sideways"), Is.InstanceOf<BadRequestObjectResult>());
        Assert.That(await Get("unknown"), Is.InstanceOf<BadRequestObjectResult>());
        Assert.That(await Get(selection: null), Is.InstanceOf<BadRequestObjectResult>());
        Assert.That(await Get(mode: null), Is.InstanceOf<BadRequestObjectResult>());

        if (type != "artist")
        {
            Assert.That(Ids(await Get("priority", "1:desc,2:asc,3:asc", size: 2)), Is.EqualTo("c,d"));
            Assert.That(Ids(await Get("priority", "1:desc,2:asc,3:asc", page: 2, size: 2)), Is.EqualTo("a,b"));
            Assert.That(Ids(await Get("priority", "1:desc,2:asc,3:asc", page: 3, size: 2)), Is.EqualTo("f,e"));
        }

        if (type == "album")
        {
            Assert.That(Ids(await Get(selection: "1,2", order: "asc", inherited: true)), Is.EqualTo("f,c,d,a,b,g,e"));
            Assert.That(Ids(await Get("priority", "1:desc,2:asc", inherited: true)), Is.EqualTo("a,g,c,d,b,f,e"));
            var assignment = await db.LibTagAssigns.SingleAsync(tag => tag.ItemType == "artist" && tag.SpotifyItemId == "p" && tag.TagId == 1);
            assignment.Strength = 6;
            await db.SaveChangesAsync();
            Assert.That(Ids(await Get(selection: "1", inherited: true)), Is.EqualTo("g,a,b,c,d,f,e"));
        }
    }

    [TestCase("album", "equal", "1,2", "asc", true, "GROUP BY")]
    [TestCase("album", "equal", "1,2", "desc", true, "MAX(")]
    [TestCase("album", "priority", "1:asc,2:desc", "asc", true, "MAX(")]
    [TestCase("track", "equal", "1,2", "asc", false, "MIN(")]
    [TestCase("track", "priority", "1:asc,2:desc", "asc", false, "MAX(")]
    [TestCase("artist", "priority", "1:desc,2:asc", "desc", false, "MAX(")]
    public void MySqlTranslatesWeightOrdering(string type, string mode, string selection, string order,
        bool inherited, string aggregate)
    {
        using var db = new DatabaseContext(new DbContextOptionsBuilder<DatabaseContext>()
            .UseMySql("Server=localhost;Database=sql_translation;User=test", new MySqlServerVersion(new Version(8, 0, 36))).Options);
        var sorting = TagWeightSorting.Parse("weight", order, null, "1,2", mode, selection)!;

        string Sql<T>(IQueryable<T> items) where T : class => sorting.Apply(items, db.LibTagAssigns, db.SpAlbumArtistAssigns, "me", type, inherited)
            .Skip(2).Take(2).ToQueryString();
        var sql = type switch
        {
            "album" => Sql(db.LibAlbumUserAssigns.Select(item => item.Album)),
            "track" => Sql(db.LibTrackUserAssigns.Select(item => item.Track)),
            _ => Sql(db.LibArtistUserAssigns.Select(item => item.Artist))
        };
        Assert.That(sql, Does.Contain(aggregate).And.Contain("Strength").And.Contain("IS NULL").And.Contain("ORDER BY").And.Contain("LIMIT"));
        if (inherited)
            Assert.That(sql, Does.Contain("SpAlbumArtistAssigns"));
    }

    [TestCase(typeof(Frontend.Pages.Albums))]
    [TestCase(typeof(Frontend.Pages.Tracks))]
    [TestCase(typeof(Frontend.Pages.Artists))]
    public async Task PagesPersistPriorityAndDropUnavailableTags(Type pageType)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var page = Activator.CreateInstance(pageType)!;
        var includes = pageType.GetField("includeTagIds", flags)!;
        var selection = pageType.GetField("tagWeightSelection", flags)!;
        includes.SetValue(page, new HashSet<long> { 1, 2, 3 });
        pageType.GetProperty("SortKeySelection", flags)!.SetValue(page, "weight");
        Assert.That(selection.GetValue(page), Is.EqualTo(TagWeightSortSelection.All));

        var configured = TagWeightSortSelection.Single(1, "desc").ChangeMode(true, new long[] { 1, 2, 3 }, "asc")
            .SetOrder(1, "desc").Add(2, "asc").SetOrder(2, "asc").Add(3, "desc").Move(2, -1);
        Assert.That(configured.Rules, Is.EqualTo(new[] { new TagWeightSortRule(1, "desc"), new TagWeightSortRule(3, "asc"), new TagWeightSortRule(2, "asc") }));
        selection.SetValue(page, configured);
        var state = pageType.GetMethod("BuildCurrentState", flags)!.Invoke(page, null)!;
        var restored = JsonSerializer.Deserialize(JsonSerializer.Serialize(state, state.GetType()), state.GetType())!;
        var restoredSelection = (TagWeightSortSelection)restored.GetType().GetProperty("tagWeightSelection")!.GetValue(restored)!;
        Assert.That(restoredSelection.Matches(configured), Is.True);
        var storage = new Frontend.LocalStorageService(new TestStorage());
        var storeProperty = pageType.GetProperty("Store", flags)!;
        storeProperty.SetValue(page, storage);
        await (Task)pageType.GetMethod("SaveToStore", flags)!.Invoke(page, null)!;
        var reopened = Activator.CreateInstance(pageType)!;
        storeProperty.SetValue(reopened, storage);
        await (Task)pageType.GetMethod("LoadFromStore", flags)!.Invoke(reopened, null)!;
        Assert.That(((TagWeightSortSelection)selection.GetValue(reopened)!).Matches(configured), Is.True);

        var query = new List<string>();
        restoredSelection.AppendQuery(query, new long[] { 1, 2, 3 });
        Assert.That(query.Select(Uri.UnescapeDataString), Is.EqualTo(new[] { "tagWeightMode=priority", "tagWeightTags=1:desc,3:asc,2:asc" }));

        var capture = pageType.GetMethod("CaptureCurrentFilters", flags)!;
        includes.SetValue(page, new HashSet<long> { 1, 3 });
        capture.Invoke(page, null);
        Assert.That(((TagWeightSortSelection)selection.GetValue(page)!).Rules!.Select(rule => rule.TagId), Is.EqualTo(new long[] { 1, 3 }));
        includes.SetValue(page, new HashSet<long> { 2 });
        capture.Invoke(page, null);
        Assert.That(selection.GetValue(page), Is.EqualTo(TagWeightSortSelection.All));
        includes.SetValue(page, new HashSet<long>());
        var snapshot = capture.Invoke(page, null)!;
        Assert.That(snapshot.GetType().GetProperty("SortKey")!.GetValue(snapshot), Is.EqualTo("name"));
        Assert.That(snapshot.GetType().GetProperty("SortOrder")!.GetValue(snapshot), Is.EqualTo("asc"));
    }

    [Test]
    public void EqualSelectionCanUseAnySubsetAndRestoreALegacyTag()
    {
        var tags = new[] { new TagItem { Id = 1 }, new TagItem { Id = 2 }, new TagItem { Id = 3 } };
        var selected = TagWeightSortSelection.All.Toggle(2, tags, "asc");
        Assert.That(selected.Rules!.Select(rule => rule.TagId), Is.EqualTo(new long[] { 1, 3 }));
        var single = selected.Toggle(3, tags, "asc");
        Assert.That(single.Toggle(1, tags, "asc"), Is.SameAs(single));
        Assert.That(TagWeightSortSelection.Restore("weight", "asc", "1", null).Matches(single), Is.True);
        Assert.That(selected.Toggle(2, tags, "asc"), Is.EqualTo(TagWeightSortSelection.All));
        Assert.That(selected.ChangeMode(true, tags.Select(tag => tag.Id), "desc").Rules!.Select(rule => rule.Order),
            Is.EqualTo(new[] { "desc", "desc" }));
    }

    [Test]
    public async Task SelectorRendersAvailableTagsAndPriorityControls()
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var tags = new[] { new TagItem { Id = 1, Name = "my library" }, new TagItem { Id = 2, Name = "timeline metal" },
            new TagItem { Id = 3, Name = "timeline rock" } };
        Task<string> Render(TagWeightSortSelection value) => renderer.Dispatcher.InvokeAsync(async () =>
        {
            var component = await renderer.RenderComponentAsync<TagWeightSortSelect>(ParameterView.FromDictionary(
                new Dictionary<string, object?> { ["Tags"] = tags, ["Value"] = value }));
            return System.Net.WebUtility.HtmlDecode(component.ToHtmlString());
        });

        var equal = await Render(TagWeightSortSelection.All.Toggle(2, tags, "desc"));
        Assert.That(equal, Does.Match("<option value=\"equal\"[^>]* selected>").And.Contain("timeline metal"));
        Assert.That(System.Text.RegularExpressions.Regex.Matches(equal, "<input[^>]* checked").Count, Is.EqualTo(2));
        var priority = await Render(new TagWeightSortSelection(true,
            new[] { new TagWeightSortRule(2, "desc"), new TagWeightSortRule(1, "asc") }));
        Assert.That(priority, Does.Match("<option value=\"priority\"[^>]* selected>").And.Contain("Kierunek sortowania dla timeline metal")
            .And.Contain("Przesuń my library wyżej").And.Match("<option value=\"3\"[^>]*>timeline rock</option>"));
        Assert.That(priority.IndexOf("Kierunek sortowania dla timeline metal", StringComparison.Ordinal),
            Is.LessThan(priority.IndexOf("Kierunek sortowania dla my library", StringComparison.Ordinal)));
    }

    private sealed class TestStorage : IJSRuntime
    {
        private readonly Dictionary<string, string> values = new();

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            var key = (string)args![0]!;
            if (identifier == "localStorage.setItem")
            {
                values[key] = (string)args[1]!;
                return ValueTask.FromResult(default(TValue)!);
            }

            return ValueTask.FromResult((TValue)(object)values[key]);
        }
    }

    private static string Ids(IActionResult result)
    {
        Assert.That(result, Is.InstanceOf<OkObjectResult>(), JsonSerializer.Serialize((result as ObjectResult)?.Value));
        var json = JsonSerializer.SerializeToElement(((OkObjectResult)result).Value);
        return string.Join(',', json.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("Id").GetString()));
    }

    private static async Task SeedAsync(DatabaseContext db)
    {
        db.SpUsers.AddRange(new SpUser { Id = "me" }, new SpUser { Id = "other" });
        db.LibTagGroups.Add(new LibTagGroup { Id = 1, Name = "Tags", UserId = "me" });
        foreach (var tagId in new[] { 1, 2, 3, 4 })
            db.LibTags.Add(new LibTag { Id = tagId, Name = $"Tag {tagId}", TagGroupId = 1 });

        foreach (var (id, name) in new[] { ("a", "Alpha"), ("b", "Beta"), ("c", "Same"), ("d", "Same"), ("e", "Missing"), ("f", "Zero"), ("g", "Inherited") })
        {
            db.SpAlbums.Add(new SpAlbum { Id = id, Name = name });
            db.SpTracks.Add(new SpTrack { Id = id, Name = name });
            db.SpArtists.Add(new SpArtist { Id = id, Name = name });
            db.LibAlbumUserAssigns.Add(new LibAlbumUserAssign { UserId = "me", AlbumId = id });
            db.LibTrackUserAssigns.Add(new LibTrackUserAssign { UserId = "me", TrackId = id });
            db.LibArtistUserAssigns.Add(new LibArtistUserAssign { UserId = "me", ArtistId = id });
        }

        var weights = new[] { ("a", 1, 4f), ("a", 2, 2f), ("a", 3, 5f), ("b", 1, 4f), ("b", 2, 6f), ("b", 3, 5f),
            ("c", 1, 4f), ("c", 2, 2f), ("c", 3, 1f), ("d", 1, 4f), ("d", 2, 2f), ("d", 3, 1f), ("e", 3, 4f),
            ("f", 1, 0f), ("f", 3, 5f) };
        foreach (var itemType in new[] { "album", "track", "artist" })
        {
            foreach (var (id, tag, weight) in weights)
                db.LibTagAssigns.Add(Assignment(itemType, id, tag, weight));
            db.LibTagAssigns.Add(Assignment(itemType, "e", 1, 6, "other"));
        }

        db.SpArtists.AddRange(new SpArtist { Id = "p", Name = "Artist P" }, new SpArtist { Id = "q", Name = "Artist Q" });
        db.SpAlbumArtistAssigns.AddRange(
            new SpAlbumArtistAssign { AlbumId = "g", ArtistId = "p", AlbumName = "Inherited", ArtistName = "Artist P" },
            new SpAlbumArtistAssign { AlbumId = "g", ArtistId = "q", AlbumName = "Inherited", ArtistName = "Artist Q" },
            new SpAlbumArtistAssign { AlbumId = "a", ArtistId = "q", AlbumName = "Alpha", ArtistName = "Artist Q" });
        db.LibTagAssigns.AddRange(Assignment("artist", "p", 1, 3), Assignment("artist", "p", 2, 1),
            Assignment("artist", "q", 1, 5), Assignment("artist", "q", 2, 4));
        await db.SaveChangesAsync();
    }

    private static LibTagAssign Assignment(string type, string id, long tag, float weight, string user = "me") =>
        new() { ItemType = type, SpotifyItemId = id, TagId = tag, Strength = weight, UserId = user };
}
