namespace Frontend.Components;

public sealed record ActiveFilterChip(
    string Label, string CssClass, Func<Task> ClearAsync, LibraryFilterSection Section = LibraryFilterSection.None);

public enum LibraryFilterSection
{
    None,
    Tags,
    Artists,
    Genres,
    Years,
    Criteria,
    Sorting,
    Saved
}
