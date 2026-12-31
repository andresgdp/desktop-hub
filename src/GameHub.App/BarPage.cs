using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GameHub.Core;

namespace GameHub.App;

/// <summary>
/// A tab whose tray holds something to write on instead of tiles: a board or a list of tasks. It lies on a sheet of
/// the same glass as its bar, only deeper, so that white letters and ink read well over any wallpaper.
/// </summary>
public abstract class BarPage : Border
{
    /// <summary>The colour of the glass, as deep as white letters need.</summary>
    protected Color Deep { get; private set; } = Color.FromRgb(0x12, 0x14, 0x19);

    protected BarPage(DockWindow bar, Hub hub, HubSection section)
    {
        (Bar, Hub, SectionId) = (bar, hub, section.Id);
        Ui.Tone(Resources, light: false);
        Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = Ui.Look("ThinScroll");
        (CornerRadius, Background) = (new CornerRadius(18), Ui.Brush(Color.FromArgb(0xC4, Deep.R, Deep.G, Deep.B)));
        // The menu of the bar is not wanted over something one is writing.
        MouseRightButtonUp += (_, e) => e.Handled = true;
        PreviewMouseLeftButtonDown += (_, e) => { if (BoxAt(e.OriginalSource) is not null) Bar.Listen(); };
        PreviewMouseRightButtonUp += (_, e) =>
        {
            if (BoxAt(e.OriginalSource) is not { } box) return;
            e.Handled = true;
            Bar.Listen();
            box.Focus();
            var menu = Ui.Menu();
            menu.Item(L.T("Cortar"), box.Cut, box.SelectionLength > 0);
            menu.Item(L.T("Copiar"), box.Copy, box.SelectionLength > 0);
            menu.Item(L.T("Pegar"), box.Paste);
            Bar.Pop(menu, box);
        };
    }

    /// <summary>Takes the colour of the glass. The brighter the pane, the more of it the sheet needs to stay readable.</summary>
    public void Wear(Color glass, double light)
    {
        var part = Math.Min(1, 62.0 / Math.Max((byte)1, Math.Max(glass.R, Math.Max(glass.G, glass.B))));
        Deep = Color.FromRgb((byte)(glass.R * part), (byte)(glass.G * part), (byte)(glass.B * part));
        Background = Ui.Brush(Color.FromArgb((byte)(255 * Legible.Sheet(light, Math.Max(Deep.R, Math.Max(Deep.G, Deep.B)) / 255.0)), Deep.R, Deep.G, Deep.B));
        Worn();
    }

    protected virtual void Worn() { }

    protected DockWindow Bar { get; }
    protected Hub Hub { get; }
    public string SectionId { get; }
    /// <summary>What the line under the page says.</summary>
    public abstract string Hint { get; }
    /// <summary>Something is being dragged or drawn: the bar must not close even if the pointer leaves it.</summary>
    public bool Busy => IsMouseCaptureWithin || IsStylusCaptureWithin;

    public static bool Suits(HubSection? section) => section?.Kind is SectionKind.Board or SectionKind.Tasks;
    public static Size SizeOf(SectionKind kind) => kind == SectionKind.Board ? new Size(820, 440) : new Size(560, 440);
    public static BarPage For(DockWindow bar, Hub hub, HubSection section) =>
        section.Kind == SectionKind.Board ? new BoardPage(bar, hub, section) : new TasksPage(bar, hub, section);

    protected static TextBox? BoxAt(object source)
    {
        for (var at = source as DependencyObject; at is not null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
            if (at is TextBox box) return box;
        return null;
    }

    /// <summary>Takes the keyboard and puts the caret in a box that may have just been added.</summary>
    protected void Write(TextBox box)
    {
        Bar.Listen();
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => { box.Focus(); box.CaretIndex = box.Text.Length; });
    }

    /// <summary>A box without a frame, with a hint while it is empty.</summary>
    protected static (Grid Place, TextBox Box) Field(string text, string hint, double size, bool lines)
    {
        var box = new TextBox { Text = text, Style = Ui.Look("BareBox"), FontSize = size, Height = double.NaN, ContextMenu = null, MinHeight = size * 1.5 };
        AutomationProperties.SetName(box, hint);
        if (lines) (box.TextWrapping, box.AcceptsReturn) = (TextWrapping.Wrap, true);
        var words = Ui.Words(hint, size, "GlassSoft");
        (words.IsHitTestVisible, words.Opacity, words.Margin, words.TextWrapping) = (false, 0.75, new Thickness(3, 0, 0, 0), TextWrapping.NoWrap);
        words.VerticalAlignment = VerticalAlignment.Center;
        void See() => words.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        box.TextChanged += (_, _) => See();
        See();
        return (new Grid { Children = { words, box } }, box);
    }
}
