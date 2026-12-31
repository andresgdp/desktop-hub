namespace GameHub.Core;

/// <summary>Pictures the user chose, copied to the data folder: the original may be in Downloads, and leave with it.</summary>
public static class OwnImages
{
    /// <summary>The copy to use from now on. The path as it is when it already is in the data folder, or cannot be copied.</summary>
    public static string? Keep(string folder, string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            var full = Path.GetFullPath(path);
            if (!File.Exists(full) || full.StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return path;
            var place = Path.Combine(folder, "artwork", "own");
            Directory.CreateDirectory(place);
            // A name of its own each time: pictures are remembered by their path.
            var copy = Path.Combine(place, Guid.NewGuid().ToString("N") + Path.GetExtension(full).ToLowerInvariant());
            File.Copy(full, copy);
            return copy;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return path; }
    }

    /// <summary>Copies those that were only linked before. True when something changed.</summary>
    public static bool KeepAll(string folder, HubData data)
    {
        var changed = false;
        string? Kept(string? path)
        {
            var kept = path is null ? null : Keep(folder, path);
            changed |= kept != path;
            return kept;
        }
        foreach (var o in data.Overrides.Values) (o.Cover, o.Hero, o.Logo) = (Kept(o.Cover), Kept(o.Hero), Kept(o.Logo));
        foreach (var o in data.Items.Values) o.Icon = Kept(o.Icon);
        return changed;
    }
}
