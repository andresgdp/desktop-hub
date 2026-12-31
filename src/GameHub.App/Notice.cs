using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace GameHub.App;

/// <summary>Something to tell the user, and perhaps a way to take it back.</summary>
public sealed record Told(string Text, string? Action = null, Action? Act = null);

/// <summary>
/// A line of text over everything, on the monitor in use, whether there is a bar open or not. Only one at a time. It
/// never takes the focus, waits while the pointer is on it and stays longer the more there is to read or to undo.
/// </summary>
public sealed class Notice : Window
{
    private static Notice? _now;
    private readonly DispatcherTimer _leave = new();
    private readonly Desk _desk;
    private bool _going;

    public static void Show(Desk desk, Told told)
    {
        _now?.Close();
        _now = new Notice(desk, told);
        _now.Appear();
    }

    private Notice(Desk desk, Told told)
    {
        _desk = desk;
        Magnets.Ghost(this, touchable: told.Act is not null);
        (SizeToContent, Title) = (SizeToContent.WidthAndHeight, "Desklean");
        this.Speaking();
        Ui.Tone(Resources, light: false);
        var words = Ui.Words(told.Text, 15);
        (words.MaxWidth, words.VerticalAlignment, words.Margin) = (460, VerticalAlignment.Center, new Thickness(0, 4, 0, 5));
        AutomationProperties.SetLiveSetting(words, AutomationLiveSetting.Polite);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { words } };
        if (told is { Action: { } name, Act: { } act })
        {
            var undo = Ui.Press(name, name, () => { Leave(); act(); });
            (undo.Height, undo.Padding, undo.Margin) = (34, new Thickness(15, 0, 15, 0), new Thickness(16, 0, -8, 0));
            Ui.SetRound(undo, new CornerRadius(17));
            row.Children.Add(undo.Paint(BackgroundProperty, "GlassFill2").Paint(ForegroundProperty, "GlassInk"));
        }
        Content = new Border { CornerRadius = new CornerRadius(24), Padding = new Thickness(20, 7, 20, 7), Background = Ui.Brush(Color.FromArgb(0xF0, 0x14, 0x16, 0x1C)), BorderBrush = Ui.Brush(Color.FromArgb(0x50, 255, 255, 255)), BorderThickness = new Thickness(1), Child = row };
        _leave.Interval = TimeSpan.FromMilliseconds(Math.Clamp((told.Act is null ? 2200 : 5000) + 55 * told.Text.Length, 3500, 11000));
        _leave.Tick += (_, _) => Leave();
        MouseEnter += (_, _) => _leave.Stop();
        MouseLeave += (_, _) => { if (!_going) _leave.Start(); };
        Closed += (_, _) => { _leave.Stop(); if (_now == this) _now = null; };
        ContentRendered += (_, _) => (UIElementAutomationPeer.FromElement(words) ?? UIElementAutomationPeer.CreatePeerForElement(words))?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void Appear()
    {
        Opacity = 0;
        var display = Displays.At(Native.Cursor());
        // Already on its monitor before it is measured, which may have another scale.
        var handle = new WindowInteropHelper(this).EnsureHandle();
        Native.SetWindowPos(handle, 0, display.Work.X + display.Work.Width / 2, display.Work.Y + display.Work.Height / 2, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        Show();
        UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var area = display.Area(dpi);
        double x = area.Left + (area.Width - ActualWidth) / 2, high = area.Top + 32, low = area.Bottom - 32 - ActualHeight;
        // Below, unless there it would lie over a bar.
        double Under(double y) => _desk.Taken(new Rect(x * dpi, y * dpi, ActualWidth * dpi, ActualHeight * dpi));
        var y = Under(low) > Under(high) ? high : low;
        Native.SetWindowPos(handle, Native.HWND_TOPMOST, (int)Math.Round(x * dpi), (int)Math.Round(y * dpi), 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        Ui.Fade(this, 1, 180, 0, _desk.Hub.Settings.Animations);
        _leave.Start();
    }

    private void Leave()
    {
        if (_going) return;
        _going = true;
        _leave.Stop();
        if (!_desk.Hub.Settings.Animations) { Close(); return; }
        Ui.Fade(this, 0, 200, 0, true);
        _leave.Interval = TimeSpan.FromMilliseconds(220);
        _leave.Tick += (_, _) => Close();
        _leave.Start();
    }
}
