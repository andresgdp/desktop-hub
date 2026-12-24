using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace GameHub.Core;

public sealed record RunningProcess(string Name, string? Path);

/// <summary>Decides which games a set of processes belongs to.</summary>
public static class GameMatcher
{
    public static HashSet<string> Match(IReadOnlyCollection<RunningProcess> processes, IEnumerable<HubGame> games, string? lastLaunchedId)
    {
        var running = new HashSet<string>();
        var names = processes.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var byName = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var g in games)
        {
            if (g.IsUtility) continue;
            if (g.InstallDir is { Length: > 3 } dir)
            {
                var prefix = dir.Replace('/', '\\').TrimEnd('\\') + "\\";
                if (processes.Any(p => p.Path?.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) == true))
                {
                    running.Add(g.Id);
                    continue;
                }
            }
            foreach (var n in g.ProcessNames.Where(names.Contains))
            {
                if (!byName.TryGetValue(n, out var ids)) byName[n] = ids = [];
                ids.Add(g.Id);
            }
        }

        // An emulator runs many games under one name: only the one started from here can be told apart.
        foreach (var ids in byName.Values)
        {
            if (ids.Count == 1) running.Add(ids[0]);
            else if (lastLaunchedId is not null && ids.Contains(lastLaunchedId)) running.Add(lastLaunchedId);
        }
        return running;
    }
}

/// <summary>Adds elapsed time to the games that stay open between two ticks.</summary>
public sealed class SessionClock(TimeSpan maxGap)
{
    private DateTimeOffset _last;
    private HashSet<string> _running = [];

    public IReadOnlySet<string> Running => _running;

    /// <summary>Returns true when the set of running games changed.</summary>
    public bool Tick(DateTimeOffset now, HashSet<string> running, HubData data)
    {
        var elapsed = now - _last;
        // A longer gap means the PC slept; that time was not played.
        var countable = elapsed > TimeSpan.Zero && elapsed <= maxGap;
        foreach (var id in running)
        {
            if (!data.Tracked.TryGetValue(id, out var t)) data.Tracked[id] = t = new TrackedTime();
            if (countable && _running.Contains(id)) t.Seconds += elapsed.TotalSeconds;
            t.LastPlayed = now;
        }
        var changed = !running.SetEquals(_running);
        _running = running;
        _last = now;
        return changed;
    }
}

/// <summary>
/// Lists running processes, asking Windows for each path only once. It never opens a game with
/// more than the "limited information" right, so anti-cheat software has nothing to object to.
/// </summary>
public sealed class ProcessLister
{
    private Dictionary<int, RunningProcess> _known = [];

    public IReadOnlyCollection<RunningProcess> List()
    {
        var current = new Dictionary<int, RunningProcess>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                var name = p.ProcessName;
                current[p.Id] = _known.TryGetValue(p.Id, out var seen) && seen.Name == name
                    ? seen
                    : new RunningProcess(name, PathOf(p.Id));
            }
        }
        _known = current;
        return current.Values;
    }

    private static string? PathOf(int id)
    {
        const int queryLimitedInformation = 0x1000;
        var handle = OpenProcess(queryLimitedInformation, false, id);
        if (handle == 0) return null;
        try
        {
            var buffer = new StringBuilder(1024);
            var size = buffer.Capacity;
            return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString() : null;
        }
        finally { CloseHandle(handle); }
    }

    [DllImport("kernel32.dll")]
    private static extern nint OpenProcess(int access, bool inherit, int id);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(nint process, int flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);
}
