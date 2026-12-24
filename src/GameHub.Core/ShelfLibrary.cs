using System.Globalization;

namespace GameHub.Core;

public sealed record ShelfFilter(
    string Search = "",
    ShelfSection? Section = null,
    string? Group = null,
    bool Hidden = false);

public static class ShelfLibrary
{
    public static List<ShelfItem> Merge(IEnumerable<ShelfItem> scanned, HubData data) => scanned.Select(item =>
    {
        if (!data.Shelf.TryGetValue(item.Id, out var o)) return item;
        return item with
        {
            Title = string.IsNullOrWhiteSpace(o.Title) ? item.Title : o.Title.Trim(),
            Pinned = o.Pinned,
            Hidden = o.Hidden,
        };
    }).ToList();

    /// <summary>Pinned first; then work by name, and documents by group as configured, newest first.</summary>
    public static List<ShelfItem> Query(IEnumerable<ShelfItem> items, ShelfFilter filter, HubSettings settings)
    {
        var needle = Library.Fold(filter.Search);
        bool Matches(string? text) => text is not null && Library.Fold(text).Contains(needle, StringComparison.Ordinal);

        var groups = settings.DocumentFolders.Select(f => f.Name).ToList();
        var byName = StringComparer.Create(CultureInfo.CurrentCulture, ignoreCase: true);

        return items
            .Where(i => i.Hidden == filter.Hidden
                && (filter.Section is null || i.Section == filter.Section)
                && (filter.Group is null || i.Group == filter.Group)
                && (needle.Length == 0 || Matches(i.Title) || Matches(i.Group)))
            .OrderByDescending(i => i.Pinned)
            .ThenBy(i => i.Section)
            .ThenBy(i => i.Group is null ? -1 : groups.IndexOf(i.Group))
            .ThenByDescending(i => i.Section == ShelfSection.Documents ? i.Modified : default)
            .ThenBy(i => i.Title, byName)
            .ToList();
    }
}
