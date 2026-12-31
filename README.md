# Desklean

Un escritorio de Windows sin iconos. En reposo solo hay una barra de cristal que refracta el fondo de pantalla, con la hora y los widgets que elijas. Al pasar el cursor se abre y muestra juegos, programas, documentos y carpetas, en pestañas que defines tú.

## Instalar

Requiere Windows 10 u 11 de 64 bits. No hay instalador: descarga el zip de [Releases](https://github.com/andresgdp/desktop-hub/releases), extráelo en la carpeta donde vaya a quedarse y abre `Desklean.exe`. No hace falta instalar .NET. Como el programa no está firmado, Windows puede avisar la primera vez; se sigue con *Más información > Ejecutar de todas formas*.

Para actualizar, cierra Desklean y reemplaza los archivos. Tus datos están en otra carpeta y se conservan.

Si prefieres compilarlo, con el SDK de .NET 10 y desde la carpeta del repositorio:

```
dotnet publish src/GameHub.App -c Release -o publish
publish\Desklean.exe
```

La primera vez se abre una guía para elegir juegos, programas, carpetas, tablero y tareas. Se puede saltar y repetir en Configuración.

## Uso

| Acción | Cómo |
|---|---|
| Abrir la barra | Pasar el cursor por encima (o con un clic, si lo prefieres) |
| Abrir la barra cuando las ventanas la tapan | El icono junto al reloj de Windows, el atajo de búsqueda, o dejar el cursor quieto contra el borde de la pantalla donde está la barra (salvo que en ese borde esté la barra de tareas) |
| Buscar en todo: pestañas, juegos, notas, tareas y programas instalados | `Ctrl+Alt+Espacio`, la lupa, o abrir la app otra vez |
| Deshacer al quitar, ocultar, borrar una tarea, cambiar de estilo o restablecer | El botón Deshacer del aviso |
| Recuperar algo que quitaste de una pestaña | ⋯ en esa pestaña: de uno en uno, o todo |
| Llevar una barra a otra pantalla | Arrastrarla, o Personalizar > Lugar, que muestra un mapa por pantalla |
| Cambiar los atajos | Configuración |
| Mantener abierta una pestaña | La chincheta de la barra abierta, clic derecho en la barra, o Personalizar > Barra |
| Tener un hub siempre visible, por encima de las ventanas | El icono de capas de la barra abierta, o clic derecho en la barra. Se aparta solo ante un juego o vídeo a pantalla completa |
| Cambiar el tamaño de un hub | Con el hub abierto, fijado o no, arrastrar sus bordes o esquinas; o Personalizar > Lugar > Tamaño al abrirse. Es el mismo tamaño; doble clic en un borde vuelve al normal |
| Agrandar o achicar un poco los iconos y carátulas | Personalizar > Lugar > Tamaño de los elementos |
| Mover un hub a cualquier sitio | Arrastrarlo cerrado, o por las flechas en cruz si está abierto. Cerca de un borde o del centro se coloca solo, con el margen de los demás; `Esc` lo devuelve |
| Mover todos los hubs a la vez | Clic derecho en la barra > Mover las barras… |
| Añadir | Arrastrar archivos, programas o carpetas a una pestaña, o el botón + |
| Opciones de la pestaña que ves (orden, nombre, icono, dónde está) | El botón ⋯, o clic derecho en la pestaña |
| Separar una pestaña o pasarla a otro hub | Arrastrar su nombre fuera, o encima del otro hub. También ⋯ > Dónde está, o Personalizar > Pestañas |
| Cambiar el orden de archivos, programas y juegos | Arrastrarlos dentro de su pestaña, o clic derecho > Mover antes o después |
| Ordenar por nombre, fecha o tipo; los juegos, por recientes, nombre o más jugados | ⋯ > Ordenar por |
| Editar, fijar, mover a otra pestaña o quitar | Clic derecho sobre el elemento |
| Ir a la carpeta que muestra una pestaña | Clic derecho sobre la pestaña, o el botón + |
| Editar una tarea | Clic en su texto, el lápiz, o ⋯ > Editar |
| Adjuntar un documento | Arrastrarlo desde la barra a otro programa, o el botón de copiar |
| Personalizar: lugar, barra, cristal y pestañas | El icono de controles, o clic derecho en la barra |
| Configuración: cómo se abre, idioma, atajos, sonidos, inicio con Windows, carátulas | El engranaje, o clic derecho en la barra |
| Biblioteca de juegos a pantalla grande | `Ctrl+Alt+G` |
| Ajustes de la biblioteca: tamaño, orden, color, carpeta de juegos | El engranaje de la biblioteca |

Con varias pantallas, cada barra recuerda la suya. Si se desconecta, sus barras esperan en la principal y vuelven con ella.

La barra se cierra al apartar el cursor, salvo que la fijes con la chincheta. Fijada, queda a la vista solo su contenido (las pestañas y los botones aparecen al acercar el cursor), detrás de las demás ventanas mientras no la uses, y al iniciar la app se abre en la pestaña que fijaste. Se ajusta a lo que contiene; si es más ancha que alta y no cabe todo, la rueda la recorre en horizontal.

Quitar algo de la barra nunca borra el archivo.

El botón + añade cosas a la pestaña que ves o crea otra, de tres tipos:

- **Archivos y programas**: lo que arrastres o lo que haya en una carpeta.
- **Tablero**: notas, claves y dibujo a mano alzada. Las tarjetas se mueven por su parte de arriba y se ensanchan por el borde derecho. Al acercarlas a otra o a un borde se alinean con el mismo margen (`Alt` las deja libres); una nota nueva toma el tamaño de su texto y el del hueco que queda.
- **Lista de tareas**: las de cada día, para marcarlas. Lo que queda pendiente pasa solo al día siguiente; con las flechas o el calendario se ven otros días. Una tarea diaria vuelve sola cada día.

En el tablero, `Ctrl+Z` deshace y `Ctrl+Mayús+Z` (o `Ctrl+Y`) rehace trazos, tarjetas, movimientos, anchos y colores. Dentro de un texto, primero deshacen lo escrito.

Mientras escribes, la barra no se cierra hasta pulsar `Esc` o hacer clic en otro sitio. Al eliminar un tablero o una lista sí se borra su contenido.

En **Personalizar** se cambian el lugar (12 posiciones en un mapa con todas las barras, o cualquier otro arrastrando), el tamaño y la forma; los widgets (hora en dieciocho estilos, fecha, clima, luna, saludo, música y memoria); el cristal (cinco estilos: cristalino, prisma, niebla, humo y sólido; transparencia, brillo, desenfoque, curvatura, arcoíris, luz, sombra, redondez, movimiento y color), y las pestañas, con nombre, icono o ambos. Cualquier pestaña puede tener su propia barra, que en reposo muestra su icono, su nombre, los dos o nada.

En la barra de juegos, las carátulas se deslizan con peso y crecen junto al cursor, con la rueda, al moverlo o al abrirse el hub. Se apaga en Configuración.

Abrir, mover, fijar o terminar algo suena: clics y gotas afinados entre sí y ajustados al tiempo de cada animación. En Configuración se apagan, se cambia el volumen o se quitan solo al pasar el cursor.

El idioma se elige en Configuración: español, inglés, portugués, francés, alemán, italiano, chino o japonés, o el de Windows. Las pestañas que nombró el hub cambian con él; las que nombraste tú se quedan igual.

En la biblioteca de juegos: flechas, rueda o cruceta para moverse; `Enter` o A para jugar; escribir para buscar; Y, LB/RB y B para favorito, pestaña y cerrar.

## Recursos

El centro del estilo cristalino es transparente de verdad: se ve el fondo tal cual, aunque se mueva. El borde curva una imagen fija del fondo y solo se dibuja mientras algo se mueve. En reposo no hay animaciones: un aviso por minuto para el reloj y una comprobación ligera de qué hay en primer plano. Cuando cambia el fondo, Wallpaper Engine lo anuncia y el cristal muestra solo el escritorio en vivo hasta tener la imagen nueva. Sobre la ventana de otro programa, el cristal la curva y la desenfoca en vivo: captura solo el trozo que tapa, quince veces por segundo si se mueve y dos si está quieta, y nada cuando no hay ventanas detrás. Se apaga en **Personalizar → Cristal**; entonces muestra ahí el fondo de pantalla, sin coste. Un hub siempre visible usa Niebla en lugar de un cristal transparente, para que se lea sobre cualquier ventana. Con un fondo animado, la imagen se renueva al acercar el cursor o cada tres minutos. Una vez por minuto se compara con el fondo real; donde el fondo cambia mucho detrás de una barra, el borde deja de usar la imagen y se queda transparente en vivo, para que no aparezca un anillo oscuro. Con la barra abierta, en cambio, la imagen se renueva cada segundo, salvo que otra ventana la tape. Si el fondo se mueve y el cristal es transparente y curvo, el borde lo sigue diez veces por segundo, solo en las barras a la vista; con humo, sólido, niebla o cristales opacos no se hace.

## Estructura

- `src/GameHub.Core`: detección de juegos (Steam, Epic, Riot, PS2 y carpeta), pestañas y sus carpetas, búsqueda, apertura, tiempo de juego, carátulas y clima. Sin interfaz.
- `src/GameHub.Core/Languages`: un archivo por idioma. La clave es el texto en español tal como está en el código, dentro de `L.T("…")` o `L.F($"…")`; una prueba avisa si falta alguno. Para otro idioma: su archivo, su línea en `L.All` y cómo dice la hora en `Moments.cs`.
- `src/GameHub.App`: interfaz WPF.
  - `Desk` reúne las barras, los atajos y el orden entre ventanas; `DockWindow` es una barra.
  - `Displays` conoce las pantallas; los lugares comunes a varias se cuentan en píxeles, porque cada una puede tener su escala.
  - `Tray` es el icono junto al reloj; `Notice`, los avisos con su Deshacer; `Shortcut` y `KeyBox`, los atajos.
  - `Cover` tapa el instante en que una barra cambia de tamaño, para que no aparezca en otro sitio.
  - `Carry` mueve las barras y separa las pestañas; `Magnets` dibuja la línea de luz que marca dónde encajan; `Flow` da peso a las carátulas.
  - `Glass` y `Glass.hlsl` dibujan el cristal; `Wallpaper` captura el fondo, también el de Wallpaper Engine, y `Backdrop`, las ventanas que hay detrás de una barra.
  - `Sounds` reproduce los efectos de sonido; `CueGate`, en Core, decide cuáles se oyen para que no se amontonen.
  - `Personalize`, `CoverPicker` y `Menus` son la edición; `Widgets`, lo que se ve en reposo.
  - `BarPage` es la base de las pestañas para escribir: `BoardPage` (tablero) y `TasksPage` (tareas).
  - `WelcomeGuide` es la guía de inicio.
  - `StageWindow` es la biblioteca de juegos, un panel del mismo cristal.
- `tests/GameHub.Tests`: pruebas. `RealMachineSmoke` lista lo que se detecta en este PC, sin modificar nada.
- `tools`: compilar el shader (`compile-shader.py`), dibujar el icono (`make-icon.py`) y crear los sonidos (`make-sounds.py`), que son sintetizados, sin grabaciones de terceros.
- `design`: bocetos. Sus imágenes no están en el repositorio.

Para añadir una plataforma, implementa `IGameDetector` y regístrala en `LibraryScanner`.

## Datos y privacidad

Todo se guarda en `%LOCALAPPDATA%\Desklean` (o en `DesktopGameHub`, el nombre anterior, si ya tenías datos ahí): `hub.json`, `notes.json` (tableros y tareas), imágenes, miniaturas y `errors.log`. Las carátulas, fondos e iconos que eliges se copian ahí, así que puedes mover o borrar los originales.

Las claves del tablero se cifran con tu cuenta de Windows (DPAPI): no se pueden leer en otro PC ni con otra cuenta, así que no las guardes solo aquí. Las notas y tareas se guardan sin cifrar. Al copiar una clave, queda fuera del historial del portapapeles.

La app se conecta a internet para dos cosas, y ambas se pueden apagar:

- **Carátulas**: envía el título de los juegos que no tienen a las tiendas de Steam y Microsoft.
- **Clima**: envía las coordenadas de la ciudad que elijas a Open-Meteo.

El tiempo de juego de Steam viene de Steam. El del resto se cuenta desde que se usa la app y mientras esté abierta.

## Desarrollo

Requiere el SDK de .NET 10.

```
dotnet test tests/GameHub.Tests
dotnet publish src/GameHub.App -c Release -o publish
```

Hay que cerrar la app antes de publicar.

El zip que se descarga lleva .NET dentro:

```
dotnet publish src/GameHub.App -c Release -r win-x64 --self-contained -o dist/Desklean
```

Para probar la app o la guía sin tocar tus datos, define `DESKLEAN_DATA` con otra carpeta antes de abrirla.

Las fuentes Albert Sans, Bebas Neue, Doto e Instrument Serif se distribuyen con licencia SIL OFL; los textos están en `src/GameHub.App/Fonts`.

## Licencia

© 2026 [andresgdp](https://github.com/andresgdp). El uso es libre; los derechos de autor se conservan. Licencia [CC BY-NC-ND 4.0](LICENSE):

- **Sí**: usar Desklean gratis y compartirlo tal cual, citando su autoría.
- **No**: venderlo ni usarlo con fines comerciales.
- **No**: distribuir versiones modificadas ni obras derivadas, del código, el diseño o los sonidos.
