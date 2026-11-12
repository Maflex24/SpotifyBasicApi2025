namespace Frontend.Components;

public sealed record TagWeightSortRule(long TagId, string Order);

public sealed record TagWeightSortSelection(bool Priority = false, IReadOnlyList<TagWeightSortRule>? Rules = null)
{
    public static TagWeightSortSelection All { get; } = new();

    public static TagWeightSortSelection Single(long tagId, string order) =>
        new(Rules: new[] { new TagWeightSortRule(tagId, order) });

    public static TagWeightSortSelection Restore(string sortKey, string order, string? legacyTag,
        TagWeightSortSelection? saved) => saved
        ?? (sortKey == "weight" && long.TryParse(legacyTag, out var id) ? Single(id, order) : All);

    public static void Normalize(ref string sortKey, ref string order, ref TagWeightSortSelection selection,
        IReadOnlyCollection<long> candidates)
    {
        if (selection.Rules is { } rules && (rules.Count == 0 || rules.Any(rule => !candidates.Contains(rule.TagId))))
        {
            var available = rules.Where(rule => candidates.Contains(rule.TagId)).ToArray();
            selection = available.Length == 0 ? All : selection with { Rules = available };
        }
        else if (selection.Priority && selection.Rules is null)
        {
            selection = All;
        }

        if (sortKey == "weight" && candidates.Count == 0)
        {
            sortKey = "name";
            order = "asc";
            selection = All;
        }
    }

    public TagWeightSortSelection ChangeMode(bool priority, IEnumerable<long> displayedTagIds, string order)
    {
        if (!priority)
            return this with { Priority = false };

        var ids = Rules?.Select(rule => rule.TagId) ?? displayedTagIds;
        return new(true, ids.Select(id => new TagWeightSortRule(id, order)).ToArray());
    }

    public TagWeightSortSelection Toggle(long id, IReadOnlyList<TagItem> tags, string order)
    {
        var rules = Rules ?? tags.Select(tag => new TagWeightSortRule(tag.Id, order)).ToArray();
        if (rules.Any(rule => rule.TagId == id))
            return rules.Count == 1 ? this : this with { Rules = rules.Where(rule => rule.TagId != id).ToArray() };

        var next = rules.Append(new TagWeightSortRule(id, order)).ToArray();
        return next.Length == tags.Count ? All : this with { Rules = next };
    }

    public TagWeightSortSelection Add(long id, string order) =>
        this with { Rules = (Rules ?? Array.Empty<TagWeightSortRule>()).Append(
            new TagWeightSortRule(id, Rules?.LastOrDefault()?.Order ?? order)).ToArray() };

    public TagWeightSortSelection Remove(long id) =>
        Rules is { Count: > 1 } rules ? this with { Rules = rules.Where(rule => rule.TagId != id).ToArray() } : this;

    public TagWeightSortSelection Move(int index, int step)
    {
        var rules = Rules!.ToArray();
        var target = index + step;
        (rules[index], rules[target]) = (rules[target], rules[index]);
        return this with { Rules = rules };
    }

    public TagWeightSortSelection SetOrder(long id, string order) =>
        this with { Rules = Rules!.Select(rule => rule.TagId == id ? rule with { Order = order } : rule).ToArray() };

    public bool Matches(TagWeightSortSelection other) => Priority == other.Priority
        && (Rules is null ? other.Rules is null : other.Rules is not null && Rules.SequenceEqual(other.Rules));

    public void AppendQuery(List<string> query, IEnumerable<long> candidates)
    {
        var tags = Priority
            ? string.Join(',', Rules!.Select(rule => $"{rule.TagId}:{rule.Order}"))
            : string.Join(',', Rules?.Select(rule => rule.TagId) ?? candidates);
        query.Add(Priority ? "tagWeightMode=priority" : "tagWeightMode=equal");
        query.Add($"tagWeightTags={Uri.EscapeDataString(tags)}");
    }

    public string Label(IReadOnlyList<TagItem> tags, string order)
    {
        string Name(long id) => tags.FirstOrDefault(tag => tag.Id == id)?.Name ?? $"Tag {id}";
        string Arrow(string direction) => direction == "desc" ? "↓" : "↑";

        if (Priority)
            return $"Waga tagu · {string.Join(", ", Rules!.Select(rule => $"{Name(rule.TagId)} {Arrow(rule.Order)}"))}";

        var names = Rules is null ? "wszystkie wybrane tagi" : string.Join(", ", Rules.Select(rule => Name(rule.TagId)));
        return $"Waga tagu · {names} {Arrow(order)}";
    }
}
