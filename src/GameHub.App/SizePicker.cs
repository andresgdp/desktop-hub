using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using GameHub.Core;

namespace GameHub.App;

/// <summary>Chooses how many things fit in an open bar, as they are on the screen, by pointing at them as when a table is inserted. The arrows of the keyboard work too.</summary>
public sealed class SizePicker : Button
{
    // A bar at a side of the screen is tall and narrow.
    private readonly int MostColumns, MostRows, LeastColumns;
    private readonly List<Border> _cells = [];
    private readonly TextBlock _said = Ui.Words("", 14.5, "GlassSoft");
    private readonly Action<int, int> _chosen;
    private int _columns, _rows;

    public SizePicker(int columns, int rows, bool upright, Action<int, int> chosen)
    {
        (MostColumns, MostRows, LeastColumns) = upright ? (6, 10, 1) : (14, 5, 2);
        (_columns, _rows, _chosen) = (columns, rows, chosen);
        (Style, HorizontalContentAlignment, Cursor) = (Ui.Look("TileButton"), HorizontalAlignment.Stretch, Cursors.Hand);
        var grid = new UniformGrid { Columns = MostColumns, Rows = MostRows };
        for (var i = 0; i < MostColumns * MostRows; i++)
        {
            var cell = new Border { Height = upright ? 20 : 30, CornerRadius = new CornerRadius(5), Margin = new Thickness(2.5) };
            _cells.Add(cell);
            grid.Children.Add(new Border { Background = System.Windows.Media.Brushes.Transparent, Tag = i, Child = cell });
        }
        _said.Margin = new Thickness(4, 6, 0, 0);
        Content = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(8, 8, 8, 10), Child = new StackPanel { Children = { grid, _said } } }.Paint(Border.BackgroundProperty, "GlassFill");
        PreviewMouseMove += (_, e) => { if (At(e) is { } at) Paint(at.Columns, at.Rows); };
        MouseLeave += (_, _) => Paint(_columns, _rows);
        PreviewMouseLeftButtonUp += (_, e) => { if (At(e) is { } at) Choose(at.Columns, at.Rows); };
        PreviewKeyDown += (_, e) =>
        {
            var (x, y) = e.Key switch { Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, -1), Key.Down => (0, 1), _ => (0, 0) };
            if ((x, y) == (0, 0)) return;
            e.Handled = true;
            Choose(_columns + x, _rows + y);
        };
        Paint(columns, rows);

        (int Columns, int Rows)? At(MouseEventArgs e)
        {
            var p = e.GetPosition(grid);
            if (p.X < 0 || p.Y < 0 || p.X >= grid.ActualWidth || p.Y >= grid.ActualHeight) return null;
            return (Math.Max(LeastColumns, 1 + (int)(p.X / grid.ActualWidth * MostColumns)), 1 + (int)(p.Y / grid.ActualHeight * MostRows));
        }
    }

    /// <summary>What really fits now, which the screen may have limited.</summary>
    public void Show(int columns, int rows)
    {
        (_columns, _rows) = (columns, rows);
        Paint(columns, rows);
    }

    private void Choose(int columns, int rows)
    {
        columns = Math.Clamp(columns, LeastColumns, MostColumns);
        rows = Math.Clamp(rows, 1, MostRows);
        if ((columns, rows) == (_columns, _rows)) return;
        (_columns, _rows) = (columns, rows);
        Paint(columns, rows);
        Sounds.Play(Cue.Tick);
        _chosen(columns, rows);
    }

    private void Paint(int columns, int rows)
    {
        for (var i = 0; i < _cells.Count; i++)
        {
            var on = i % MostColumns < columns && i / MostColumns < rows;
            _cells[i].Paint(Border.BackgroundProperty, on ? "GlassInk" : "GlassFill2").Opacity = on ? 0.85 : 0.6;
        }
        _said.Text = L.F($"Columnas: {columns}   Filas: {rows}");
        AutomationProperties.SetName(this, $"{L.T("Tamaño al abrirse")}: {_said.Text}");
    }
}
