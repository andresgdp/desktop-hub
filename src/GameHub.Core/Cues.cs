namespace GameHub.Core;

/// <summary>What can be heard. Each one is a sound in the app, or a few to choose from.</summary>
public enum Cue { Open, Close, Tick, Brush, Tab, On, Off, Snap, Drop, Done, Undo, Note, Launch, Stage, Unstage }

/// <summary>
/// Decides which sounds are heard, so that they never pile up: each waits for its own turn, and a long one keeps the
/// small ones quiet while it says its piece.
/// </summary>
public sealed class CueGate
{
    private readonly Dictionary<Cue, long> _last = [];
    private long _quietUntil;

    /// <summary>Milliseconds before the same sound can be heard again.</summary>
    private static int Rest(Cue cue) => cue switch { Cue.Tick => 30, Cue.Brush => 45, Cue.Snap => 90, Cue.Open or Cue.Close => 120, _ => 60 };

    /// <summary>For how long the small sounds stay quiet after this one.</summary>
    private static int Covers(Cue cue) => cue switch { Cue.Open => 420, Cue.Stage or Cue.Launch => 900, Cue.Close or Cue.Tab or Cue.Unstage => 160, Cue.Drop or Cue.Done or Cue.Note => 120, _ => 0 };

    private static bool Small(Cue cue) => cue is Cue.Tick or Cue.Brush or Cue.Tab or Cue.Close or Cue.Unstage or Cue.Snap;

    /// <summary>Whether it is heard now. If so, it counts as played.</summary>
    public bool Allows(Cue cue, long now)
    {
        if (Small(cue) && now < _quietUntil || _last.TryGetValue(cue, out var last) && now - last < Rest(cue)) return false;
        _last[cue] = now;
        _quietUntil = Math.Max(_quietUntil, now + Covers(cue));
        return true;
    }
}
