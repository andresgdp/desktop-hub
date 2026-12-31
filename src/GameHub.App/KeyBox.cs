using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GameHub.Core;

namespace GameHub.App;

/// <summary>Shows a shortcut and takes another one: a click, and then the keys.</summary>
public sealed class KeyBox : Button
{
    private readonly Desk _desk;
    private readonly string _name;
    private readonly Func<string, string?> _take;
    private string _keys;
    private bool _waiting;

    /// <param name="take">Given the new keys, none if empty. Returns why they cannot be, or null once they are in use.</param>
    public KeyBox(Desk desk, string name, string keys, Func<string, string?> take)
    {
        (_desk, _name, _keys, _take) = (desk, name, keys, take);
        (Style, Height, MinWidth, Padding) = (Ui.Look("GlassButton"), 36, 150, new Thickness(14, 0, 14, 0));
        this.Paint(BackgroundProperty, "GlassFill").Paint(ForegroundProperty, "GlassInk");
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        Click += (_, _) => Wait(!_waiting);
        LostKeyboardFocus += (_, _) => Wait(false);
        Unloaded += (_, _) => Wait(false);
        ToolTip = L.T("Clic y pulsa las teclas. Supr lo deja sin atajo");
        Say();
    }

    /// <summary>What went wrong with the last keys.</summary>
    public event Action<string>? Refused;

    private void Say()
    {
        Content = _waiting ? L.T("Pulsa las teclas…") : Shortcut.Parse(_keys)?.Shown ?? L.T("Sin atajo");
        AutomationProperties.SetName(this, $"{_name}: {Content}");
    }

    private void Wait(bool yes)
    {
        if (yes == _waiting) return;
        _waiting = yes;
        // The ones in use would open something instead of reaching this window.
        _desk.Listen(!yes);
        if (yes) Focus();
        Say();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (!_waiting) { base.OnPreviewKeyDown(e); return; }
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var with = Keyboard.Modifiers;
        // WPF does not count that key among the ones held.
        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) with |= ModifierKeys.Windows;
        if (Shortcut.IsModifier(key)) return;
        if (key == Key.Escape) { Wait(false); return; }
        var clear = key is Key.Delete or Key.Back && with == ModifierKeys.None;
        if (!clear && !Shortcut.Suits(with, key)) { Refused?.Invoke(L.T("Usa al menos Ctrl, Alt o Win con otra tecla")); return; }
        var keys = clear ? "" : new Shortcut(with, key).ToString();
        Wait(false);
        var why = _take(keys);
        if (why is null) _keys = keys;
        Say();
        Refused?.Invoke(why ?? "");
    }
}
