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
        browse.Height = 42;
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
        var box = new CheckBox { Content = text, IsChecked = value, Style = Look("Switch") };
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
    private readonly StackPanel _foot = new();
    private readonly WrapPanel _actions = new(), _question = new() { Visibility = Visibility.Collapsed };
    private readonly string _before;
    // The pictures it had, since those found on the internet are put at once.
    private readonly (string? Cover, string? Hero, string? Logo) _pictures;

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

        _status = new TextBlock { Style = Look("FieldLabel"), Margin = new Thickness(0, 0, 0, 10), Visibility = Visibility.Collapsed };
        _status.Paint(TextBlock.ForegroundProperty, "GlassInk");
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Assertive);
        var save = Button(game is null ? L.T("Añadir juego") : L.T("Guardar cambios"), Commit, "PlayButton");
        save.Height = 44;
        save.FontSize = 15.5;
        _actions.Children.Add(save);
        var cancel = Button(L.T("Cancelar"), Discard);
        cancel.Height = 44;
        cancel.Margin = new Thickness(10, 0, 0, 0);
        _actions.Children.Add(cancel);
        foreach (var (text, act, look) in new (string, Action, string)[] { (L.T("Guardar"), Commit, "PlayButton"), (L.T("Descartar"), Discard, "QuietButton"), (L.T("Seguir editando"), () => Asking = false, "QuietButton") })
        {
            var choice = Button(text, act, look);
            (choice.MinWidth, choice.Height, choice.FontSize, choice.Margin, choice.Padding) = (0, 44, 15, new Thickness(0, 0, 8, 0), new Thickness(16, 0, 16, 0));
            _question.Children.Add(choice);
        }
        foreach (var e in new UIElement[] { _status, _actions, _question }) _foot.Children.Add(e);
        _pictures = (saved?.Cover, saved?.Hero, saved?.Logo);
        _before = Written();
        if (manual is not null)
        {
            var remove = Button(L.T("Quitar de la biblioteca"), () => { stage.CloseDrawer(); hub.RemoveManual(manual.Id); });
            remove.Margin = new Thickness(0, 24, 0, 0);
            Children.Add(remove);
        }
    }

    /// <summary>What to do with the changes. It stays in view under the panel, however long this is.</summary>
    public UIElement Foot => _foot;
    public bool Changed => Written() != _before;

    private string Written() => string.Join('\n', new[] { _title, _executable, _arguments, _cover, _hero, _logo }.Select(b => b?.Text.Trim()).Append($"{_utility?.IsChecked} {_hidden?.IsChecked}"));

    /// <summary>Instead of closing with changes, it asks what to do with them.</summary>
    public bool Asking
    {
        get => _question.Visibility == Visibility.Visible;
        set
        {
            (_question.Visibility, _actions.Visibility) = value ? (Visibility.Visible, Visibility.Collapsed) : (Visibility.Collapsed, Visibility.Visible);
            Tell(value ? L.T("Tienes cambios sin guardar.") : "");
            if (value) ((Button)_question.Children[0]).Focus();
        }
    }

    private void Tell(string text) => (_status.Text, _status.Visibility) = (text, text.Length > 0 ? Visibility.Visible : Visibility.Collapsed);

    private void Discard()
    {
        Stage.CloseDrawer();
        if (_game is null || Hub.Data.Overrides.GetValueOrDefault(_game.Id) is not { } now || (now.Cover, now.Hero, now.Logo) == _pictures) return;
        Hub.Edit(_game.Id, o => (o.Cover, o.Hero, o.Logo) = _pictures);
    }

    private void Commit()
    {
        var title = _title.Text.Trim();
        var executable = Value(_executable)?.Trim('"');
        if (executable is not null && !File.Exists(executable)) { Refuse(L.T("Ese ejecutable no existe. Revisa la ruta.")); return; }

        if (_game is null)
        {
            if (executable is null || title.Length == 0) { Refuse(L.T("Indica el nombre y el ejecutable.")); return; }
            var id = Hub.AddManual(title, executable, Value(_arguments));
            Stage.CloseDrawer();
            Stage.Select(id);
            return;
        }

        if (Hub.Data.ManualGames.FirstOrDefault(m => m.Id == _game.Id) is { } manual)
        {
            if (executable is null) { Refuse(L.T("Indica el ejecutable.")); return; }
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
            o.Cover = Hub.Keep(Value(_cover!));
            o.Hero = Hub.Keep(Value(_hero!));
            o.Logo = Hub.Keep(Value(_logo!));
            if (_utility!.IsChecked != _game.IsUtility) o.IsUtility = _utility.IsChecked;
            o.Hidden = _hidden!.IsChecked == true;
        });
    }

    private void Refuse(string why)
    {
        Asking = false;
        Tell(why);
    }

    private async Task FindAsync(Button button)
    {
        button.IsEnabled = false;
        Tell(L.T("Buscando imágenes…"));
        try
        {
            if (await Hub.FindArtworkAsync(_game!))
            {
                var o = Hub.Data.OverrideFor(_game!.Id);
                (_cover!.Text, _hero!.Text, _logo!.Text) = (o.Cover ?? "", o.Hero ?? "", o.Logo ?? "");
                Tell(L.T("Imágenes añadidas."));
            }
            else Tell(L.T("No hay imágenes con ese nombre exacto. Prueba con el título oficial en inglés o elige archivos."));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
        {
            Tell(L.T("No se pudo conectar. Comprueba tu conexión y vuelve a intentarlo."));
        }
        finally { button.IsEnabled = true; }
    }

    private static string? Value(TextBox box) => string.IsNullOrWhiteSpace(box.Text) ? null : box.Text.Trim();
}
