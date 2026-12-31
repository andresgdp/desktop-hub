using System.ComponentModel;
using System.Diagnostics;

namespace GameHub.Core;

public static class GameLauncher
{
    private static readonly string[] AllowedSchemes = ["steam", "com.epicgames.launcher"];

    /// <summary>Starts the game. Returns null on success, or a message for the user.</summary>
    public static string? Launch(HubGame game)
    {
        var spec = game.Launch;
        if (spec.Kind == LaunchKind.Uri)
        {
            if (!Uri.TryCreate(spec.Target, UriKind.Absolute, out var uri) || !AllowedSchemes.Contains(uri.Scheme))
                return L.T("La dirección de inicio de este juego no es válida.");
        }
        else if (!File.Exists(spec.Target))
        {
            return L.T("No se encuentra el ejecutable. Elígelo de nuevo en Editar.");
        }

        try
        {
            // The shell handles protocol links and shows the UAC prompt when a game needs it.
            using var process = Process.Start(new ProcessStartInfo(spec.Target)
            {
                UseShellExecute = true,
                Arguments = spec.Arguments ?? "",
                WorkingDirectory = Directory.Exists(spec.WorkingDirectory) ? spec.WorkingDirectory : "",
            });
            return null;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            return L.T("Cancelaste el permiso de administrador, así que el juego no se abrió.");
        }
        catch (Win32Exception e)
        {
            return L.F($"Windows no pudo abrir el juego: {e.Message}");
        }
    }
}
