using System.Globalization;

namespace GameHub.Core;

public static class ItemLibrary
{
    private static StringComparer ByName => StringComparer.Create(CultureInfo.CurrentCulture, ignoreCase: true);

    /// <summary>Applies the user's corrections and drops the hidden items.</summary>
    public static List<HubItem> Merge(IEnumerable<HubItem> scanned, HubData data)
    {
        var merged = new List<HubItem>();
        foreach (var item in scanned)
        {
            if (!data.Items.TryGetValue(item.Id, out var o)) merged.Add(item);
            else if (!o.Hidden)
                merged.Add(item with
                {
                    Title = string.IsNullOrWhiteSpace(o.Title) ? item.Title : o.Title.Trim(),
                    Pinned = o.Pinned,
                    CustomIcon = File.Exists(o.Icon) ? o.Icon : null,
                });
        }
        return merged;
    }

    /// <summary>
    /// Pinned, then by hand in the user's order, then folders, then the rest, with the broken ones last:
    /// newest first in a section made mostly of documents, by name otherwise.
    /// </summary>
    public static List<HubItem> InSection(IEnumerable<HubItem> items, HubSection section)
    {
        var mine = items.Where(i => i.SectionId == section.Id).ToList();
        var documents = mine.Count(i => i.Look == ItemLook.Page) * 2 > mine.Count;

        var order = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in section.Items)
            if (SectionScanner.Normalize(path) is { } full) order.TryAdd(full, order.Count);

        return mine
            .OrderByDescending(i => i.Pinned)
            .ThenBy(i => order.GetValueOrDefault(i.Path, int.MaxValue))
            .ThenBy(i => i.Missing)
            .ThenByDescending(i => i.IsFolder)
            .ThenByDescending(i => documents && !i.IsFolder ? i.Modified : default)
            .ThenBy(i => i.Title, ByName)
            .ToList();
    }

    public static List<HubItem> Search(IEnumerable<HubItem> items, string text)
    {
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(Library.Fold).Where(w => w.Length > 0).ToList();

        return items
            .Select(item => (item, title: Library.Fold(item.Title)))
            .Where(x => words.All(w => x.title.Contains(w, StringComparison.Ordinal)))
            .OrderByDescending(x => words.Count > 0 && x.title.StartsWith(words[0], StringComparison.Ordinal))
            .ThenByDescending(x => x.item.Pinned)
            .ThenBy(x => x.item.Title, ByName)
            .Select(x => x.item)
            .DistinctBy(i => i.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
