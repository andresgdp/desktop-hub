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
    private readonly System.Windows.Controls.Primitives.ToggleButton _daily;
    private readonly Button _month;
    private readonly ScrollViewer _list;
    private readonly Grid _calendar = new() { Visibility = Visibility.Collapsed };
    private readonly Border _entry;
    // The first day of the month in view while the calendar is open.
    private DateOnly? _seen;
    private int _shift;
    private DateOnly _built;

    public TasksPage(DockWindow bar, Hub hub, HubSection section) : base(bar, hub, section)
    {
        _tasks = hub.Notes.TasksFor(section.Id);
        _back = Ui.IconPress(Ui.LeftIcon, L.T("Anterior"), () => Turn(-1), 34, 20);
        _next = Ui.IconPress(Ui.RightIcon, L.T("Siguiente"), () => Turn(1), 34, 20);
        _month = Ui.IconPress(Ui.DayIcon, L.T("Calendario"), () => { _seen = _seen is null ? new DateOnly(Day.Year, Day.Month, 1) : null; Build(); }, 34, 20);
        _today = Ui.Press(L.T("Volver a hoy"), L.T("Volver a hoy"), () => Go(0));
        (_today.Height, _today.Padding, _today.FontSize) = (30, new Thickness(12, 0, 12, 0), 13.5);
        _today.Paint(BackgroundProperty, "GlassFill");
        (_title.VerticalAlignment, _title.TextWrapping) = (VerticalAlignment.Center, TextWrapping.NoWrap);
        _count.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetLiveSetting(_count, AutomationLiveSetting.Polite);
        foreach (var e in new FrameworkElement[] { _month, _next, _back, _count }) DockPanel.SetDock(e, Dock.Right);
        _count.Margin = new Thickness(12, 0, 8, 0);
        _title.Margin = new Thickness(4, 0, 12, 0);
        _today.HorizontalAlignment = HorizontalAlignment.Left;
        var head = new DockPanel { Height = 36, Children = { _month, _next, _back, _count, _title, _today } };

        var (place, box) = Field("", L.T("Añade una tarea y pulsa Entrar"), 15.5, lines: false);
        _new = box;
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Add(); } };
        var add = Ui.IconPress(Ui.PlusIcon, L.T("Añadir tarea"), Add, 34, 20);
        DockPanel.SetDock(add, Dock.Right);
        _daily = new System.Windows.Controls.Primitives.ToggleButton { Content = Ui.Icon(Ui.RepeatIcon, 19), Style = Ui.Look("GlassButton"), Width = 34, Height = 34, ToolTip = L.T("Repetir cada día") };
        AutomationProperties.SetName(_daily, L.T("Repetir cada día"));
        Ui.SetRound(_daily, new CornerRadius(17));
        void Lit() { if (_daily.IsChecked == true) _daily.Paint(BackgroundProperty, "GlassInk").Paint(Control.ForegroundProperty, "GlassOnInk"); else { _daily.Background = System.Windows.Media.Brushes.Transparent; _daily.Paint(Control.ForegroundProperty, "GlassSoft"); } }
        _daily.Checked += (_, _) => { Lit(); Bar.Say(L.T("La próxima tarea se repetirá cada día")); };
        _daily.Unchecked += (_, _) => Lit();
        Lit();
        DockPanel.SetDock(_daily, Dock.Right);
        (place.VerticalAlignment, box.MinHeight) = (VerticalAlignment.Center, 28);
        _entry = new Border { CornerRadius = new CornerRadius(12), Height = 44, Padding = new Thickness(12, 0, 5, 0), Margin = new Thickness(0, 12, 0, 10), Child = new DockPanel { Children = { add, _daily, place } } }.Paint(BackgroundProperty, "GlassFill");

        _list = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _rows, Focusable = false, Margin = new Thickness(0, 0, -8, 0), Padding = new Thickness(0, 0, 8, 0) };
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(_entry, Dock.Top);
        Child = new DockPanel { Margin = new Thickness(20, 16, 16, 14), Children = { head, _entry, new Grid { Children = { _list, _calendar } } } };
        Build();
    }

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);
    private DateOnly Day => Today.AddDays(_shift);

    public override string Hint => _seen is not null ? L.T("Elige un día para ver sus tareas") : _shift switch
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

    private void Turn(int by)
    {
        if (_seen is not { } month) { Go(_shift + by); return; }
        _seen = month.AddMonths(by);
        Build();
    }

    private void Go(int shift)
    {
        (_shift, _seen) = (shift, null);
        Build();
        Bar.Describe();
    }

    private void Add()
    {
        // Nothing can be planned for a day that is over.
        if (_shift < 0) _shift = 0;
        if (DayTasks.Add(_tasks, _new.Text, Day, _daily.IsChecked == true) is null) { Write(_new); return; }
        Sounds.Play(Cue.Note);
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
        var picking = _seen is not null;
        (_list.Visibility, _entry.Visibility, _calendar.Visibility) = picking ? (Visibility.Collapsed, Visibility.Collapsed, Visibility.Visible) : (Visibility.Visible, Visibility.Visible, Visibility.Collapsed);
        if (picking) _month.Paint(BackgroundProperty, "GlassFill2"); else _month.Background = System.Windows.Media.Brushes.Transparent;
        if (_seen is { } month)
        {
            var called = month.ToString("Y", L.Culture);
            _title.Text = char.ToUpper(called[0]) + called[1..];
            (_count.Text, _today.Visibility) = ("", Visibility.Visible);
            BuildMonth(month);
            return;
        }
        _title.Text = _shift switch { 0 => L.F($"Hoy, {name}"), 1 => L.F($"Mañana, {name}"), -1 => L.F($"Ayer, {name}"), _ => char.ToUpper(name[0]) + name[1..] };
        _today.Visibility = _shift is 0 or 1 or -1 ? Visibility.Collapsed : Visibility.Visible;
        var done = shown.Count(t => DayTasks.IsDone(t, Day));
        _count.Text = shown.Count == 0 ? "" : done == shown.Count ? L.T("Todo hecho") : L.F($"{done} de {shown.Count}");
        _rows.Children.Clear();
        // The habits of every day go apart from what only this one asks for.
        List<TaskItem> daily = shown.Where(t => t.Daily).ToList(), once = shown.Where(t => !t.Daily).ToList();
        if (daily.Count > 0) _rows.Children.Add(Group(Ui.RepeatIcon, L.T("Cada día"), $"{daily.Count(t => DayTasks.IsDone(t, Day))}/{daily.Count}"));
        foreach (var task in daily) _rows.Children.Add(Row(task, daily));
        if (daily.Count > 0 && once.Count > 0) _rows.Children.Add(Group(Ui.DayIcon, _shift == 0 ? L.T("Solo hoy") : L.T("Solo ese día"), ""));
        foreach (var task in once) _rows.Children.Add(Row(task, once));
        if (shown.Count > 0) return;
        var empty = Ui.Words(_shift < 0 ? L.T("Ese día no se completó ninguna tarea.") : _shift == 0 ? L.T("No hay tareas para hoy.") : L.T("Aún no hay nada para este día."), 15, "GlassSoft");
        (empty.HorizontalAlignment, empty.Margin) = (HorizontalAlignment.Center, new Thickness(0, 76, 0, 0));
        _rows.Children.Add(empty);
    }

    private static FrameworkElement Group(string sign, string name, string count)
    {
        var drawing = Ui.Icon(sign, 16, 1.4);
        drawing.Paint(System.Windows.Documents.TextElement.ForegroundProperty, "GlassSoft").Margin = new Thickness(0, 0, 7, 0);
        var (words, sum) = (Ui.Words(name, 13, "GlassSoft", FontWeights.Medium), Ui.Words(count, 13, "GlassSoft"));
        sum.Margin = new Thickness(8, 0, 0, 0);
        return new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 6, 0, 3), Children = { drawing, words, sum } };
    }

    /// <summary>The month, with a dot for each task of a day: full while it is pending, faint once it is done.</summary>
    private void BuildMonth(DateOnly month)
    {
        _calendar.Children.Clear();
        _calendar.RowDefinitions.Clear();
        _calendar.ColumnDefinitions.Clear();
        var first = (int)L.Culture.DateTimeFormat.FirstDayOfWeek;
        var before = ((int)month.DayOfWeek - first + 7) % 7;
        var days = DateTime.DaysInMonth(month.Year, month.Month);
        for (var i = 0; i < 7; i++) _calendar.ColumnDefinitions.Add(new ColumnDefinition());
        for (var i = 0; i <= (before + days + 6) / 7; i++) _calendar.RowDefinitions.Add(new RowDefinition { Height = i == 0 ? new GridLength(28) : new GridLength(1, GridUnitType.Star) });
        void Put(FrameworkElement e, int row, int column) { Grid.SetRow(e, row); Grid.SetColumn(e, column); _calendar.Children.Add(e); }
        for (var i = 0; i < 7; i++)
        {
            var name = Ui.Words(L.Culture.DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)((first + i) % 7)).TrimEnd('.'), 13, "GlassSoft");
            (name.HorizontalAlignment, name.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
            Put(name, 0, i);
        }
        for (var n = 0; n < days; n++)
        {
            var day = month.AddDays(n);
            var now = day == Today;
            // Those of every day would put the same dot everywhere: ahead, only what belongs to that day counts.
            var tasks = DayTasks.On(_tasks, day, Today).Where(t => !t.Daily || day <= Today).ToList();
            var number = new TextBlock { Text = day.Day.ToString(L.Culture), FontFamily = Widgets.Sans, FontSize = 15, FontWeight = now ? FontWeights.Bold : FontWeights.Normal, HorizontalAlignment = HorizontalAlignment.Center };
            var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Height = 5, Margin = new Thickness(0, 3, 0, 0) };
            foreach (var task in tasks.Take(4))
            {
                var dot = new Border { Width = 5, Height = 5, CornerRadius = new CornerRadius(2.5), Margin = new Thickness(1.5, 0, 1.5, 0), Opacity = DayTasks.IsDone(task, day) ? 0.45 : 1 };
                dots.Children.Add(dot.Paint(BackgroundProperty, now ? "GlassOnInk" : "GlassInk"));
            }
            var pick = Ui.Press(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { number, dots } }, day.ToString("D", L.Culture) + (tasks.Count > 0 ? ", " + L.F($"tareas: {tasks.Count}") : ""), () => Go(day.DayNumber - Today.DayNumber));
            (pick.Margin, pick.Padding) = (new Thickness(2), default);
            Ui.SetRound(pick, new CornerRadius(11));
            if (now) pick.Paint(BackgroundProperty, "GlassInk").Paint(Control.ForegroundProperty, "GlassOnInk");
            else if (day == Day) pick.Paint(BackgroundProperty, "GlassFill2").Paint(Control.ForegroundProperty, "GlassInk");
            else if (day < Today) pick.Paint(Control.ForegroundProperty, "GlassSoft");
            Put(pick, 1 + (before + n) / 7, (before + n) % 7);
        }
    }

    /// <summary>How the last seven days of a daily task went, ending in the one in view.</summary>
    private FrameworkElement Week(TaskItem task)
    {
        var week = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 17, 8, 0), ToolTip = L.T("Los últimos siete días") };
        for (var i = 6; i >= 0; i--)
        {
            var on = task.DoneOn.Contains(Day.AddDays(-i));
            week.Children.Add(new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(1.5, 0, 1.5, 0), Opacity = on ? 1 : 0.7 }.Paint(BackgroundProperty, on ? "GlassInk" : "GlassFill2"));
        }
        return week;
    }

    private FrameworkElement Row(TaskItem task, List<TaskItem> shown)
    {
        var done = DayTasks.IsDone(task, Day);
        var tick = new CheckBox { IsChecked = done, Style = Ui.Look("RoundTick"), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 9, 8, 9) };
        AutomationProperties.SetName(tick, task.Text);
        tick.Click += (_, _) =>
        {
            Sounds.Play(tick.IsChecked == true ? Cue.Done : Cue.Undo);
            DayTasks.Tick(task, tick.IsChecked == true, Today, Day);
            Changed();
            if (_shift < 0 && !task.Daily) Bar.Say(L.T("Vuelve a estar pendiente para hoy"));
        };

        var (place, box) = Field(task.Text, L.T("Tarea"), 15.5, lines: true);
        (box.AcceptsReturn, place.VerticalAlignment, place.Margin) = (false, VerticalAlignment.Center, new Thickness(0, 6, 6, 6));
        if (done) (box.TextDecorations, box.Opacity) = (TextDecorations.Strikethrough, 0.6);
        var was = task.Text;
        box.TextChanged += (_, _) => { task.Text = box.Text; Hub.NotesChanged(); };
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; _new.Focus(); } };
        // Clearing the text is another way to remove a task.
        box.LostKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(() => { if (string.IsNullOrWhiteSpace(task.Text) && !box.IsKeyboardFocused && _tasks.Contains(task)) { task.Text = was; Remove(task); } });

        var remove = Ui.IconPress(Ui.CloseIcon, L.T("Borrar tarea"), () => Remove(task), 32, 16);
        var more = Ui.IconPress(Ui.MoreIcon, L.T("Más opciones de la tarea"), () => { }, 32, 18);
        more.Click += (_, _) => Bar.Pop(Options(task, shown, () => Write(box)), more);
        var edit = Ui.IconPress(Ui.PenIcon, L.T("Editar tarea"), () => Write(box), 32, 17);
        var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 5, 2, 0), Opacity = 0, Children = { edit, more, remove } };
        FrameworkElement late = task.Daily ? Week(task) : Ui.Words(!done && task.Day < Today ? task.Day == Today.AddDays(-1) ? L.T("de ayer") : L.F($"del {task.Day.ToString(L.T("d MMM"), L.Culture)}") : "", 13, "GlassSoft");
        if (!task.Daily) late.Margin = new Thickness(0, 12, 4, 0);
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
        var at = _tasks.IndexOf(task);
        if (at < 0) return;
        _tasks.RemoveAt(at);
        Changed();
        Hub.Undoable(L.T("Tarea borrada"), () =>
        {
            _tasks.Insert(Math.Min(at, _tasks.Count), task);
            Hub.NotesChanged();
            Desk.Current?.RenewPages();
        });
    }

    public void Renew() => Build();

    private ContextMenu Options(TaskItem task, List<TaskItem> shown, Action edit)
    {
        var menu = Ui.Menu();
        var at = shown.IndexOf(task);
        menu.Item(L.T("Editar"), edit);
        menu.Item(L.T("Repetir cada día"), () => { DayTasks.Repeat(task, !task.Daily, Today); Changed(); }, ticked: task.Daily);
        if (!DayTasks.IsDone(task, Day))
        {
            var pending = shown.Where(t => !DayTasks.IsDone(t, Day)).ToList();
            void By(int by) { DayTasks.Step(_tasks, pending, task, by); Changed(); }
            menu.Item(L.T("Subir"), () => By(-1), at > 0);
            menu.Item(L.T("Bajar"), () => By(1), at < pending.Count - 1);
            menu.Line();
            if (_shift != 0 && !task.Daily) menu.Item(L.T("Pasar a hoy"), () => { task.Day = Today; Changed(); });
            if (_shift != 1 && !task.Daily) menu.Item(L.T("Pasar a mañana"), () => { task.Day = Today.AddDays(1); Changed(); Bar.Say(L.T("Pasada a mañana")); });
        }
        menu.Item(L.T("Borrar"), () => Remove(task));
        return menu;
    }
}
