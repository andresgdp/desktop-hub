# Desktop Game Hub

Biblioteca de juegos integrada en el escritorio de Windows. Una franja pequeña de portadas vive sobre el fondo, por debajo de las ventanas. Crece al pasar el cursor y se expande a una biblioteca con el arte de cada juego.

## Uso

| Acción | Cómo |
|---|---|
| Abrir o cerrar la biblioteca | `Ctrl+Alt+G`, un clic en una portada de la franja, o abrir la app otra vez |
| Ver más juegos en la franja | Rueda del ratón o las flechas de los lados |
| Cambiar de juego | Flechas, rueda del ratón o cruceta |
| Jugar | `Enter`, clic en la portada seleccionada o botón A |
| Buscar | Escribir directamente |
| Favorito, cambiar de pestaña, cerrar (mando) | Y, LB/RB, B |
| Volver a detectar o cerrar la app | Clic derecho en la franja |

## Estructura

- `src/GameHub.Core`: detectores (Steam, Epic, Riot, PS2 y carpeta), biblioteca, lanzamiento, tiempo de juego e imágenes. Sin interfaz.
- `src/GameHub.App`: interfaz WPF. `StripWindow` es la franja y `StageWindow` la biblioteca.
- `tests/GameHub.Tests`: pruebas. `RealMachineSmoke` lista lo que se detecta en este PC, sin modificar nada.

Para añadir una plataforma, implementa `IGameDetector` y regístralo en `LibraryScanner`.

## Datos

Todo se guarda en `%LOCALAPPDATA%\DesktopGameHub` (`hub.json`, imágenes descargadas y `errors.log`). La app solo se conecta a internet al buscar imágenes, y solo cuando se pide.

El tiempo de Steam viene de Steam. El del resto se cuenta desde que se usa la app y mientras esté abierta.

## Desarrollo

Requiere el SDK de .NET 10.

```
dotnet test
dotnet publish src/GameHub.App -c Release -o publish
```

Hay que cerrar la app antes de publicar.
