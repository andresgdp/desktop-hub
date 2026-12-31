using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GameHub.Core;

namespace GameHub.App;

/// <summary>The tasks of one day, to tick. What was left pending on other days appears today.</summary>
public sealed class TasksPage : BarPage
{
    private readonly List<TaskItem> _tasks;
    private readonly StackPanel _rows = new();
    private readonly TextBlock _title = Ui.Words("", 18, weight: FontWeights.Medium), _count = Ui.Words("", 14, "GlassSoft");
    private readonly Button _back, _next, _today;
    private readonly TextBox _new;
    private int _shift;
    private DateOnly _built;

    public TasksPage(DockWindow bar, Hub hub, HubSection section) : base(bar, hub, section)
    {
        _tasks = hub.Notes.TasksFor(section.Id);
        _back = Ui.IconPress(Ui.LeftIcon, L.T("Día anterior"), () => Go(_shift - 1), 34, 20);
        _next = Ui.IconPress(Ui.RightIcon, L.T("Día siguiente"), () => Go(_shift + 1), 34, 20);
        _today = Ui.Press(L.T("Volver a hoy"), L.T("Volver a hoy"), () => Go(0));
        (_today.Height, _today.Padding, _today.FontSize) = (30, new Thickness(12, 0, 12, 0), 13.5);
        _today.Paint(BackgroundProperty, "GlassFill");
        (_title.VerticalAlignment, _title.TextWrapping) = (VerticalAlignment.Center, TextWrapping.NoWrap);
        _count.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetLiveSetting(_count, AutomationLiveSetting.Polite);
        foreach (var e in new FrameworkElement[] { _next, _back, _count }) DockPanel.SetDock(e, Dock.Right);
        _count.Margin = new Thickness(12, 0, 8, 0);
        _title.Margin = new Thickness(4, 0, 12, 0);
        _today.HorizontalAlignment = HorizontalAlignment.Left;
        var head = new DockPanel { Height = 36, Children = { _next, _back, _count, _title, _today } };

        var (place, box) = Field("", L.T("Añade una tarea y pulsa Entrar"), 15.5, lines: false);
        _new = box;
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Add(); } };
        var add = Ui.IconPress(Ui.PlusIcon, L.T("Añadir tarea"), Add, 34, 20);
        DockPanel.SetDock(add, Dock.Right);
        (place.VerticalAlignment, box.MinHeight) = (VerticalAlignment.Center, 28);
        var entry = new Border { CornerRadius = new CornerRadius(12), Height = 44, Padding = new Thickness(12, 0, 5, 0), Margin = new Thickness(0, 12, 0, 10), Child = new DockPanel { Children = { add, place } } }.Paint(BackgroundProperty, "GlassFill");

        var list = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _rows, Focusable = false, Margin = new Thickness(0, 0, -8, 0), Padding = new Thickness(0, 0, 8, 0) };
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(entry, Dock.Top);
        Child = new DockPanel { Margin = new Thickness(20, 16, 16, 14), Children = { head, entry, list } };
        Build();
    }

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);
    private DateOnly Day => Today.AddDays(_shift);

    public override string Hint => _shift switch
    {
        0 => L.T("Lo que quede pendiente pasará a mañana"),
        < 0 => L.T("Lo que completaste ese día"),
        _ => L.T("Lo que apuntes aquí aparecerá ese día"),
    };

    /// <summary>A bar that stays open sees midnight pass. Whoever is writing is not interrupted.</summary>
    public void Refresh()
    {
        if (_built == Today || IsKeyboardFocusWithin) return;
        Build();
        Bar.Describe();
    }

    private void Go(int shift)
    {
        _shift = shift;
        Build();
        Bar.Describe();
    }

    private void Add()
    {
        // Nothing can be planned for a day that is over.
        if (_shift < 0) _shift = 0;
        if (DayTasks.Add(_tasks, _new.Text, Day) is null) { Write(_new); return; }
        _new.Text = "";
        Changed();
        Write(_new);
    }

    private void Changed()
    {
        Hub.NotesChanged();
        Build();
    }

    private void Build()
    {
        _built = Today;
        var shown = DayTasks.On(_tasks, Day, Today);
        var name = Day.ToString(L.T(Day.Year == Today.Year ? "dddd d 'de' MMMM" : "d 'de' MMMM 'de' yyyy"), L.Culture);
        _title.Text = _shift switch { 0 => L.F($"Hoy, {name}"), 1 => L.F($"Mañana, {name}"), -1 => L.F($"Ayer, {name}"), _ => char.ToUpper(name[0]) + name[1..] };
        _today.Visibility = _shift is 0 or 1 or -1 ? Visibility.Collapsed : Visibility.Visible;
        var done = shown.Count(t => t.Done is not null);
        _count.Text = shown.Count == 0 ? "" : done == shown.Count ? L.T("Todo hecho") : L.F($"{done} de {shown.Count}");
        _rows.Children.Clear();
        foreach (var task in shown) _rows.Children.Add(Row(task, shown));
        if (shown.Count > 0) return;
        var empty = Ui.Words(_shift < 0 ? L.T("Ese día no se completó ninguna tarea.") : _shift == 0 ? L.T("No hay tareas para hoy.") : L.T("Aún no hay nada para este día."), 15, "GlassSoft");
        (empty.HorizontalAlignment, empty.Margin) = (HorizontalAlignment.Center, new Thickness(0, 76, 0, 0));
        _rows.Children.Add(empty);
    }

    private FrameworkElement Row(TaskItem task, List<TaskItem> shown)
    {
        var done = task.Done is not null;
        var tick = new CheckBox { IsChecked = done, Style = Ui.Look("RoundTick"), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 9, 8, 9) };
        AutomationProperties.SetName(tick, task.Text);
        tick.Click += (_, _) =>
        {
            DayTasks.Tick(task, tick.IsChecked == true, Today);
            Changed();
            if (_shift < 0) Bar.Say(L.T("Vuelve a estar pendiente para hoy"));
        };

        var (place, box) = Field(task.Text, L.T("Tarea"), 15.5, lines: true);
        (box.AcceptsReturn, place.VerticalAlignment, place.Margin) = (false, VerticalAlignment.Center, new Thickness(0, 6, 6, 6));
        if (done) (box.TextDecorations, box.Opacity) = (TextDecorations.Strikethrough, 0.6);
        box.TextChanged += (_, _) => { task.Text = box.Text; Hub.NotesChanged(); };
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; _new.Focus(); } };
        // Clearing the text is another way to remove a task.
        box.LostKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(() => { if (string.IsNullOrWhiteSpace(task.Text) && !box.IsKeyboardFocused && _tasks.Remove(task)) Changed(); });

        var remove = Ui.IconPress(Ui.CloseIcon, L.T("Borrar tarea"), () => Remove(task), 32, 16);
        var more = Ui.IconPress(Ui.MoreIcon, L.T("Más opciones de la tarea"), () => { }, 32, 18);
        more.Click += (_, _) => Bar.Pop(Options(task, shown), more);
        var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 5, 2, 0), Opacity = 0, Children = { more, remove } };
        var late = Ui.Words(!done && task.Day < Today ? task.Day == Today.AddDays(-1) ? L.T("de ayer") : L.F($"del {task.Day.ToString(L.T("d MMM"), L.Culture)}") : "", 13, "GlassSoft");
        late.Margin = new Thickness(0, 12, 4, 0);
        DockPanel.SetDock(tick, Dock.Left);
        foreach (var e in new FrameworkElement[] { tools, late }) DockPanel.SetDock(e, Dock.Right);
        var row = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(8, 0, 0, 0), Background = System.Windows.Media.Brushes.Transparent, Child = new DockPanel { Children = { tick, tools, late, place } } };
        void Light()
        {
            var on = row.IsMouseOver || row.IsKeyboardFocusWithin;
            tools.Opacity = on ? 1 : 0;
            if (on) row.Paint(BackgroundProperty, "GlassFill"); else row.Background = System.Windows.Media.Brushes.Transparent;
        }
        row.MouseEnter += (_, _) => Light();
        row.MouseLeave += (_, _) => Light();
        row.IsKeyboardFocusWithinChanged += (_, _) => Light();
        return row;
    }

    private void Remove(TaskItem task)
    {
        _tasks.Remove(task);
        Changed();
        Bar.Say(L.T("Tarea borrada"));
    }

    private ContextMenu Options(TaskItem task, List<TaskItem> shown)
    {
        var menu = Ui.Menu();
        var at = shown.IndexOf(task);
        if (task.Done is null)
        {
            var pending = shown.Where(t => t.Done is null).ToList();
            void By(int by) { DayTasks.Step(_tasks, pending, task, by); Changed(); }
            menu.Item(L.T("Subir"), () => By(-1), at > 0);
            menu.Item(L.T("Bajar"), () => By(1), at < pending.Count - 1);
            menu.Line();
            if (_shift != 0) menu.Item(L.T("Pasar a hoy"), () => { task.Day = Today; Changed(); });
            if (_shift != 1) menu.Item(L.T("Pasar a mañana"), () => { task.Day = Today.AddDays(1); Changed(); Bar.Say(L.T("Pasada a mañana")); });
        }
        menu.Item(L.T("Borrar"), () => Remove(task));
        return menu;
    }
}
