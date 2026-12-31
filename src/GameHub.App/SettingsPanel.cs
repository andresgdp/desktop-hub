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
        Title(L.T("Ajustes"));

        Check(L.T("Animaciones"), s.Animations, v => hub.ChangeSettings(x => x.Animations = v));
        Check(L.T("Abrir con Windows"), hub.StartsWithWindows, v => hub.StartsWithWindows = v);

        Choices(L.T("La biblioteca aparece desde"), s.StripEdge, v => hub.ChangeSettings(x => x.StripEdge = v),
            (L.T("Abajo"), StripEdge.Bottom), (L.T("Arriba"), StripEdge.Top));
        Choices(L.T("Tamaño de la biblioteca (al volver a abrirla)"), s.StageSize, v => hub.ChangeSettings(x => x.StageSize = v),
            (L.T("Panel"), StageSize.Panel), (L.T("Todo el escritorio"), StageSize.FullArea));
        Choices(L.T("Orden"), s.Sort, v => hub.ChangeSettings(x => x.Sort = v),
            (L.T("Recientes"), SortMode.Recent), (L.T("Nombre"), SortMode.Name), (L.T("Más jugados"), SortMode.MostPlayed));
        Choices(L.T("Color de acento"), s.FixedAccent, v => hub.ChangeSettings(x => x.FixedAccent = v),
            (L.T("El de cada juego"), null), (L.T("Azul"), "#7FB2FF"), (L.T("Verde"), "#7ED9A3"), (L.T("Coral"), "#FF9A85"), (L.T("Violeta"), "#BFA2FF"));

        var accounts = SteamAccounts.List();
        if (accounts.Count > 1)
        {
            Choices(L.T("Cuenta de Steam para el tiempo jugado"), s.SteamAccount, id => { hub.ChangeSettings(x => x.SteamAccount = id); _ = hub.RescanAsync(); },
                [(L.T("La última que se usó"), null), .. accounts.Select(a => (a.Name, (string?)a.Id))]);
        }

        Label(L.T("Carpeta de juegos"));
        var folder = new TextBlock { Text = hub.GamesFolder, FontFamily = Widgets.Sans, FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) }.Paint(TextBlock.ForegroundProperty, "GlassInk");
        Children.Add(folder);
        Add(Button(L.T("Cambiar carpeta"), () =>
        {
            var dialog = new OpenFolderDialog { InitialDirectory = hub.GamesFolder };
            if (!ShowDialog(dialog)) return;
            hub.ChangeSettings(x => x.GamesFolder = dialog.FolderName);
            folder.Text = dialog.FolderName;
            _ = hub.RescanAsync();
        }));

        Label(L.T("Biblioteca"));
        var status = new TextBlock { Style = Look("FieldLabel"), Margin = new Thickness(0, 0, 0, 10), Text = hub.ScanErrors.Count == 0 ? "" : string.Join("\n", hub.ScanErrors) };
        Button rescan = null!;
        rescan = Button(L.T("Volver a detectar juegos"), async () =>
        {
            rescan.IsEnabled = false;
            await hub.RescanAsync();
            rescan.IsEnabled = true;
            status.Text = L.F($"{hub.Games.Count(g => !g.IsUtility)} juegos encontrados.");
        });
        Add(rescan);
        Button complete = null!;
        complete = Button(L.T("Completar imágenes que faltan"), async () =>
        {
            complete.IsEnabled = false;
            var missing = hub.Games.Where(g => !g.IsUtility && !g.Hidden && g.Artwork.Cover is null).ToList();
            var found = 0;
            try
            {
                for (var i = 0; i < missing.Count; i++)
                {
                    status.Text = L.F($"Buscando {i + 1} de {missing.Count}: {missing[i].Title}");
                    if (await hub.FindArtworkAsync(missing[i])) found++;
                }
                status.Text = L.F($"Imágenes encontradas para {found} de {missing.Count} juegos.");
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.IO.IOException)
            {
                status.Text = L.T("No se pudo conectar. Comprueba tu conexión y vuelve a intentarlo.");
            }
            complete.IsEnabled = true;
        });
        Add(complete);
        Children.Add(status);
        Label(L.T("Al completar imágenes se envía el nombre de esos juegos a las tiendas de Steam y Microsoft."));
        if (!Desk.LibraryKeyWorks) Label(L.T("Otro programa ya usa Ctrl+Alt+G, así que el atajo no está disponible."));
        Add(Button(L.T("Abrir carpeta de datos"), hub.OpenDataFolder));
        Add(Button(L.T("Cerrar Desklean"), Application.Current.Shutdown));
    }

    private void Add(Button button)
    {
        button.HorizontalAlignment = HorizontalAlignment.Left;
        button.Margin = new Thickness(0, 0, 0, 10);
        Children.Add(button);
    }
}
