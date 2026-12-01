# Cómo contribuir a BrosLMV

¡Gracias por tu interés! BrosLMV es software libre bajo **GPL-3.0**: un motor de botones y
scripting multi-lenguaje (C#/Python/SQL) para CONTPAQi Comercial PRO, con generación de PDF,
ejecución headless y un subproducto de descarga de CFDI del SAT. Tiene además un motor de
recetas no-code (MVP funcional, `src/Recetas.cs`) — útil, pero no es lo único ni lo
principal del proyecto hoy.

> Antes de escribir código, lee las reglas de este archivo (§1 y §8),
> [`docs/INDICE.md`](docs/INDICE.md) (índice de toda la documentación) y
> [`docs/ESTADO.md`](docs/ESTADO.md) (estado actual).

---

## 1. Reglas de oro del repositorio

Estas reglas son **obligatorias** y mantienen la calidad del proyecto (detalle completo en la
§8):

1. **Toda la documentación es total.** Cada cambio de código se acompaña, en el **mismo
   PR**, de:
   - Nueva entrada en [`docs/CHANGELOG.md`](docs/CHANGELOG.md).
   - Subir `AssemblyVersion` en [`src/ClsMain.cs`](src/ClsMain.cs) (SemVer).
   - Bloque nuevo en `src/assets/notas_version.html`.
   - Actualizar los `.md` afectados (API → `SCRIPTING_CONTRATOS.md`, etc.).
   - Pasar `build/verificar_regla_de_oro.ps1` y `build/probar_humo.ps1` en verde.
2. **Versionado atómico.** Un PR = un cambio coherente. Mensaje de commit descriptivo
   (qué y por qué).
3. **Las pruebas de humo viven en `build/humo/casos/`** (33 casos, `build/probar_humo.ps1`
   los corre todos). Si tu cambio lo amerita, agrega un caso nuevo ahí; para experimentos
   sueltos que no se van a quedar, usa una carpeta local fuera del repo (nunca se commitean).
4. **Nunca** subas credenciales, cadenas de conexión reales, datos de empresas, ni nombres de
   terceros/clientes — ver §8.

## 2. Flujo de trabajo

1. Haz *fork* del repo y crea una rama descriptiva (`feature/receta-cambiar-estatus`).
2. Compila y prueba (ver §3).
3. Actualiza la documentación (regla #1).
4. Abre un *Pull Request* contra `main` con la plantilla.

## 3. Compilar y probar

Requiere **.NET SDK** (8+) e internet la primera vez. Desde la raíz:

```powershell
# Solo la primera vez: descarga lo que no se versiona (librerías de terceros y runtime de Python)
.\build\descargar_librerias_externas.ps1   # deja los DLL en instalador\lib
.\build\descargar_python.ps1               # deja CPython embebido en instalador\runtimes\python

# Compila el núcleo (DLL) y actualiza instalador\bin
.\build\generar_instalador.ps1

# (Opcional) empaqueta los .exe
.\build\generar_exes.ps1
```

Guía detallada: [`docs/DESARROLLO.md`](docs/DESARROLLO.md).

## 4. Estilo de código

- Sigue el estilo del código existente: comentarios en español, nombres descriptivos,
  densidad de comentarios similar a la del archivo que tocas.
- C# moderno (`LangVersion=latest`), target `net48`.
- No introduzcas dependencias nuevas sin justificarlo en el PR.

## 5. Aportar una receta no-code

Las recetas son el contrato extensible (ver [`docs/RECETAS_NOCODE.md`](docs/RECETAS_NOCODE.md)).
Una receta nueva debe declarar su **esquema de configuración** (qué pregunta al crear el
botón) y su **implementación**. Documenta el caso de uso y un ejemplo.

## 6. Reportar errores o pedir features

Usa las plantillas de *Issues*. Para **vulnerabilidades de seguridad**, NO abras un issue
público: sigue [`SECURITY.md`](SECURITY.md).

## 7. Licencia de tus contribuciones

Al contribuir, aceptas que tu aporte se publique bajo la **GPL-3.0** del proyecto.

## 8. Reglas del proyecto (detalle)

1. **Regla de oro.** Cualquier cambio en `src/` sube `AssemblyVersion` en `src/ClsMain.cs`, agrega
   su entrada en `docs/CHANGELOG.md` y su bloque en `src/assets/notas_version.html`, y pasa
   `build/verificar_regla_de_oro.ps1` + `build/probar_humo.ps1` en verde. **Compilar no es instalar**:
   para que un cambio llegue a una instalación real hay que correr `build/generar_instalador.ps1` y
   `build/generar_exes.ps1`; `dist/` no se actualiza solo.
2. **Nunca reimplementar lo que CONTPAQi ya hace** (cifrado y validación de contraseñas, motor de
   pólizas, generación de PDF nativa…). Se llama al método real vía COM
   (`Type.GetTypeFromProgID` + `InvokeMember`, o `ctx.erp.*`) y se usa su resultado.
3. **Contraseñas**: solo por stdin o captura interactiva. Nunca en texto plano en archivos, ni en
   logs, ni escritas en scripts de prueba.
4. **Solo se prueba contra una base de pruebas propia**, nunca contra la de un cliente ni contra
   producción. Antes de una operación destructiva sobre la base de pruebas, `BACKUP DATABASE`.
5. **Nunca nombrar terceros** (herramientas de otros desarrolladores, nombres de clientes, IPs o
   rutas de red reales) en nada que se commitee. La lista de términos prohibidos vive en
   `.terminos_prohibidos.local` (raíz, no versionado) y `build/publicar_release.ps1` escanea los
   instaladores contra ella antes de publicar.
6. **Todo script que cambie datos visibles en una lista de Comercial** (crear, modificar, cancelar,
   timbrar, vincular…) termina refrescando el grid con `ctx.erp.RefreshGrid()`, una vez, después
   del último cambio. Detalle en `docs/MANUAL.md`, «Refrescar el grid (estándar)».
7. **Toda función pública de `ctx`/`ctx.erp` se documenta en el catálogo del SDK**
   (`src/assets/sdk_catalogo.json`): firma, resumen y ejemplo. Si falta,
   `build/sdk/verificar_catalogo_sdk.ps1` (que corre dentro de `generar_instalador.ps1`) no deja
   generar el instalador. El manual se regenera con `python build/sdk/generar_referencia_sdk.py`.
8. **GPL-3.0**: todo lo que se aporte se publica bajo la misma licencia.

## 9. Mapa del repositorio

| Carpeta | Qué es |
|---|---|
| `src/` | Addon principal (servidor COM, Consola, motor Roslyn) |
| `runner/` | `BrosLMV.Runner`: ejecución headless sin Comercial abierto |
| `host/` + `workers/` + `protocol/` | Canal de Python: host x64 fuera de proceso por Named Pipe |
| `htmlpdf/` | PDF de documentos (WebView2), Cotizador, Configuración de formato |
| `descargas*/` | `BrosLMV.Descargas`: subproducto independiente. Doc propia: `descargas/DOCUMENTACION.md` |
| `bancos*/` | `BrosLMV.Bancos`: carga de estados de cuenta. Doc: `docs/BANCOS.md` |
| `instalador/` + `instaladores/` | Insumos y fuente de los `.exe` instaladores del addon |
| `build/` | Compilar, empaquetar, probar y publicar |
| `docs/` | Toda la documentación; empieza en `docs/INDICE.md` |