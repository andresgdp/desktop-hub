using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GameHub.Core;

namespace GameHub.App;

/// <summary>
/// A tab whose tray holds something to write on instead of tiles: a board or a list of tasks. It lies on a slate
/// that is always dark, so that what was drawn or written reads the same over any wallpaper.
/// </summary>
public abstract class BarPage : Border
{
    /// <summary>Colour of the slate, and the one the first pen uses.</summary>
    protected static readonly Color Slate = Color.FromArgb(0xC4, 0x12, 0x14, 0x19);

    protected BarPage(DockWindow bar, Hub hub, HubSection section)
    {
        (Bar, Hub, SectionId) = (bar, hub, section.Id);
        Ui.Tone(Resources, light: false);
        Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = Ui.Look("ThinScroll");
        (CornerRadius, Background) = (new CornerRadius(18), Ui.Brush(Slate));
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
