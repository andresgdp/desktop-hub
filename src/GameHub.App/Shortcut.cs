using System.Runtime.InteropServices;
using System.Windows.Input;
using GameHub.Core;

namespace GameHub.App;

/// <summary>Keys that work from any program.</summary>
public readonly record struct Shortcut(ModifierKeys With, Key Key)
{
    /// <summary>Reads what <see cref="ToString"/> writes. Null for anything else, also for none.</summary>
    public static Shortcut? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var parts = text.Split('+');
        var with = ModifierKeys.None;
        foreach (var part in parts[..^1])
            switch (part)
            {
                case "Ctrl": with |= ModifierKeys.Control; break;
                case "Alt": with |= ModifierKeys.Alt; break;
                case "Shift": with |= ModifierKeys.Shift; break;
                case "Win": with |= ModifierKeys.Windows; break;
                default: return null;
            }
        return Enum.TryParse<Key>(parts[^1], out var key) && Suits(with, key) ? new Shortcut(with, key) : null;
    }

    /// <summary>A letter alone would be taken away from every program.</summary>
    public static bool Suits(ModifierKeys with, Key key) =>
        !IsModifier(key) && key is not (Key.None or Key.Escape or Key.DeadCharProcessed or Key.ImeProcessed) && (key is >= Key.F1 and <= Key.F24 || (with & ~ModifierKeys.Shift) != 0);

    public static bool IsModifier(Key key) => key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System or Key.CapsLock;

    public uint Code => (uint)KeyInterop.VirtualKeyFromKey(Key);
    /// <summary>As Windows counts them: the same numbers WPF uses.</summary>
    public uint Modifiers => (uint)With;

    public override string ToString() => Join("+", "Ctrl", "Shift", Key.ToString());
    /// <summary>For people.</summary>
    public string Shown => Join(" + ", L.T("Ctrl"), L.T("Mayús"), Named());

    private string Join(string by, string control, string shift, string key)
    {
        List<string> parts = [];
        if (With.HasFlag(ModifierKeys.Control)) parts.Add(control);
        if (With.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (With.HasFlag(ModifierKeys.Shift)) parts.Add(shift);
        if (With.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(key);
        return string.Join(by, parts);
    }

    private string Named()
    {
        if (Key == Key.Space) return L.T("Espacio");
        if (Key is >= Key.A and <= Key.Z or >= Key.F1 and <= Key.F24) return Key.ToString();
        if (Key is >= Key.D0 and <= Key.D9) return Key.ToString()[1..];
        var name = new System.Text.StringBuilder(64);
        var scan = MapVirtualKey(Code, 4);
        return GetKeyNameText((int)((scan & 0xFF) << 16 | ((scan & 0xE000) != 0 ? 1u << 24 : 0)), name, name.Capacity) > 0 ? name.ToString() : Key.ToString();
    }

    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint kind);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetKeyNameText(int key, System.Text.StringBuilder name, int size);
}
