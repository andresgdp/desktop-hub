using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameHub.Core;

namespace GameHub.App;

/// <summary>Covers found on the internet for one game, to choose with a click.</summary>
public sealed class CoverPicker : GlassDialog
{
    private readonly Hub _hub;
    private readonly HubGame _game;
    private readonly TextBox _title;
    private readonly WrapPanel _results = new();
    private readonly TextBlock _status = Ui.Words("", 14, "GlassSoft");
    private CancellationTokenSource? _search;

    public CoverPicker(Desk desk, HubGame game) : base(desk, L.T("Elegir carátula"), 660, 640)
    {
        (_hub, _game) = (desk.Hub, game);
        _title = new TextBox { Text = game.Title, Style = Ui.Look("GlassBox") };
        AutomationProperties.SetName(_title, L.T("Título del juego"));
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        _title.KeyDown += (_, e) => { if (e.Key == Key.Enter) _ = SearchAsync(); };
        var find = Filled(L.T("Buscar"), () => _ = SearchAsync());
        find.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(find, Dock.Right);
        var top = new DockPanel { Children = { find, _title } };
        _status.Margin = new Thickness(2, 10, 0, 10);
        var file = Quiet(L.T("Usar una imagen mía…"), () => { if (Menus.PickImage() is { } path) { _hub.Edit(_game.Id, o => o.Cover = _hub.Keep(path)); Close(); } });
        var none = Quiet(L.T("Quitar la carátula"), () => { _hub.Edit(_game.Id, o => o.Cover = null); Close(); });
        none.IsEnabled = _hub.Data.Overrides.GetValueOrDefault(game.Id)?.Cover is not null;
        var bottom = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0), Children = { file, none } };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(_status, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        Body.Children.Add(new DockPanel { Children = { top, _status, bottom, Scroller(_results) } });
        ContentRendered += (_, _) => _ = SearchAsync();
        Closed += (_, _) => _search?.Cancel();
    }

    private static Button Filled(string text, Action click)
    {
        var button = Ui.Press(text, text, click);
        (button.Height, button.Padding) = (42, new Thickness(20, 0, 20, 0));
        return button.Paint(BackgroundProperty, "GlassInk").Paint(ForegroundProperty, "GlassOnInk");
    }

    private static Button Quiet(string text, Action click)
    {
        var button = Ui.Press(text, text, click);
        (button.Height, button.Padding, button.Margin) = (40, new Thickness(16, 0, 16, 0), new Thickness(0, 0, 8, 0));
        return button.Paint(BackgroundProperty, "GlassFill");
    }

    private async Task SearchAsync()
    {
        if (string.IsNullOrWhiteSpace(_title.Text)) return;
        _search?.Cancel();
        var token = (_search = new CancellationTokenSource()).Token;
        _results.Children.Clear();
        _status.Text = L.T("Buscando en las tiendas de Steam y Microsoft…");
        List<CoverChoice> found;
        try { found = await _hub.CoverChoicesAsync(_title.Text.Trim(), token); }
        catch (OperationCanceledException) { return; }
        if (token.IsCancellationRequested) return;
        _status.Text = found.Count == 0
            ? L.T("No apareció ninguna. Prueba con el título en inglés o más corto, o revisa tu conexión.")
            : L.T("Haz clic en la que más te guste.");
        foreach (var choice in found) _results.Children.Add(Card(choice));
    }

    private Button Card(CoverChoice choice)
    {
        var picture = new Border { Width = 132, Height = 198, CornerRadius = new CornerRadius(12) }.Paint(Border.BackgroundProperty, "GlassFill");
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri(choice.Preview);
        image.DecodePixelWidth = 264;
        image.EndInit();
        var brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
        picture.Child = new Border { CornerRadius = new CornerRadius(12), Background = brush };
        var name = Ui.Words(choice.Title, 13, weight: FontWeights.Medium);
        (name.TextTrimming, name.MaxHeight, name.Margin) = (TextTrimming.CharacterEllipsis, 34, new Thickness(2, 8, 2, 0));
        var source = Ui.Words(choice.Source, 12, "GlassSoft");
        source.Margin = new Thickness(2, 1, 0, 0);
        var card = Ui.Press(new StackPanel { Width = 132, Children = { picture, name, source } }, $"{choice.Title}, {choice.Source}", () => _ = UseAsync(choice), "TileButton");
        card.Margin = new Thickness(0, 0, 16, 18);
        return card;
    }

    private async Task UseAsync(CoverChoice choice)
    {
        IsEnabled = false;
        _status.Text = L.T("Guardando…");
        try
        {
            if (await _hub.UseCoverAsync(_game, choice)) { Close(); return; }
            _status.Text = L.T("Esa imagen no se pudo descargar. Prueba con otra.");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
        {
            _status.Text = L.T("No se pudo descargar. Comprueba tu conexión y vuelve a intentarlo.");
        }
        IsEnabled = true;
    }
}
