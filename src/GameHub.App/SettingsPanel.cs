using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using GameHub.Core;
using GameHub.Core.Detection;
using Microsoft.Win32;

namespace GameHub.App;

public sealed class SettingsPanel : SidePanel
{
    public SettingsPanel(Hub hub, StageWindow stage) : base(hub, stage)
    {
        var s = hub.Settings;
        Title("Ajustes");

        Check("Mostrar la franja en el escritorio", s.StripVisible, v => hub.ChangeSettings(x => x.StripVisible = v));
        Check("Animaciones", s.Animations, v => hub.ChangeSettings(x => x.Animations = v));
        Check("Iniciar con Windows", hub.StartsWithWindows, v => hub.StartsWithWindows = v);

        Choices("Posición de la franja", s.StripEdge, v => hub.ChangeSettings(x => x.StripEdge = v),
            ("Abajo", StripEdge.Bottom), ("Arriba", StripEdge.Top));
        Choices("Tamaño de la franja", s.StripHeight, v => hub.ChangeSettings(x => x.StripHeight = v),
            ("Compacta", 148d), ("Normal", 184d), ("Grande", 240d));
        Choices("Tamaño de la biblioteca (al volver a abrirla)", s.StageSize, v => hub.ChangeSettings(x => x.StageSize = v),
            ("Panel", StageSize.Panel), ("Todo el escritorio", StageSize.FullArea));
        Choices("Orden", s.Sort, v => hub.ChangeSettings(x => x.Sort = v),
            ("Recientes", SortMode.Recent), ("Nombre", SortMode.Name), ("Más jugados", SortMode.MostPlayed));
        Choices("Color de acento", s.FixedAccent, v => hub.ChangeSettings(x => x.FixedAccent = v),
            ("El de cada juego", null), ("Azul", "#7FB2FF"), ("Verde", "#7ED9A3"), ("Coral", "#FF9A85"), ("Violeta", "#BFA2FF"));

        var accounts = SteamAccounts.List();
        if (accounts.Count > 1)
        {
            Label("Cuenta de Steam para el tiempo jugado");
            var combo = new ComboBox { Height = 38, FontSize = 15, VerticalContentAlignment = VerticalAlignment.Center };
            combo.Items.Add(new ComboBoxItem { Content = "La última que se usó" });
            foreach (var a in accounts) combo.Items.Add(new ComboBoxItem { Content = a.Name, Tag = a.Id });
            combo.SelectedIndex = Math.Max(0, combo.Items.Cast<ComboBoxItem>().ToList().FindIndex(i => (string?)i.Tag == s.SteamAccount));
            combo.SelectionChanged += (_, _) =>
            {
                hub.ChangeSettings(x => x.SteamAccount = (string?)((ComboBoxItem)combo.SelectedItem).Tag);
                _ = hub.RescanAsync();
            };
            Children.Add(combo);
        }

        Label("Carpeta de juegos");
        var folder = new TextBlock { Text = hub.GamesFolder, FontSize = 15, TextWrapping = TextWrapping.Wrap, Foreground = (System.Windows.Media.Brush)Application.Current.Resources["Ink"], Margin = new Thickness(0, 0, 0, 10) };
        Children.Add(folder);
        Add(Button("Cambiar carpeta", () =>
        {
            var dialog = new OpenFolderDialog { InitialDirectory = hub.GamesFolder };
            if (!ShowDialog(dialog)) return;
            hub.ChangeSettings(x => x.GamesFolder = dialog.FolderName);
            folder.Text = dialog.FolderName;
            _ = hub.RescanAsync();
        }));

        Label("Biblioteca");
        var status = new TextBlock { Style = Look("FieldLabel"), Margin = new Thickness(0, 0, 0, 10), Text = hub.ScanErrors.Count == 0 ? "" : string.Join("\n", hub.ScanErrors) };
        Button rescan = null!;
        rescan = Button("Volver a detectar juegos", async () =>
        {
            rescan.IsEnabled = false;
            await hub.RescanAsync();
            rescan.IsEnabled = true;
            status.Text = $"{hub.Games.Count(g => !g.IsUtility)} juegos encontrados.";
        });
        Add(rescan);
        Button complete = null!;
        complete = Button("Completar imágenes que faltan", async () =>
        {
            complete.IsEnabled = false;
            var missing = hub.Games.Where(g => !g.IsUtility && !g.Hidden && g.Artwork.Cover is null).ToList();
            var found = 0;
            try
            {
                for (var i = 0; i < missing.Count; i++)
                {
                    status.Text = $"Buscando {i + 1} de {missing.Count}: {missing[i].Title}";
                    if (await hub.FindArtworkAsync(missing[i])) found++;
                }
                status.Text = $"Imágenes encontradas para {found} de {missing.Count} juegos.";
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.IO.IOException)
            {
                status.Text = "No se pudo conectar. Comprueba tu conexión y vuelve a intentarlo.";
            }
            complete.IsEnabled = true;
        });
        Add(complete);
        Children.Add(status);
        Label("Al completar imágenes se envía el nombre de esos juegos a la tienda de Steam.");
        if (!StripWindow.HotkeyWorks) Label("Otro programa ya usa Ctrl+Alt+G, así que el atajo no está disponible.");
        Add(Button("Abrir carpeta de datos", hub.OpenDataFolder));
        Add(Button("Cerrar Desktop Game Hub", Application.Current.Shutdown));
    }

    private void Add(Button button)
    {
        button.HorizontalAlignment = HorizontalAlignment.Left;
        button.Margin = new Thickness(0, 0, 0, 10);
        Children.Add(button);
    }
}
