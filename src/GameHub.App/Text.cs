using System.Globalization;
using GameHub.Core;

namespace GameHub.App;

public static class Text
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es");

    public static string Platform(GamePlatform p) => p switch
    {
        GamePlatform.PlayStation2 => "PlayStation 2",
        GamePlatform.Standalone => "Sin plataforma",
        _ => p.ToString(),
    };

    public static string Played(double minutes) => minutes switch
    {
        < 1 => "Sin tiempo registrado",
        < 60 => $"{minutes:0} min jugados",
        < 600 => $"{(minutes / 60).ToString("0.#", Es)} h jugadas",
        _ => $"{(minutes / 60).ToString("N0", Es)} h jugadas",
    };

    public static string Last(DateTimeOffset? when)
    {
        if (when is not { } w) return "";
        var day = w.LocalDateTime.Date;
        var days = (DateTime.Today - day).Days;
        return days switch
        {
            <= 0 => "Última vez: hoy",
            1 => "Última vez: ayer",
            < 7 => $"Última vez: hace {days} días",
            _ => "Última vez: " + day.ToString(day.Year == DateTime.Today.Year ? "d 'de' MMMM" : "d 'de' MMMM 'de' yyyy", Es),
        };
    }

    public static string Day(DateTimeOffset when) =>
        when.LocalDateTime.ToString(when.LocalDateTime.Year == DateTime.Today.Year ? "d 'de' MMMM" : "d 'de' MMMM 'de' yyyy", Es);

    public static string State(HubGame g, bool running) => running ? "En ejecución" : g.State switch
    {
        InstallState.UpdatePending => "Actualización pendiente en Steam",
        InstallState.NotInstalled => "No está instalado",
        InstallState.Broken => "Falta el ejecutable",
        _ => "",
    };

    public static string Action(HubGame g, bool running) => running ? "En ejecución" : g.State switch
    {
        InstallState.NotInstalled => "Instalar",
        InstallState.Broken => "Elegir ejecutable",
        _ => g.IsUtility ? "Abrir" : "Jugar",
    };
}
