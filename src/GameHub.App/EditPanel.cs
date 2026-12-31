using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GameHub.Core;
using Microsoft.Win32;

namespace GameHub.App;

/// <summary>Shared building blocks for the side panels.</summary>
public abstract class SidePanel : StackPanel
{
    protected SidePanel(Hub hub, StageWindow stage) { Hub = hub; Stage = stage; }
    protected Hub Hub { get; }
    protected StageWindow Stage { get; }

    protected void Title(string text) => Children.Add(new TextBlock { Text = text, Style = Look("PanelTitle") });
    protected TextBlock Label(string text)
    {
        var label = new TextBlock { Text = text, Style = Look("FieldLabel") };
        Children.Add(label);
        return label;
    }

    protected TextBox Input(string label, string? value)
    {
        Label(label);
        var box = new TextBox { Text = value ?? "" };
        AutomationProperties.SetName(box, label);
        Children.Add(box);
        return box;
    }

    protected TextBox FileInput(string label, string? value, string filter)
    {
        Label(label);
        var box = new TextBox { Text = value ?? "" };
        AutomationProperties.SetName(box, label);
        var browse = Button(L.T("Elegir…"), () =>
        {
            var dialog = new OpenFileDialog { Filter = filter };
            if (ShowDialog(dialog)) box.Text = dialog.FileName;
        });
        browse.Height = 40;
        browse.Margin = new Thickness(8, 0, 0, 0);
        AutomationProperties.SetName(browse, L.F($"Elegir: {label}"));
        DockPanel.SetDock(browse, Dock.Right);
        Children.Add(new DockPanel { Children = { browse, box } });
        return box;
    }

    protected bool ShowDialog(CommonDialog dialog)
    {
        Stage.DialogOpen = true;
        try { return dialog.ShowDialog(Stage) == true; }
        finally { Stage.DialogOpen = false; Stage.Activate(); }
    }

    protected CheckBox Check(string text, bool value, Action<bool>? changed = null)
    {
        var box = new CheckBox { Content = text, IsChecked = value };
        if (changed is not null) box.Click += (_, _) => changed(box.IsChecked == true);
        Children.Add(box);
        return box;
    }

    protected void Choices<T>(string label, T current, Action<T> changed, params (string Name, T Value)[] options)
    {
        Label(label);
        var panel = new WrapPanel();
        foreach (var (name, value) in options)
        {
            var option = new RadioButton
            {
                Content = name, GroupName = label, Style = Look("Choice"),
                IsChecked = EqualityComparer<T>.Default.Equals(current, value),
            };
            option.Click += (_, _) => changed(value);
            panel.Children.Add(option);
        }
        Children.Add(panel);
    }

    protected static Button Button(string text, Action click, string style = "QuietButton")
    {
        var button = new Button { Content = text, Style = Look(style) };
        button.Click += (_, _) => click();
        return button;
    }

    protected static Style Look(string key) => (Style)Application.Current.Resources[key];
}

/// <summary>Edits a game, or adds one when there is no game yet.</summary>
public sealed class EditPanel : SidePanel
{
    private static string Programs => $"{L.T("Programas")}|*.exe;*.lnk;*.bat|{L.T("Todos los archivos")}|*.*";
    private static string Pictures => $"{L.T("Imágenes")}|*.jpg;*.jpeg;*.png;*.bmp|{L.T("Todos los archivos")}|*.*";
    private readonly HubGame? _game;
    private readonly TextBox _title, _executable, _arguments;
    private readonly TextBox? _cover, _hero, _logo;
    private readonly CheckBox? _utility, _hidden;
    private readonly TextBlock _status;

    public EditPanel(Hub hub, StageWindow stage, HubGame? game) : base(hub, stage)
    {
        _game = game;
        var saved = game is null ? null : hub.Data.Overrides.GetValueOrDefault(game.Id);
        var manual = hub.Data.ManualGames.FirstOrDefault(m => m.Id == game?.Id);

        Title(game is null ? L.T("Añadir juego") : L.T("Editar juego"));
        _title = Input(L.T("Nombre"), game?.Title);
        _executable = FileInput(
            game is null || manual is not null ? L.T("Ejecutable") : L.T("Ejecutable propio (vacío: el detectado)"),
            manual?.Executable ?? saved?.Executable, Programs);
        _arguments = Input(L.T("Argumentos (opcional)"), manual?.Arguments ?? saved?.Arguments);

        if (game is null)
        {
            _executable.TextChanged += (_, _) =>
            {
                if (_title.Text.Length == 0 && File.Exists(_executable.Text)) _title.Text = Path.GetFileNameWithoutExtension(_executable.Text);
            };
        }
        else
        {
            _cover = FileInput(L.T("Portada"), saved?.Cover, Pictures);
            _hero = FileInput(L.T("Fondo"), saved?.Hero, Pictures);
            _logo = FileInput(L.T("Logotipo"), saved?.Logo, Pictures);
            var find = Button(L.T("Buscar imágenes en internet"), () => { });
            find.Margin = new Thickness(0, 14, 0, 0);
            find.Click += async (_, _) => await FindAsync(find);
            Children.Add(find);
            Label(L.T("Solo se envía el nombre del juego a las tiendas de Steam y Microsoft. En los de Epic se usan las direcciones que guarda su launcher."));
            _utility = Check(L.T("Es una utilidad, no un juego"), game.IsUtility);
            _hidden = Check(L.T("Ocultar de la biblioteca"), game.Hidden);
        }

        _status = Label("");
        _status.Foreground = (System.Windows.Media.Brush)Application.Current.Resources["Ink"];
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Assertive);
        var actions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        var save = Button(game is null ? L.T("Añadir juego") : L.T("Guardar cambios"), Commit, "PlayButton");
        save.Height = 48;
        save.FontSize = 17;
        actions.Children.Add(save);
        var cancel = Button(L.T("Cancelar"), stage.CloseDrawer);
        cancel.Height = 48;
        cancel.Margin = new Thickness(10, 0, 0, 0);
        actions.Children.Add(cancel);
        Children.Add(actions);
        if (manual is not null)
        {
            var remove = Button(L.T("Quitar de la biblioteca"), () => { stage.CloseDrawer(); hub.RemoveManual(manual.Id); });
            remove.Margin = new Thickness(0, 24, 0, 0);
            Children.Add(remove);
        }
    }

    private void Commit()
    {
        var title = _title.Text.Trim();
        var executable = Value(_executable)?.Trim('"');
        if (executable is not null && !File.Exists(executable)) { _status.Text = L.T("Ese ejecutable no existe. Revisa la ruta."); return; }

        if (_game is null)
        {
            if (executable is null || title.Length == 0) { _status.Text = L.T("Indica el nombre y el ejecutable."); return; }
            var id = Hub.AddManual(title, executable, Value(_arguments));
            Stage.CloseDrawer();
            Stage.Select(id);
            return;
        }

        if (Hub.Data.ManualGames.FirstOrDefault(m => m.Id == _game.Id) is { } manual)
        {
            if (executable is null) { _status.Text = L.T("Indica el ejecutable."); return; }
            manual.Executable = executable;
            manual.Arguments = Value(_arguments);
            executable = null;
        }
        Stage.CloseDrawer();
        Hub.Edit(_game.Id, o =>
        {
            if (title != _game.Title) o.Title = title.Length == 0 ? null : title;
            o.Executable = executable;
            o.Arguments = executable is null ? null : Value(_arguments);
            o.Cover = Value(_cover!);
            o.Hero = Value(_hero!);
            o.Logo = Value(_logo!);
            if (_utility!.IsChecked != _game.IsUtility) o.IsUtility = _utility.IsChecked;
            o.Hidden = _hidden!.IsChecked == true;
        });
    }

    private async Task FindAsync(Button button)
    {
        button.IsEnabled = false;
        _status.Text = L.T("Buscando imágenes…");
        try
        {
            if (await Hub.FindArtworkAsync(_game!))
            {
                var o = Hub.Data.OverrideFor(_game!.Id);
                (_cover!.Text, _hero!.Text, _logo!.Text) = (o.Cover ?? "", o.Hero ?? "", o.Logo ?? "");
                _status.Text = L.T("Imágenes añadidas.");
            }
            else _status.Text = L.T("No hay imágenes con ese nombre exacto. Prueba con el título oficial en inglés o elige archivos.");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
        {
            _status.Text = L.T("No se pudo conectar. Comprueba tu conexión y vuelve a intentarlo.");
        }
        finally { button.IsEnabled = true; }
    }

    private static string? Value(TextBox box) => string.IsNullOrWhiteSpace(box.Text) ? null : box.Text.Trim();
}
