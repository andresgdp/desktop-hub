using GameHub.Core;

namespace GameHub.App;

/// <summary>The line drawings that stand for a section. All share one grid of 24 and one stroke.</summary>
public static class Signs
{
    public static readonly (string Id, string Name, string Data)[] All =
    [
        ("mando", "Mando", "M7.5,6.4 H16.5 C19.5,6.4 20.8,8.8 21.5,12 C22.2,15.2 21.4,17.2 19.6,17.2 C17.8,17.2 17.2,14.3 15.2,14.3 H8.8 C6.8,14.3 6.2,17.2 4.4,17.2 C2.6,17.2 1.8,15.2 2.5,12 C3.2,8.8 4.5,6.4 7.5,6.4 Z M8.2,8.8 V11.8 M6.7,10.3 H9.7 M15,11.4 V11.45 M17.3,9.2 V9.25"),
        ("maletin", "Maletín", "M5.5,8 H18.5 A2.5,2.5 0 0 1 21,10.5 V16.5 A2.5,2.5 0 0 1 18.5,19 H5.5 A2.5,2.5 0 0 1 3,16.5 V10.5 A2.5,2.5 0 0 1 5.5,8 Z M8.5,8 V6.5 A1.5,1.5 0 0 1 10,5 H14 A1.5,1.5 0 0 1 15.5,6.5 V8 M3,12.5 H21"),
        ("documento", "Documento", "M8,3.5 H13.5 L18.5,8.5 V18 A2.5,2.5 0 0 1 16,20.5 H8 A2.5,2.5 0 0 1 5.5,18 V6 A2.5,2.5 0 0 1 8,3.5 Z M13.5,3.5 V8.5 H18.5 M9,13 H15 M9,16.5 H13"),
        ("apps", "Programas", "M10.5,7.2 A3.3,3.3 0 1 1 3.9,7.2 A3.3,3.3 0 1 1 10.5,7.2 M20.1,7.2 A3.3,3.3 0 1 1 13.5,7.2 A3.3,3.3 0 1 1 20.1,7.2 M10.5,16.8 A3.3,3.3 0 1 1 3.9,16.8 A3.3,3.3 0 1 1 10.5,16.8 M20.1,16.8 A3.3,3.3 0 1 1 13.5,16.8 A3.3,3.3 0 1 1 20.1,16.8"),
        ("pantalla", "Pantalla", "M5.5,4.5 H18.5 A2,2 0 0 1 20.5,6.5 V14 A2,2 0 0 1 18.5,16 H5.5 A2,2 0 0 1 3.5,14 V6.5 A2,2 0 0 1 5.5,4.5 Z M12,16 V19.5 M8.5,19.5 H15.5"),
        ("carpeta", "Carpeta", "M3.5,7 A2,2 0 0 1 5.5,5 H9.5 L11.5,7.5 H18.5 A2,2 0 0 1 20.5,9.5 V17 A2,2 0 0 1 18.5,19 H5.5 A2,2 0 0 1 3.5,17 Z"),
        ("musica", "Música", "M9,17.5 V6 L19,4 V15.5 M9,17.5 A2.5,2.5 0 1 1 4,17.5 A2.5,2.5 0 1 1 9,17.5 M19,15.5 A2.5,2.5 0 1 1 14,15.5 A2.5,2.5 0 1 1 19,15.5"),
        ("camara", "Cámara", "M5.5,7.5 H8 L9.5,5 H14.5 L16,7.5 H18.5 A2,2 0 0 1 20.5,9.5 V17 A2,2 0 0 1 18.5,19 H5.5 A2,2 0 0 1 3.5,17 V9.5 A2,2 0 0 1 5.5,7.5 Z M15.5,13 A3.5,3.5 0 1 1 8.5,13 A3.5,3.5 0 1 1 15.5,13"),
        ("lapiz", "Lápiz", "M4.5,19.5 L5.5,15.5 L16,5 L19,8 L8.5,18.5 Z M14,7 L17,10"),
        ("codigo", "Código", "M8.5,7 L3.5,12 L8.5,17 M15.5,7 L20.5,12 L15.5,17 M13.5,5 L10.5,19"),
        ("libro", "Libro", "M12,6.3 C10,4.8 7,4.3 3.5,4.6 V17.8 C7,17.5 10,18 12,19.5 C14,18 17,17.5 20.5,17.8 V4.6 C17,4.3 14,4.8 12,6.3 Z M12,6.3 V19.5"),
        ("estrella", "Estrella", "M12,3.5 L14.6,9 L20.5,9.7 L16.1,13.8 L17.3,19.7 L12,16.8 L6.7,19.7 L7.9,13.8 L3.5,9.7 L9.4,9 Z"),
        ("corazon", "Corazón", "M12,19.5 C5.5,15.3 3.5,12.2 3.5,9.2 A4.4,4.4 0 0 1 12,7.6 A4.4,4.4 0 0 1 20.5,9.2 C20.5,12.2 18.5,15.3 12,19.5 Z"),
        ("rayo", "Rayo", "M13,3 L5,13.5 H11 L10,21 L19,10 H12.5 Z"),
        ("tablero", "Tablero", Ui.NoteIcon),
        ("tareas", "Tareas", "M4,7.5 L5.7,9.2 L9,5.8 M12.5,7.5 H20 M4,16.5 L5.7,18.2 L9,14.8 M12.5,16.5 H20"),
    ];

    private static readonly (string Word, string Id)[] Hints =
    [
        ("trabajo", "maletin"), ("work", "maletin"), ("document", "documento"), ("hoja", "documento"), ("cv", "documento"), ("programa", "apps"), ("app", "apps"),
        ("escritorio", "pantalla"), ("music", "musica"), ("foto", "camara"), ("video", "camara"), ("diseno", "lapiz"), ("arte", "lapiz"), ("codigo", "codigo"), ("proyecto", "codigo"),
        ("estudio", "libro"), ("curso", "libro"), ("clase", "libro"), ("favorito", "estrella"), ("juego", "mando"),
    ];

    public static string IdFor(HubSection section)
    {
        if (section.Icon is { } chosen && All.Any(s => s.Id == chosen)) return chosen;
        if (section.Kind == SectionKind.Games) return "mando";
        if (section.Kind == SectionKind.Board) return "tablero";
        if (section.Kind == SectionKind.Tasks) return "tareas";
        var name = Library.Fold(Layout.Original(section.Name));
        return Hints.FirstOrDefault(h => name.Contains(h.Word, StringComparison.Ordinal)).Id ?? "carpeta";
    }

    public static string For(HubSection section)
    {
        var id = IdFor(section);
        return All.First(s => s.Id == id).Data;
    }
}
