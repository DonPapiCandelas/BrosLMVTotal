# Diseño de BrosLMV Descargas

Guía del sistema de diseño de la aplicación de escritorio **BrosLMV Descargas** (`descargas-ui`, WPF). Sirve para que cualquier pantalla nueva
se vea y se comporte igual que las demás. Todo lo visual vive en `descargas-ui\Estilos\`; ninguna página debería escribir un color suelto.

## Principios

1. **Una sola ventana.** Menú lateral + página activa. Nada de ventanas modales para trabajar: los cuadros de diálogo son solo para pedir
   un dato o confirmar (nueva descarga, editar empresa, detalle de un CFDI).
2. **Lo importante primero.** **Inicio** abre con la franja de completitud (¿falta algún XML que el SAT sí reporta?), tres cifras planas, lo
   último que llegó y el estado de la descarga automática. Los avisos graves de Salud salen como una sola línea.
3. **Lenguaje del usuario.** «Descargas del SAT», «Nueva descarga», «Cargar a CONTPAQi»; no «cola de solicitudes», «paquetes», «Metadata» ni
   «DPAPI» (esos términos solo en Ajustes técnicos). Textos en mayúsculas normales, sin emojis ni símbolos decorativos.
4. **Estado visible en forma y color.** Pastillas (Ok / Aviso / Crítica / Info), bandas de resumen, insignias en el menú.
5. **Todo cálculo es local.** Las páginas solo leen la base local; ninguna consulta al SAT sin que el usuario lo pida.

## Estructura

```
descargas-ui\
├─ Estilos\            Tokens.xaml (colores, tipografía, medidas) · Texto · Botones · Campos · Tablas · Contenedores · Navegacion
├─ Controles\          Ui.cs (propiedades adjuntas y glifos) · EncabezadoPagina · EstadoVacio
├─ Paginas\            Inicio · Comprobantes (PaginaCfdi) · Descargas del SAT · Cargar a CONTPAQi (PaginaCargar) · Reportes · Ajustes
│                      (Ajustes aloja Empresas, Descarga automática, Salud, Actividad y Avanzado; Reportes aloja los indicadores fiscales)
├─ MainWindow.xaml(.cs)  menú lateral, selector de empresa, bandeja del sistema y navegación
├─ Sesion.cs           conexión, empresas y empresa activa compartidas por todas las páginas
├─ Resumen.cs          salud + completitud + lo de hoy + lo pendiente de cargar (Inicio e insignias del menú)
├─ Acciones.cs         nueva descarga, revisar pendientes y carga de XML/ZIP: un solo camino para Inicio y Descargas del SAT
└─ *Window.xaml        solo cuadros de diálogo (el asistente de empresa es de tres pasos: e.firma, desde cuándo, conectar con CONTPAQi)
```

## Tokens

| Familia | Nombres | Uso |
|---|---|---|
| Marca | `Marca950` … `Marca600`, `MarcaTexto` | solo el menú lateral |
| Acento | `Acento`, `AcentoHover`, `AcentoSuave`, `AcentoBorde` | acción principal, selección, enlaces |
| Neutros | `Lienzo`, `Superficie`, `Borde`, `Texto`, `Texto2`, `Texto3` | fondo de la ventana, tarjetas, bordes, jerarquía de texto |
| Semánticos | `Ok`, `Aviso`, `Critico`, `Info` (+ `…Fondo`, `…Borde`) | estados |

Cada color existe como `Color` y como pincel `PincelXxx`. Tipografía: **Segoe UI Variable** (con respaldo Segoe UI en Windows 10); íconos:
**Segoe MDL2 Assets** (existe en Windows 10 y 11), con los glifos nombrados en `Controles\Ui.cs` (`G.Descargar`, `G.Alerta`, …).

Escala de texto (`Estilos\Texto.xaml`): `TextoDisplay` 26 · `TextoTitulo` 18 · `TextoSubtitulo` 14.5 · `TextoCuerpo` 13 · `TextoSecundario` 12.5 ·
`TextoTenue` 12 · `TextoRotulo` 11 en versalitas · `TextoCifra` 28 con numerales tabulares · `TextoMono`.

## Piezas reutilizables

- **Botones**: `Primary` (una por pantalla), `Ghost`, `Subtle`, `Danger`, `BotonExito`. Ícono opcional: `ui:Ui.Glifo="&#xE896;"`.
- **Campos**: `TextBox` con texto de ayuda (`ui:Ui.Marca`), `ComboBox`, `DatePicker` con «dd/mm/aaaa», `CheckBox`, pestañas subrayadas (`Pestana`).
- **Tablas**: `DataGrid` implícito; celdas con relleno de 12 px; selección azul suave con texto oscuro; `CeldaTexto`, `CeldaNumero`,
  `CeldaAtenuada`, `CeldaAtenuadaMono`, `CeldaError`, `CeldaCasilla`.
- **Contenedores**: `Tarjeta`, `TarjetaPlana`; pastillas `PastillaOk/Aviso/Critica/Info/Neutra`; bandas de ancho completo `BandaOk/…`.
- **Menú**: `NavItem` (RadioButton con ícono e insignia `ui:Ui.Insignia` / `ui:Ui.NivelInsignia`), `NavSeccion`.
- **`EncabezadoPagina`**: título, descripción y acciones de la página. **`EstadoVacio`**: mensaje centrado cuando una tabla no tiene filas.

## Cómo agregar una página

1. `Paginas\PaginaXxx.xaml(.cs)` como `UserControl`; constructor `(Sesion sesion)`; usar `_s.Empresa` (la empresa activa) y `_s.Conn`.
2. Empezar con `ui:EncabezadoPagina` y márgenes `32,26,32,24`. Un solo botón `Primary`. Las tablas dentro de una `Tarjeta` con `Padding="0"`.
3. Si la tabla puede quedar vacía, poner un `ui:EstadoVacio` con un mensaje que diga qué hacer.
4. Registrar la clave en `MainWindow.xaml` (un `RadioButton` con `Tag` y `ui:Ui.Glifo`) y en `MainWindow.CrearPagina`.
5. Los `DataGrid` enlazan **propiedades**, no campos (con campos las columnas salen vacías: así estuvo la Conciliación hasta 2.5.0).
6. Dentro de un `EncabezadoPagina` se puede usar `x:Name` (el control no tiene XAML propio a propósito).

## Reglas

- Sin hexadecimales sueltos: usar `{StaticResource PincelXxx}`.
- Nada de emoji como ícono; usar glifos de `Segoe MDL2 Assets`.
- Diálogos: `SizeToContent="Height"` si no llevan lista; `Owner` = la ventana principal; fondo `PincelLienzo`.
- Después de un cambio visual, abrir la aplicación y revisar cada página afectada (Panel, CFDI, Descargas, Indicadores…).
