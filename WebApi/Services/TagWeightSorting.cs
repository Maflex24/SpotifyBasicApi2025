using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using SpotifyBasicApi2025.Entities;

namespace SpotifyBasicApi2025.Services;

public sealed class TagWeightSorting
{
    private readonly record struct Rule(long TagId, bool Descending);

    private readonly Rule[] rules;
    private readonly bool priority;

    private TagWeightSorting(Rule[] rules, bool priority)
    {
        this.rules = rules;
        this.priority = priority;
    }

    public static TagWeightSorting? Parse(string? sort, string? order, string? tags, string? includeTags,
        string? mode, string? selection)
    {
        if (!string.Equals(sort, "weight", StringComparison.OrdinalIgnoreCase) || (mode is null && selection is null))
            return null;

        if (mode is not ("equal" or "priority"))
            throw new ArgumentException("Wybierz tryb sortowania po wadze tagu.");
        if (string.IsNullOrWhiteSpace(selection))
            throw new ArgumentException("Wybierz co najmniej jeden tag do sortowania po wadze.");

        var candidates = new HashSet<long>();
        foreach (var part in $"{tags},{includeTags}".Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!long.TryParse(part, out var id) || id <= 0)
                throw new ArgumentException("Nieprawidłowy filtr tagów.");
            candidates.Add(id);
        }

        var priority = mode == "priority";
        var commonOrder = order?.ToLowerInvariant() ?? "asc";
        var rules = new List<Rule>();
        foreach (var part in selection.Split(',', StringSplitOptions.TrimEntries))
        {
            var fields = part.Split(':');
            if (fields.Length != (priority ? 2 : 1) || !long.TryParse(fields[0], out var id) || !candidates.Remove(id))
                throw new ArgumentException("Wybierz różne tagi do sortowania spośród włączonych filtrów.");

            var direction = priority ? fields[1] : commonOrder;
            if (direction is not ("asc" or "desc"))
                throw new ArgumentException("Nieprawidłowy kierunek sortowania po wadze tagu.");

            rules.Add(new Rule(id, direction == "desc"));
        }

        return new TagWeightSorting(rules.ToArray(), priority);
    }

    // The three library entities share mapped Id and Name properties.
    public IQueryable<T> Apply<T>(IQueryable<T> items, IQueryable<LibTagAssign> assignments,
        IQueryable<SpAlbumArtistAssign> albumArtists, string userId, string itemType, bool includeArtistTags = false)
        where T : class
    {
        var userAssignments = assignments.Where(assignment => assignment.UserId == userId);
        IOrderedQueryable<T>? ordered = null;
        if (priority)
        {
            foreach (var rule in rules)
            {
                var tagId = rule.TagId;
                var tagged = userAssignments.Where(assignment => assignment.TagId == tagId);
                ordered = OrderByWeight(items, ordered, Weight<T>(tagged, albumArtists, itemType, includeArtistTags, minimum: false),
                    rule.Descending);
            }
        }
        else
        {
            var tagIds = rules.Select(rule => rule.TagId).ToArray();
            var tagged = userAssignments.Where(assignment => tagIds.Contains(assignment.TagId));
            var descending = rules[0].Descending;
            ordered = OrderByWeight(items, null, Weight<T>(tagged, albumArtists, itemType, includeArtistTags, minimum: !descending),
                descending);
        }

        return ordered!.ThenBy(item => EF.Property<string>(item, "Name"))
            .ThenBy(item => EF.Property<string>(item, "Id"));
    }

    private static Expression<Func<T, float?>> Weight<T>(IQueryable<LibTagAssign> tagged,
        IQueryable<SpAlbumArtistAssign> albumArtists, string itemType, bool includeArtistTags, bool minimum)
    {
        if (minimum && includeArtistTags)
        {
            // Resolve the strongest assignment per tag before comparing different tags.
            return item => tagged
                .Where(assignment => (assignment.ItemType == "album" && assignment.SpotifyItemId == EF.Property<string>(item!, "Id"))
                    || (assignment.ItemType == "artist" && albumArtists.Any(link =>
                        link.AlbumId == EF.Property<string>(item!, "Id") && link.ArtistId == assignment.SpotifyItemId)))
                .GroupBy(assignment => assignment.TagId)
                .Select(group => group.Max(assignment => (float?)assignment.Strength))
                .OrderBy(strength => strength)
                .FirstOrDefault();
        }

        if (minimum)
        {
            return item => tagged
                .Where(assignment => assignment.ItemType == itemType && assignment.SpotifyItemId == EF.Property<string>(item!, "Id"))
                .Min(assignment => (float?)assignment.Strength);
        }

        return item => tagged
            .Where(assignment => (assignment.ItemType == itemType && assignment.SpotifyItemId == EF.Property<string>(item!, "Id"))
                || (includeArtistTags && assignment.ItemType == "artist" && albumArtists.Any(link =>
                    link.AlbumId == EF.Property<string>(item!, "Id") && link.ArtistId == assignment.SpotifyItemId)))
            .Max(assignment => (float?)assignment.Strength);
    }

    private static IOrderedQueryable<T> OrderByWeight<T>(IQueryable<T> items, IOrderedQueryable<T>? ordered,
        Expression<Func<T, float?>> weight, bool descending)
    {
        var missing = Expression.Lambda<Func<T, bool>>(
            Expression.Equal(weight.Body, Expression.Constant(null, typeof(float?))), weight.Parameters);
        var byPresence = ordered is null ? items.OrderBy(missing) : ordered.ThenBy(missing);
        return descending ? byPresence.ThenByDescending(weight) : byPresence.ThenBy(weight);
    }
}
