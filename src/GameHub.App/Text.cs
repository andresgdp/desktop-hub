using GameHub.Core;

namespace GameHub.App;

public static class Text
{
    public static string Platform(GamePlatform p) => p switch
    {
        GamePlatform.PlayStation2 => L.T("PlayStation 2"),
        GamePlatform.Standalone => L.T("Sin plataforma"),
        _ => p.ToString(),
    };

    public static string Played(double minutes) => minutes switch
    {
        < 1 => L.T("Sin tiempo registrado"),
        < 60 => L.F($"{minutes:0} min jugados"),
        < 600 => L.F($"{minutes / 60:0.#} h jugadas"),
        _ => L.F($"{minutes / 60:N0} h jugadas"),
    };

    public static string Last(DateTimeOffset? when)
    {
        if (when is not { } w) return "";
        var day = w.LocalDateTime.Date;
        var days = (DateTime.Today - day).Days;
        return days switch
        {
            <= 0 => L.T("Última vez: hoy"),
            1 => L.T("Última vez: ayer"),
            < 7 => L.F($"Última vez: hace {days} días"),
            _ => L.F($"Última vez: {Day(w)}"),
        };
    }

    public static string Day(DateTimeOffset when) =>
        when.LocalDateTime.ToString(L.T(when.LocalDateTime.Year == DateTime.Today.Year ? "d 'de' MMMM" : "d 'de' MMMM 'de' yyyy"), L.Culture);

    public static string State(HubGame g, bool running) => running ? L.T("En ejecución") : g.State switch
    {
        InstallState.UpdatePending => L.T("Actualización pendiente en Steam"),
        InstallState.NotInstalled => L.T("No está instalado"),
        InstallState.Broken => L.T("Falta el ejecutable"),
        _ => "",
    };

    public static string Action(HubGame g, bool running) => running ? L.T("En ejecución") : g.State switch
    {
        InstallState.NotInstalled => L.T("Instalar"),
        InstallState.Broken => L.T("Elegir ejecutable"),
        _ => g.IsUtility ? L.T("Abrir") : L.T("Jugar"),
    };
}
