# BrosLMV — Historial de cambios (CHANGELOG)

Registro de versiones del producto. **Cada cambio al programa debe anotarse aquí**
junto con la actualización de la documentación correspondiente.

Formato: cada versión lista lo **Agregado**, **Cambiado**, **Corregido** o
**Quitado**. La versión va también en `AssemblyVersion` (en `src\ClsMain.cs`).

> Versiones 2.80.0 y anteriores: [`CHANGELOG_ARCHIVO.md`](archivo/CHANGELOG_ARCHIVO.md).

## [3.2.9] — 2026-11-30 — Bancos: nunca duplicar, saldo por movimiento y pantalla más clara

- **Corregido (duplicados):** al bajar el estado de cuenta «del 1 al día de hoy» varias veces en el mes (1-10, 1-15, 1-16…), un movimiento que el banco mete con fecha atrasada cambia el saldo de todo lo posterior y Bancos volvía a cargar lo que ya estaba. El saldo ya no separa movimientos (solo la hora y la clave de rastreo). Al guardar se revisa de nuevo dentro de la transacción con un bloqueo por cuenta, y si el mismo archivo ya se cargó dice cuándo y quién.
- **Nuevo: saldo por movimiento.** Comercial no calcula el saldo del estado de cuenta; ahora Bancos guarda en cada renglón el saldo calculado (anterior + abono − cargo, en el orden del día del archivo) y conserva aparte el saldo que dio el banco para compararlo. Al cargar muestra «saldo inicial + abonos − cargos = saldo final» y de dónde salió el saldo inicial; si la cuenta no tiene, se captura («Capturar saldo inicial»). «Recalcular saldo…» enseña qué cambiaría antes de aplicar, y todo se puede deshacer. En tarjetas la deuda se guarda negativa y se muestra en positivo.
- **Cambiado: pantalla de la bandeja.** Un solo veredicto por archivo (verde, ámbar o rojo, con la frase de qué hacer; el detalle en «Ver comprobación»), cuatro cifras grandes, la tabla de movimientos a todo lo alto sin doble barra de desplazamiento, lo ya cargado en gris, y un solo botón «Cargar»; Duplicados, Recalcular saldo, Deshacer y Quitar archivo pasan a «Más».
- **Corregido (clientes: «no sale el banco»):** en algunas bases de Comercial las llaves (`FinancialEntityID`, `EdoCtaID`…) son `int` y en otras `bigint`; Bancos solo leía `bigint`, fallaba al leer la primera cuenta y la pantalla escondía el error, así que la lista de cuentas salía vacía. Ahora lee ambos tipos en todas partes (cuentas, lo ya cargado, guardar, deshacer, saldo) y, si no puede leer las cuentas o no hay, lo dice en pantalla. Probado contra una copia de base con llaves `int` (cargar y deshacer).
- **Nuevo: banco distinto.** Si el archivo es de un banco y la cuenta elegida de otro (Banamex = Citibanamex, BBVA = Bancomer), no se carga hasta marcar «Sí, es la cuenta correcta».
- Pruebas: 112 pasan (incluidas las de carga y saldo contra el laboratorio). Para volver atrás: etiqueta `respaldo/bancos-antes-fase2` o revertir el commit de esta versión.

## [3.2.8] — 2026-11-28 — Bancos: nunca «Listo» sin comprobar

- **Corregido:** un PDF que no cuadraba con sus propios totales se podía cargar igual (el aviso decía «Revisa el detalle» y no llevaba a nada). Caso real: un Bancos instalado antes de la 3.2.7 leyó 2 de 141 movimientos de un «Libretón» de BBVA y el botón «Cargar» seguía activo.
- **Nuevo: comprobante de lectura.** Cada archivo dice qué se leyó (movimientos, páginas), qué no se usó y por qué, y lo compara con lo que declara el propio documento (totales y cantidades de depósitos y retiros, periodo, saldo corrido). Tres estados: *Cuadra* (se puede cargar), *No cuadra* y *Sin verificar* (no se cargan salvo que la persona marque «Cargar aunque no cuadre» / «Cargar sin comprobar», por archivo). Los formatos que no traen saldo ni totales (tarjetas, Monex) quedan en *Sin verificar* a propósito.
- **Nuevo: «Ver qué no se leyó»:** ventana (no bloquea) con cada renglón que no se usó, dónde estaba y el motivo; botón Copiar.
- **Cero silencios:** sin periodo en el PDF ya no se inventa el año (error claro); si faltan los totales que el formato normalmente trae, lo dice; columna de cargos sin la de abonos (o al revés) es error en vez de importes en 0; páginas escaneadas y otras hojas de Excel con datos se avisan; los renglones descartados se cuentan con su motivo; la tarjeta de Banamex también compara los abonos (suposición del texto «Pagos y abonos», sin PDF real para confirmarlo).
- **Cambiado:** la etiqueta *Layout* muestra el layout con el que realmente se leyó el PDF. Mensaje de «No reconozco este PDF» actualizado (BBVA y Banamex).
- Medido contra los 95 archivos de muestra privados: 83 *Cuadra*, 5 *No cuadra* (TXT de BBVA cortados por el banco en 500 movimientos, ya marcados antes) y 7 *Sin verificar* (tarjetas y Monex). Pruebas: 72 pasan; 1 omitida a propósito (duplicados con fecha atrasada, Fase 2). Para volver atrás: etiqueta `respaldo/bancos-antes-fase1` o revertir el commit de esta versión.

## [3.2.7] — 2026-11-20 — Bancos: cuentas de la empresa y más PDF

- **Corregido:** en bases de clientes Bancos no detectaba las cuentas bancarias. Comercial guarda en la misma tabla (`orgFinancialEntity`) las cuentas de la empresa **y** las de cada proveedor y cliente (cientos o miles en una base real: «Cuenta Proveedor», con CLABE repetida). Bancos las traía todas, la lista de cuentas salía llena de ajenas y la cuenta del archivo coincidía con varias o con ninguna. Ahora solo trae las cuentas de la empresa (las del titular marcado como propio, `orgBusinessEntity.IsOwned = 1`).
- **Corregido (PDF de BBVA, estado de cuenta oficial «Libretón»):** solo leía la primera página (2 de 141 movimientos) porque las páginas siguientes no repiten los títulos de columna; además el último depósito perdía su importe al leer la tabla de apartados que sigue al detalle. Ahora usa las mismas columnas en todas las páginas, se detiene en «Total de Movimientos» y avisa si las sumas no cuadran con los totales del propio estado de cuenta.
- **Crear botón rehecho (Consola):** una sola pantalla con valores seguros. Antes el botón se ponía por omisión **en todos los módulos** y la pestaña *General* (que en Comercial son 149 pestañas, una por módulo) ponía una sección y un botón en cada una: «un botón sale en muchos lados». Ahora nace **solo en el módulo que tienes abierto**, en una pestaña compartida (*Soluciones LMV*); las pestañas propias de cada módulo quedan detrás de un enlace. Antes de crear, la pantalla dice **en cuántos lugares caerá** (módulo › pestaña › sección) y, si son varios, pide confirmar con una casilla; el servidor también lo exige. Nueva operación `plan` en el asistente (`RibbonAdmin.Plan`).
- **Nuevo (PDF de Banamex):** estado de cuenta **MiCuenta** (cheques) y de **tarjeta de crédito**. Antes decía «No reconozco este PDF». Cada uno se valida contra lo que declara el propio PDF (depósitos y retiros, o cargos regulares) y el de cheques además por la cadena de saldos. El banco y el layout del PDF ya se toman del layout que lo leyó (antes un PDF no-BBVA salía etiquetado como BBVA).
- Pruebas: nueva prueba contra el laboratorio (una cuenta de proveedor no aparece en la lista). Para volver atrás: revertir el commit de esta versión.

## [3.2.6] — 2026-11-11 — Bancos: revisión de renglones repetidos

- **Nuevo botón «Duplicados…»** en la bandeja de Bancos: busca en el estado de cuenta el **mismo movimiento cargado varias veces** (lo dejó otro cargador, una carga manual repetida…) y deja darlos de baja. Es el mismo movimiento cuando coinciden cuenta, fecha, cargo, abono, **saldo después del movimiento** y descripción: el saldo distingue dos movimientos iguales del mismo día. Sin saldo guardado no agrupa nada.
- Se conserva una copia de cada movimiento (la ligada a un movimiento bancario y, si no hay, la más antigua). Los renglones **ligados nunca se tocan**. La baja es como la de Comercial (`DeletedOn`, nunca `DELETE`), guarda copia completa en `zzBrosEdoCtaBaja` y se puede **restaurar**.
- **Aviso automático**: al abrir y después de cargar, si ya hay renglones repetidos en los últimos 45 días lo dice en la barra inferior.
- Contexto: durante el cambio desde otro cargador, ese cargador volvió a insertar en cada ejecución los movimientos de un mismo día (decenas de copias, con `OrderNumber` nuevo cada vez). Bancos ya evitaba agregar un renglón que existe (compara uno a uno por hora, rastreo y saldo), pero no limpiaba las copias que otro dejó. Ver `docs\BANCOS.md`, «Cambio desde otro cargador».
- **Más robusto**: antes de dar de baja se revisa de nuevo el estado de cuenta (no se deja sin copia un movimiento si la conservada ya cambió); «Restaurar» solo devuelve lo que sigue como lo dejó la baja y dice cuántos no restauró; las cuentas con saldo de cierre del día se omiten y se avisa. **Continuidad de saldo**: un archivo cuyo saldo inicial no continúa lo último cargado en la cuenta pide confirmar («Cargar así»). **Otro cargador**: aviso si otra herramienta (marca `TransactionSyncFyID`) agregó renglones en los últimos 3 días.
- Pruebas: nuevas de lógica pura (incluido el caso real de 9 movimientos × 14 copias = 117 sobrantes, saldo de cierre, continuidad) y 4 contra el laboratorio (carga, detecta, da de baja, revalida, restaura sin revivir lo borrado a mano, saldo previo).

## [3.2.5] — 2026-10-27 — Bancos: editor de layouts rehecho

- El editor de layouts muestra siempre la **definición** del layout (cómo se reconoce, qué columnas lee, reglas), con o sin archivo de muestra, en frases claras y solo con lo que aplica a su formato (tabla o PDF).
- Corrige que un layout de fábrica abierto con su propio archivo dijera «no reconoce el archivo de muestra».
- Las formas alternativas de reconocer un layout («O bien») se ven y se pueden quitar.

## [3.2.4] — 2026-10-27 — Instalador de empresas: lista y botones visibles

- Corrige la ventana de empresas del instalador 3.2.3: la lista salía con filas vacías y los botones de abajo quedaban cortados (el contenido iba dentro de un desplazamiento con una altura que no contaba el margen). Vuelve al diseño de siempre y la ventana sigue limitándose al área de trabajo de la pantalla.

## [3.2.3] — 2026-10-27 — Nuevo componente: BrosLMV Bancos

- El instalador trae el check **BrosLMV Bancos** (por equipo) y el aprovisionamiento de empresa crea el botón **Bancos** en *Estados de cuenta*. El addon no cambia; sube la versión para distinguir este instalador del 3.2.2 (sin Bancos). Detalle abajo y en `docs\BANCOS.md`.

## [BrosLMV Bancos] — 2026-10-27

- **Programa nuevo, aparte, solo para Comercial.** Carga estados de cuenta y movimientos de bancos (CSV, TXT, Excel, `.xls` de texto, PDF de BBVA) al estado de cuenta nativo (`docEdoCtaBanco`).
  Se abre únicamente desde el botón **Bancos** en *Estados de cuenta*; el instalador de BrosLMV trae el check «BrosLMV Bancos» (por equipo). Ver `docs\BANCOS.md`.
- **Layouts como datos** (JSON, versionados, de fábrica y de la empresa) con editor, porcentaje de coincidencia, permisos por usuario y varios layouts por banco.
- **Anti-duplicados** por hora, clave de rastreo y saldo antes de contar. Hora de la transacción leída cuando el archivo la trae.
- Reemplaza al script `CARGAR_ESTADO_CUENTA_BANCO.ctx` (retirado; respaldo en la etiqueta `banco-script-ctx-final`). Prototipo anterior en la etiqueta `banco-prototipo-3.5.0`.

## [Descargas 3.4.0] — 2026-10-18

### Agregado
- **Contabilizador · Terceros y cuentas**: sincroniza el catálogo y los clientes/proveedores de Contabilidad (solo lectura) y permite asignar a cada tercero cuentas por rol y moneda, a mano o en masa con Excel (exportar/importar con validación).

## [Descargas 3.3.0] — 2026-10-18

### Agregado
- Servicio interno del **SDK de Contabilidad** (crear póliza, asociar CFDI, borrar) y comando de laboratorio `--sdk-probar`. Primera pieza del Contabilizador; sin cambios visibles todavía.

## [Descargas 3.2.0] — 2026-10-18

### Agregado
- **Validación de totales**: pestaña «Total distinto» en el Mapa y columnas Total CFDI / Diferencia en el detalle, cuando el documento de Comercial o Premium no cuadra con su CFDI (típicamente una retención sin capturar).

## [Descargas 3.1.0] — 2026-10-18

### Agregado
- **Cargar a Premium**: los XML se cargan al ADD de Comercial Premium con el mismo mecanismo que Contabilidad (botón en el Mapa, carga automática, consola `--cargar-premium`). Usuario y contraseña de Premium en Empresas y e.firma → Editar.

### Notas
- Columnas nuevas en `EmpresaPremium` (se crean solas).

## [Descargas 3.0.1] — 2026-10-18

### Corregido
- Comercial Premium también registra CFDI **recibidos**; el Mapa los muestra («En el ADD (sin documento)» / «Con documento») en vez de «n/a».

## [Descargas 3.0.0] — 2026-10-18 — Comercial Premium (solo lectura)

### Agregado
- Tercer sistema por empresa: **Comercial Premium**. El Mapa de CFDI dice qué CFDI emitidos ya timbró Premium, su documento y si están cancelados. Solo lee; Premium no guarda recibidos. Ver `descargas\DOCUMENTACION.md`.

### Notas
- Sin cambios en el addon. Tabla nueva `EmpresaPremium` (se crea sola).

## [Descargas 2.9.0] — 2026-10-18 — Perfil por empresa

### Agregado
- **Sistemas de CONTPAQi por empresa** (Comercial Pro, Contabilidad; Comercial Premium próximamente): Descargas funciona sola y cada sistema marcado activa su integración y sus pantallas; lo no marcado se oculta (menú, Descargas, CFDI, Panel, Empresas, Mapa). Las empresas de antes conservan lo suyo: el perfil se deduce de su configuración. Ver `descargas\DOCUMENTACION.md`.

### Notas
- Sin cambios en el addon de Comercial. Tabla nueva `EmpresaPerfil` (se crea sola).

## [Descargas 2.8.0] — 2026-10-18 — Expediente de CFDI en Excel

### Agregado
- **Expediente** (Mapa de CFDI y Reportes ejecutivos): Excel de 9 hojas con todos los datos de los XML de un periodo, impuestos por tasa y locales, pagos (REP), estado PPD, **IVA por flujo de efectivo** (base de devoluciones), complementos y observaciones. No depende de Comercial ni de Contabilidad. Comando `--expediente-resumen`. Ver `descargas\DOCUMENTACION.md`.

### Notas
- El addon de Comercial no cambia; sin esquema SQL nuevo.

## [Descargas 2.7.1] — 2026-10-18 — Mapa de CFDI: lo que solo está en el ADD

### Cambiado
- El Mapa de CFDI incluye los CFDI que están en el ADD y no en Descargas («Solo en el ADD» = meses por descargar del SAT); «con póliza» cubre todo el ADD. Tabla nueva `CfdiExterno`.

## [Descargas 2.7.0] — 2026-10-18 — Mapa de CFDI

### Agregado
- **Mapa de CFDI**: dónde está cada CFDI (SAT, tus XML, Comercial Pro, ADD y pólizas de Contabilidad) y qué falta en cada sistema, leído de cada sistema en solo lectura. Acciones «Cargar al ADD» / «Importar a Comercial» sobre lo que falta, exportación a Excel, y en el detalle del CFDI los **documentos de Comercial** («Ver documento», sin bloquear) y el **historial de pólizas**. Comandos `--verificar-sistemas` y `--cfdi`. Ver `descargas\DOCUMENTACION.md`.

### Notas
- El addon de Comercial no cambia. Esquema nuevo de Descargas (4 tablas), se crea solo. Plan completo: `docs\desarrollo\PLAN_MAPA_CFDI_Y_CONTABILIZADOR.md`.

## [Descargas 2.6.1] — 2026-10-18 — Contabilidad: configuración a la vista

### Cambiado
- La conexión con Contabilidad se configura en **Empresas y e.firma → Editar** (tarjeta «Integración con CONTPAQi Contabilidad», con Probar acceso), también al agregar una empresa; columna «Contabilidad» en la lista y botón «Configurar Contabilidad» en Descargas del SAT. Antes solo estaba detrás de un clic derecho.

## [3.2.2] — 2026-10-18 — Instalador: actualizar sin volver a escribir la conexión, y «Actualizar todas»

### Cambiado
- **Instalador de empresas rediseñado** (barra lateral con pasos, tarjetas, filtros, estados en etiquetas de color, versión `3.1.2 → 3.2.1` por empresa). La pantalla de bienvenida avisa si es **instalación nueva, actualización (`3.2.0 → 3.2.1`) o reinstalación**.
- **Detecta las instancias de SQL Server** del equipo (registro y servicios) y ya no propone un nombre fijo (`COMPAC2022`). **Buscar en la red** agrega otros servidores.
- **Recuerda la conexión** de la instalación anterior y entra sola: una actualización no vuelve a pedir servidor, usuario ni contraseña. Se guarda **cifrada con DPAPI** (`broslmv_cred.dat`, la misma que lee la consola, el runner y el host); el instalador ya no deja la contraseña en texto plano en `broslmv_conn.txt`.

### Agregado
- **Actualizar todas (N)** e **Instalar pendientes (N)**: todas las empresas de una vez, con barra de avance, sin ventanas por cada error y sin detenerse si una falla. **Seleccionar todas** marca las que se ven con el filtro.
- `BrosLMV-Instalador.exe --solo-empresas`: abre directo la pantalla de empresas, sin reinstalar el runtime ni pedir administrador.

### Notas
- Sin cambios funcionales en el addon ni en el esquema SQL: la versión sube porque cambia el instalador del paquete.

## [Descargas 2.6.0] — 2026-10-17 — Carga de XML al ADD de Contabilidad

### Agregado
- **BrosLMV.Descargas 2.6.0: «Cargar a Contabilidad».** Sube los XML descargados (recibidos y emitidos) al ADD de una empresa de CONTPAQi Contabilidad usando el servidor de aplicaciones de CONTPAQi, sin abrir Contabilidad y sin escribir por SQL. Configuración por empresa (empresa de Contabilidad, usuario, contraseña cifrada) y carga automática tras cada descarga. Ver `descargas\DOCUMENTACION.md`.

### Notas
- El addon de Comercial no cambia (sigue en 3.2.1); solo hay instalador nuevo de Descargas. Esquema SQL nuevo de Descargas (tabla `EmpresaContabilidad`, columna `FechaCargadoContabilidad`), se crea solo.

## [3.2.1] — 2026-10-13 — Crear documentos desde Descargas: salida limpia

### Corregido
- Al cerrar la ventana «Crear documentos desde XML» abierta desde BrosLMV.Descargas, Descargas mostraba un aviso de error («No se pudo abrir la creación de documentos») aunque los documentos ya se habían creado bien. El Runner ahora termina con código 0 después de una ventana y Descargas da por buena toda ejecución que imprima «OK (…)».

## [3.2.0] — 2026-10-12 — Descargas se abre desde Comercial

### Agregado
- Plantilla **Abrir BrosLMV Descargas** (`ABRIR_DESCARGAS`, categoría Documentos): un botón de Comercial que abre BrosLMV.Descargas con el RFC de la empresa activa, o lo trae al frente si ya estaba abierto o escondido en la bandeja. Guía en `docs/ABRIR_DESCARGAS.md`. Requiere BrosLMV.Descargas 2.5.0 para unificar copias.
- **Crear documentos desde XML sin abrir Comercial.** BrosLMV.Descargas 2.5.0 abre esa misma ventana con el Runner: eliges los CFDI recibidos, pulsas **Crear documentos**, eliges el usuario de Comercial y se abre la ventana con esos XML. Los documentos, las altas de proveedor y la póliza se crean con el motor de CONTPAQi igual que dentro de Comercial, a nombre del usuario elegido (probado en el laboratorio). El pedido (`crear_doc_pedido.json`) vale 24 h y se consume al abrirse; dentro de Comercial sigue funcionando con la selección de la lista.
- La plantilla lleva el marcador `job: safe-offline` (el Runner solo abre scripts marcados): trae su propia ventana y no crea nada hasta que se pulsa «Crear».

### Cambiado
- **BrosLMV.Runner 0.5.0**: con `--userid` asigna ese usuario al motor (antes los documentos quedaban con creador 0) y, si un script C# deja una ventana abierta, el Runner espera a que se cierre en vez de terminar de inmediato.

### Corregido
- «Crear documentos desde XML» fallaba en bases sin el campo `Proyecto` en las partidas de documento (`Invalid column name 'Proyecto'`): ahora solo lo usa si existe, y el reparto entre proyectos avisa cuando la base no lo tiene.

### Notas
- Sin cambios de esquema SQL. La plantilla nueva se instala con las demás de fábrica.
- BrosLMV.Descargas 2.5.0 se publica por separado (ver `descargas/DOCUMENTACION.md`).

## [3.1.4] — 2026-10-08 — Consola gris clara y ayudas de programacion

### Cambiado
- Contexto y SDK visibles al iniciar; se conservan el interruptor y la restauracion al salir de Zen.
- Editor, biblioteca, resultados y referencias en grises claros suaves. Sintaxis de alto contraste, seleccion azul suave y linea activa discreta; sin fondo blanco intenso ni editor oscuro.
- Barra de acciones compacta y contexto de altura adaptable para conservar referencias legibles en ventanas pequenas.

### Agregado
- Completado de `ctx.` y `ctx.erp.` desde el catalogo del lenguaje activo, al escribir punto o con Ctrl+Espacio; filtrado por prefijo, sin sugerencias dentro de comentarios/cadenas. No es analisis semantico de variables.
- Sangria de cuatro espacios, continuidad de sangria al pulsar Enter y apertura de bloques C#/Python; resaltado de parejas de parentesis, corchetes y llaves.
- Referencias del SDK sincronizadas con C#/Python/SQL y filtro por nombre, descripcion o categoria.
- Busqueda con mayusculas opcionales y palabras completas; coincidencias actualizadas al editar y cambiar de pestana.
- Ctrl+S para guardar, Ctrl+Shift+S para guardar como y Ctrl+N para otro script.

### Corregido
- La configuracion inicial ya no sobrescribe las palabras clave de Python/SQL con las de C#.
- Los recursos graficos de las pestanas de salida se liberan tras cada repintado.
- Prueba aislada ampliada para comprobar ayudas de programacion y layout con inspector visible. Sin cambios de motor, API publica, permisos ni bases.

## [3.1.3] — 2026-10-07 — Consola clara con editor oscuro (requiere instalar)

### Cambiado
- Consola rediseñada a partir del recorrido del sitio: biblioteca clara, selector visible C#/Python/SQL, editor Scintilla oscuro con acento amarillo y salida debajo. Contexto, referencias y tokens se muestran con **Contexto y SDK**; no se eliminan.
- Controles de fuente, ajuste de línea, búsqueda y Zen junto al editor. Importar paquete pasa a **Más opciones**. Se conservan los scripts, el motor de ejecución, el historial y los controles de acceso.

### Corregido
- Cambiar de pestaña sincroniza el lenguaje, el resaltado y el ajuste de línea. Crear una pestaña oculta el editor anterior.
- El indicador de guardado ya no altera el estado de edición; borrar todo también marca cambios, y guardar los limpia tras persistir correctamente.
- Al salir de Zen se restaura la visibilidad elegida del contexto.

### Verificación
- Prueba de layout aislada en `build/consola/verificar_diseno.ps1`: copia temporal sin SQL ni conexión a Comercial; comprueba cambios de lenguaje, pestañas, estado y dimensiones, y produce imágenes de la ventana nativa.
- Se repararon rutas con un carácter de control en once pruebas heredadas; se recompiló el Runner local antes de repetir la batería. El resultado completo y el estado del candidato se registran en `ESTADO.md`.
- `build/generar_instalador.ps1 -MantenerComercialAbierto` permite preparar el paquete sin cerrar Comercial ni instalarlo; sin ese parámetro se conserva el comportamiento anterior.
- Para completar la aplicación local se igualan las entradas de `Title` en ocho referencias de prueba (NULL explícito, conservando la comparación estricta del campo) y el caso 20 prepara de forma idempotente su producto con series solo en el laboratorio autorizado. No se cambian plantillas históricas ni código de ejecución por estos ajustes.
- Actualización local de solo Consola con `build/consola/actualizar_local.ps1`: exige 46 pruebas en verde, respaldo y registro COM de 32 bits; no cierra Comercial a la fuerza ni provisiona empresas.

## [3.1.2] — 2026-10-07 — El instalador ya no se queda en «Instalando» (requiere instalar)

### Corregido
- **Instalador y desinstalador atorados en «Instalando».** Al registrar el componente COM se lanzaba `reg.exe` y se leían sus dos salidas una después de la otra; `reg query` lista un subárbol por cada versión de BrosLMV que se ha registrado en el equipo y, con muchas versiones, llenaba el buffer de la primera salida y el instalador esperaba para siempre. Ahora se leen a la vez y cada paso externo tiene un límite de dos minutos. Si ya tienes un instalador atorado: termina el proceso `reg.exe` desde el Administrador de tareas (como administrador) o reinicia, y vuelve a instalar la 3.1.2.

## [3.1.1] — 2026-10-07 — Numeración externa opcional y Runner con conexión protegida (requiere instalar)

### Agregado
- **Numeración externa opcional:** `NuevoDocumento` acepta `folioPrefixOverride` y `folioOverride` juntos y usa esa identidad sin invocar `GetFolioPrefix`/`GetNextFolio`. Valida entero positivo y rechaza una identidad existente (incluye documentos cancelados o eliminados). Omitir ambos mantiene la numeración automática. El consumidor es responsable de la exclusividad de la serie, la reserva atómica y la idempotencia (ver `NUMERACION_EXTERNA.md`). **Validación nativa en laboratorio pendiente.**
- **Runner 0.4.0 (versión propia, independiente del addon):** canal `--conn-stdin`, rechazo de argv simultáneo, `--check-connection` con SELECT, errores de arranque censurados. Contrato y límites en `RUNNER_SEGURIDAD.md`.
- **Crear documentos desde XML:** repartir un gasto entre proyectos, por porcentaje o por importe.
- Guías nuevas: `RECEPCIONES_Y_COLAS`, `RENTABILIDAD_SIN_FACTURA`.

## [3.1.0] — 2026-10-07 — Plantillas clasificadas y con guía propia (requiere instalar)

### Cambiado
- **Clasificación de las plantillas de fábrica** por área de trabajo (campo `Categoria:` de la cabecera): **Ventas** (Crear documento de venta ×4), **Compras** (Crear documento de compra ×4), **Cuentas por cobrar** (Cobro a cliente ×4 y Estado de cuenta de clientes), **Cuentas por pagar** (Pago a proveedor ×4 y Estado de cuenta de proveedores) y **Documentos** (Trazabilidad, Asignar centro de costo, PDF masivo, Crear documentos desde XML y Configuración de formato). Antes: Documentos, Reportes, Tesorería y Trazabilidad.
- **Documentación sobre la plantilla, no sobre el código:** cada plantilla declara su propia guía (`Documentacion:`). Guías nuevas `CREAR_VENTA`, `CREAR_COMPRA`, `COBRO_CLIENTE` y `PAGO_PROVEEDOR` (reemplazan a `CREAR_DOCUMENTO` y `COBRO_PAGO`); las demás guías pierden las secciones para desarrolladores. Todo lo de mantenimiento y pruebas pasó a `docs/desarrollo/PLANTILLAS_DESARROLLO.md` (no se distribuye).
- **El código de las plantillas se entrega sin comentarios** (queda la cabecera con nombre, categoría, guía y una línea de descripción). Las piezas de `build/plantillas_documentos/` conservan sus comentarios para quien programa; `generar.py` los quita al armar (`sin_comentarios.py`).

## [3.0.3] — 2026-10-03 — Crear documento separado en ventas y compras (requiere instalar)

### Cambiado
- **«Crear documento» ahora son plantillas separadas por lado** (`CREAR_VENTA_*` y `CREAR_COMPRA_*`, en C# y Python, HTML y Windows Forms): ventas (factura de cliente, pedido, remisión) y compras (factura de compra, orden de compra, recepción). Cada una ni siquiera carga las personas del otro lado. El instalador mueve las anteriores `CREAR_DOCUMENTO_*` a `scripts\_archivo`.
- **Más control al crear documentos** (núcleo C# y Python): antes de escribir nada se valida que el almacén exista en la empresa, que el cliente/proveedor exista y no esté eliminado, que los productos existan, que la condición de pago aplique a ventas o compras, que las fechas sean válidas (la entrega no puede ser anterior al documento) y que, en moneda extranjera, haya tipo de cambio mayor a cero (en pesos siempre es 1).
- **Dólares y pesos:** los precios y costos del catálogo están en pesos; en un documento en otra moneda se convierten con el tipo de cambio capturado y, al cambiar de moneda, se reconvierten las partidas (las de un documento de origen se respetan). La ventana muestra el equivalente en pesos.

## [Sin versión] — 2026-10-03 — Cobros y pagos con moneda, parcialidades e historial (solo scripts)

No cambia el addon: **no requiere instalar**, basta publicar las plantillas actualizadas (`build\laboratorio\publicar_scripts_lab.ps1`). Los botones ya creados guardan su propia copia del código: hay que volver a crearlos desde la plantilla nueva.

### Agregado
- **Cobros y pagos en moneda extranjera** (las 8 plantillas): la cuenta tiene su moneda y el documento la suya; lo que se captura en «Aplicar» va en la moneda de la cuenta, la ventana pide el **tipo de cambio solo cuando hace falta** (sugiere el del catálogo) y muestra, por documento, cuánto baja su saldo **en su propia moneda**. Combinaciones validadas contra el modelo nativo de Comercial; las no soportadas se rechazan con un mensaje.
- **Parcialidades:** cada documento muestra sus parcialidades (vencimiento, importe, pagado, saldo); se aplica en orden o a la parcialidad elegida.
- **Estado de pago por documento y detalle:** fichas «pagado N %», «N cobros / pagos», «N notas de crédito», y un detalle por documento con cada aplicación (cobro, pago o nota de crédito) con folio, fecha, parcialidad y tipo de cambio.

### Cambiado
- **Una sola operación (un folio) por movimiento**, con un renglón por documento y parcialidad, como la pantalla nativa de Tesorería (antes: una operación por documento). La operación guarda ahora los campos que Comercial llena: signo, moneda, tipo de cambio, importe en letra, descripción y fecha de afectación.
- La cartera, antigüedad, pronóstico y saldos de la persona se muestran en pesos.

## [3.0.2] — 2026-10-03 — Cobros y pagos separados

### Cambiado (requiere instalar: el instalador retira las plantillas anteriores)
- **«Cobro a cliente» y «Pago a proveedor» ahora son plantillas separadas** (`COBRO_CLIENTE_*` y `PAGO_PROVEEDOR_*`, en C# y Python, HTML y Windows Forms): quien lleva cuentas por cobrar no ve las cuentas por pagar, y al revés; cada una ni siquiera carga los datos del otro lado y rechaza el otro tipo de movimiento. Reemplazan a `COBRO_PAGO_*`: el instalador mueve las anteriores a `scripts\_archivo` (no las borra).

### Corregido (solo scripts)
- **Python con pythonnet:** los campos numéricos (`NumericUpDown`) devuelven `System.Decimal`, que no se convierte con `float()`; se usa `Convert.ToDouble`.
- La ventana de Windows Forms de Python se abre al frente y las ventanas HTML de Python terminan el script unos 10 segundos después de cerrarse.

## [3.0.1] — 2026-10-03 — Ventanas HTML en vivo (requiere instalar)

Esta versión separa lo que **sí requiere instalar** (componentes nuevos del addon) de lo que **solo son scripts** (se actualizan sin instalar: basta publicar el script en la base).

### Agregado (componentes del addon: requiere instalar)
- **Respuestas `__JS__` en `ctx.ShowHtmlModeless`:** el script contesta a la página con JavaScript sin repintarla (consultas en vivo). Las plantillas WebView2 de C# las necesitan; sin esta versión se ve el texto `__JS__respuesta(...)` en pantalla.
- **`window.close()` cierra la ventana HTML** (`ctx.ShowHtmlModeless` y `ctx.show_html`): lo usan las ventanas HTML en vivo de Python para cerrarse al guardar o cancelar.
- **Páginas HTML grandes** (más de ~1.5 MB) se cargan desde un archivo temporal, y la depuración remota de WebView2 (`BROSLMV_WEBVIEW_DEBUG_PORT`) para pruebas.

### Cambiado (solo scripts: se actualizan sin instalar)
- Plantillas «Crear documento» y «Cobro/Pago»: WebView2 al máximo en C# y Python (gráficas, paleta, vista previa, borrador, etc.), Windows Forms rehecho y **Python idéntico a C#**, y corrección del error de las plantillas Python al leer la empresa (ver las entradas de 3.0.0).

> **Regla:** si un cambio toca el addon (ClsMain, Scripting, HostClient, el Host o el Runner) o agrega una función del SDK, sube la versión. Si solo cambia un script o una plantilla, no se sube la versión ni se instala: se publica el script.

## [3.0.0] — 2026-10-02 — Plantillas de fábrica para publicar

### Cambiado
- **«Saldos y estados de cuenta» se separó en dos plantillas:** **«Estado de cuenta de clientes»** (cuentas por cobrar, `ESTADO_CUENTA_CLIENTES`) y **«Estado de cuenta de proveedores»** (cuentas por pagar, `ESTADO_CUENTA_PROVEEDORES`). Son usuarios distintos: cada botón solo carga y muestra su lado (la prueba de humo #38 comprueba que no se mezclan). Se generan de una sola fuente (`build/saldos/`). Además trae, tomado de los reportes de «Cuentas por Cobrar/Pagar» de proyectos: **tarjetas de resumen** (vencido, vence en 7 días, semana que sigue, vigente, notas de crédito, total), **calendario de vencimientos**, **detalle del documento** (partidas, agenda de pago, pagos aplicados, «Abrir en Comercial»), filtros «Vence esta semana / la semana que sigue» y **Excel ejecutivo** (libro de 4 hojas armado con ClosedXML: Resumen con tarjetas, lectura rápida y 4 gráficas; Antigüedad; Documentos con totales que siguen al filtro; Vencimientos; más el estado de cuenta individual para mandar), probado con 30,000 documentos (unos 30 s). El instalador retira la plantilla anterior `SALDOS_ESTADOS_CUENTA.ctx` a `scripts\_archivo`.
- **Páginas HTML grandes:** las ventanas de BrosLMV (`ctx.ShowHtmlModeless`, `ctx.show_html`) cargan las páginas de más de ~1.5 MB desde un archivo temporal, porque `NavigateToString` de WebView2 se corta en 2 MB (un reporte con miles de documentos incrustados salía en blanco).
- **«Configuración de formato» ahora es también una plantilla visible** (Plantillas → Documentos → «Configuración de formato (gestor de formatos y Diseñador)»), no solo el botón que deja el instalador: se puede abrir, copiar y ver su documentación desde la Consola.
- **Python en Windows Forms rehecho: idéntico a la versión de C#** (documentos y cobros/pagos), con el mismo diseño, posiciones, colores y reglas; y las ventanas de Windows Forms alinean todos los controles de una fila en una banda común (cuadros con marco de altura fija, impuesto por omisión del 16 %). Corrige además un error de las plantillas Python («Incorrect syntax near '<'»): en Python `ctx.erp.OwnedBusinessEntityId` es una función y hay que llamarla.
- **Las ventanas WebView2 de «Crear documento» y «Cobro/Pago» ahora muestran todo el poder de una ventana web**, en C# y en Python: gráficas SVG en vivo (inteligencia de la persona, dona de antigüedad, pronóstico de vencimientos, comportamiento de pago), historial de precios con «Repetir último», margen y revisión previa en vivo (con avisos fiscales: PPD→complemento de pago, efectivo >$2,000, PUE/PPD y forma 99, RFC), paleta de comandos (Ctrl+K), pegar desde Excel y arrastrar CSV, vista previa o recibo imprimible, cinco estrategias de reparto, deshacer/rehacer, borrador automático y tema oscuro.
- **Python «en vivo»:** las plantillas Python con WebView2 abren la ventana sin bloquear a Comercial (`ctx.show_html(..., modal=False)`) y atienden la página con un servidor HTTP local (solo `127.0.0.1`, token secreto, latido): consultas en vivo, «Guardar y nuevo» y todo lo que hace la versión de C#. Receta en `UI_VENTANAS.md`; prueba de punta a punta sin Comercial en `prueba_python_servidor.py`.
- **`window.close()` cierra la ventana HTML:** en toda ventana de BrosLMV (`ctx.ShowHtmlModeless`, `ctx.show_html`), la página puede cerrarla con `window.close()`.
- **«Crear documento» y «Cobro a cliente / Pago a proveedor» en Windows Forms, rehechos con el estilo clásico de Comercial** (cinta oscura con acciones e información del documento, grupos numerados, etiquetas arriba de cada campo, nada encimado). «Crear documento» ahora captura **moneda y tipo de cambio, centro de costo** y, en la factura de cliente, **uso del CFDI, forma y método de pago** (con las reglas PUE/PPD y forma 99), también en la versión HTML; el importe total sale **en letra**. Cobros y pagos suman **antigüedad de saldos con barras** y la columna «Aplicar» editable. El humo #39 comprueba que los datos fiscales, la moneda y el centro de costo quedan guardados.
- **«Cobro a cliente / Pago a proveedor» rediseñado** con el mismo diseño de «Crear documento» (C# HTML, C# Windows Forms y Python HTML): cinta de acciones (Registrar F5, Registrar y nuevo F6), fecha, folio probable y cuenta predeterminada; personas con saldo primero y su antigüedad de saldos, vencido, crédito y último movimiento; **monto recibido con «Distribuir» (más antiguos primero)**, marcar todos o vencidos; resumen con cuánto quedaría y avisos; últimos cobros o pagos de la persona. La versión HTML consulta en vivo y refresca los saldos después de registrar. La versión Windows Forms de C# ya no es modal. El humo #40 prueba el catálogo ampliado y las consultas en vivo.
- **«Crear documento» rediseñado** (C# HTML, C# Windows Forms y Python HTML): cinta de acciones al estilo de Comercial (Guardar y abrir F5, Guardar y nuevo F6, Limpiar, Cancelar), información del documento (fecha, folio probable, almacén), tipos en grupos Ventas/Compras, tarjeta de la persona con RFC, saldo, crédito, descuento y último documento, **pendientes de surtir de esa persona al elegirla**, partidas con **existencia por almacén**, código de barras y marcas de lote/serie, resumen con avisos (crédito, existencia, precio en cero) y últimos documentos clicables. **Siempre abre el documento nativo** y, si no puede, lo avisa. La versión HTML consulta a Comercial en vivo (nuevo `__JS__` en `ctx.ShowHtmlModeless`). La versión Windows Forms de C# ya no es modal. El humo #39 prueba el catálogo ampliado y las consultas en vivo.
- **Estados de cuenta: una venta ya facturada no se cuenta dos veces.** Comercial deja la venta con su propio saldo y la factura lleva la deuda; ahora a un documento que no es factura ni nota de crédito se le resta lo ya facturado a partir de él (misma regla que la columna «Facturado» de Comercial). Probado con ventas facturadas por completo, en parte y sin facturar (humo #44).
- **Ninguna ventana de BrosLMV bloquea Comercial:** «Configuración de formato», «Asignar centro de costo», «PDF masivo», «Crear documento» y «Cobro o pago» (versiones C#) ya no son modales: se pueden minimizar y se sigue trabajando en Comercial (`ctx.ShowHtmlModeless`). La ventana de avance de «PDF masivo» también. Las versiones Python de «Crear documento» y «Cobro o pago» siguen siendo modales (Python no tiene aún un equivalente).
- **Diseñador:** **asas para estirar** (ancho, alto) y **mover arrastrando** (antes o después de otro elemento, o dentro de un contenedor); **unión guiada** en el constructor de referencias; se instala **autocontenido** (no requiere .NET en el equipo) y el humo #41 prueba el programa real con `--prueba`.
- **El Diseñador de formatos es un programa aparte** (`BrosLMV.Disenador.exe`, carpeta `designer/`, se instala en `C:\BrosLMV\disenador`): se puede minimizar y Comercial sigue libre. Muestra **valor y origen de cada etiqueta**; el constructor de referencias admite **vistas, uniones** y **SQL ejecutable** (solo lectura). Para volver atrás: `git revert` del commit «diseñador como programa aparte».
- **«Configuración de formato» → Diseñar formato…:** **Diseñador de formatos** visual (reemplaza al editor de código): lienzo con valores reales y etiquetas como fichas, campos arrastrables, propiedades de letra/color/caja/borde, tablas (columnas y filas), logo e imágenes, deshacer/rehacer, modos Código y Vista final, ajustes de página, marca de agua, paleta de colores global, CSS y JavaScript avanzados, y **constructor de referencias sin SQL** que se guarda en el Diccionario de referencia.
- **«Configuración de formato» → Editar formato…** (versión anterior, ya reemplazada por el Diseñador): editor integrado con **vista previa en vivo** con un documento real de ese tipo (sin guardar para probar), catálogo buscable de **todas** las etiquetas (columnas del documento, referencias propias y Diccionario de referencia), aviso de etiquetas sin valor, respaldo automático al guardar y aviso si el formato es el predeterminado de Comercial. Antes abría el archivo con el programa predeterminado.
- **«PDF masivo»:** nueva **Vista previa** por tipo de documento (cambia de documento y de formato, avisa las etiquetas del formato que salen sin valor); respeta la **carpeta y el patrón propios** de un tipo personalizado en «Configuración de formato»; el reporte final lista las etiquetas sin valor.
- **«PDF masivo» y «Generar documento (PDF)»:** en un documento **timbrado** el QR es el de **verificación del SAT** (UUID, RFC emisor y receptor, total y últimos 8 del sello) en lugar de un texto simple; y «PDF masivo» lee el Diccionario de referencia una sola vez por ejecución (6 documentos: de ~37 s a ~7 s).
- **«Asignar centro de costo»** trabaja solo con los **documentos seleccionados en la lista** (se quitó la búsqueda por filtros); la ventana los muestra antes de la vista previa.

### Corregido
- **«Asignar centro de costo»** decía «esta empresa no tiene centros de costo» cuando los centros se crean **globales** (`OwnedBusinessEntityID = 0`, como los crea Comercial en una base nueva): ahora lista los de la empresa y los globales.

### Agregado
- **Librerías nuevas en el instalador (`C:\BrosLMV\lib`):** **MailKit/MimeKit** (correo), **PDFsharp y MigraDoc** (PDF por código: reportes, unir, marcar), **ZXing.Net** (códigos de barras) y **CsvHelper** (CSV), listas para usar con `#r` en cualquier script. Probadas juntas con el Runner (humo #43). El instalador pasa de 125 a ~130 MB.
- **Documentación nueva `docs/LIBRERIAS.md`:** catálogo de las librerías y componentes que ya trae BrosLMV (con versión, licencia, uso y ejemplos), candidatas por agregar, guía para Power BI y cómo sumar una librería nueva.
- **«Trazabilidad del documento» rediseñada:** el flujo se ordena por **tipo de documento** (solicitud → pedido/orden → entrega/recepción → factura → nota de crédito) y por carril (venta, compra, inventario), no por quién nació de quién; cada tarjeta muestra folio **e ID**; debajo, el **detalle del documento elegido** (partidas con su unidad y equivalencia en unidad base, de dónde viene cada partida y cuánto falta por recibir/facturar, **lotes, series, pedimentos**, pagos y cobros con forma de pago y cuenta). Se quitó la columna de «evidencia». Exporta a CSV el documento o toda la cadena.
- **`build/laboratorio/publicar_scripts_lab.ps1`:** publica las plantillas como scripts del laboratorio (con su hash) para editarlas y probarlas en Comercial sin generar una versión nueva del instalador.
- **`ctx.ShowHtmlModeless`** (SDK, C#): ventana HTML (WebView2) que **no bloquea**: el script termina y cada mensaje de la página llega a una función tuya en el hilo de Comercial, donde sí se puede llamar a `ctx.erp.*`. Resuelve el aviso de XEngine «the other application is busy» al abrir un documento desde una ventana HTML (la ventana modal `ShowHtmlFormulario` bloquea el hilo que Comercial necesita para cargarlo). «Trazabilidad del documento» y «Saldos y estados de cuenta» ya la usan.
- **Plantilla «Trazabilidad del documento»** (`instalador/scripts/TRAZABILIDAD_DOCUMENTO.ctx`, documentación en `docs/TRAZABILIDAD_DOCUMENTO.md`): muestra de dónde viene y a dónde fue cualquier documento, en las dos direcciones
  y a través de todos los pasos (Solicitud → Orden de compra → Recepción → Factura → Pago; Cotización → Pedido → Remisión → Factura → Cobro), incluidos los módulos clonados (se clasifica por `ModuleIDBase`).
  Junta las **cuatro** formas en que se ligan los documentos: `SourceDocumentID` y `DestinationDocumentID` del encabezado, `SourceDocumentItemID`/`SourceDocumentID` de la partida y `DeliverDocumentItemID`.
  Si un vínculo existe **solo** por `DestinationDocumentID` (el caso de «varias órdenes → una factura», que el sistema no puede expresar con un único `SourceDocumentID`) lo dibuja discontinuo y lo marca como manual.
  Muestra cantidades por partida, pagos/cobros aplicados, saldo y documentos cancelados; clic centra, doble clic abre el documento, exporta a CSV. Solo lee.
- **Datos de demostración en el laboratorio** (`build/laboratorio/sembrar_demo_trazabilidad.ps1`): 3 órdenes de compra → 1 factura consolidada («DEMO TRAZ…» en `BROSLMV_DESARROLLO`) para ver el caso de varios orígenes hacia un destino sin abrir otras bases.
- **Plantilla «PDF masivo de documentos»** (`instalador/scripts/PDF_MASIVO_DOCUMENTOS.ctx`, `docs/PDF_MASIVO_DOCUMENTOS.md`): genera el PDF de **todos** los documentos seleccionados (los botones de PDF solo procesaban el primero), con el formato HTML de cada módulo,
  el patrón de nombre y la carpeta de «Configuración de formato». Avance con **Cancelar**, un documento con problemas no detiene a los demás, reporte final con el motivo de cada fallo, y salida como PDF sueltos, ZIP, un solo PDF unido o ZIP + unido.
- **`BrosLMV.HtmlToPdf.exe` — modo lote** (`--lote <manifiesto> [--timeout-doc] [--unir] [--zip]`, `--soporta-lote`): una sola instancia de WebView2 para todo el lote (antes se pagaba el arranque por documento), salida línea por línea en UTF-8 y códigos de salida (0 todo bien, 7 hubo fallos).
  Unir usa PDFsharp (MIT). Probado con 4 documentos (uno inexistente), unir y ZIP: 3 PDF, un unido de 3 páginas y un ZIP de 3 archivos en unos 3 s.
- **Prueba de humo #37** (`build/humo/casos/37_pdf_masivo.ps1`): corre la plantilla real contra el laboratorio con el motor del repositorio: PDF sueltos, ZIP, unido, ZIP+unido y un módulo sin formato que se omite.
- **Prueba de humo #35** (`build/humo/casos/35_trazabilidad_documento.ps1`): corre la plantilla real con `BrosLMV.Runner` contra el laboratorio (`BROSLMV_DESARROLLO`) y comprueba la cadena, la raíz, la evidencia y el documento aislado.

- **Plantilla «Asignar centro de costo de forma masiva»** (`instalador/scripts/ASIGNAR_CENTRO_COSTO.ctx`, `docs/ASIGNAR_CENTRO_COSTO.md`): pone un centro de costo ya existente a muchos documentos de una vez. Elige por selección de la lista o
  por filtros (fechas, módulos de la empresa, cliente/proveedor, título, centro actual); dónde (encabezado, partidas o ambos) y a cuáles (solo vacíos o reemplazar); vista previa; todo el lote en una transacción;
  bitácora `zzBrosCentroCostoLog` y **Deshacer** del último lote (solo restaura lo que sigue valiendo lo que puso el lote). Omite cancelados, eliminados y documentos abiertos por otro usuario; no toca pólizas ya generadas ni cobros/pagos.
  Medido en bases reales: el centro de costo del **encabezado** es el que usan decenas de miles de documentos; el de partida casi nadie.
- **Prueba de humo #36** (`build/humo/casos/36_asignar_centro_costo.ps1`): corre la plantilla real contra el laboratorio (`BROSLMV_DESARROLLO`) y lo deja todo como estaba.
- **Plantilla «Saldos y estados de cuenta»** (`instalador/scripts/SALDOS_ESTADOS_CUENTA.ctx`, `docs/SALDOS_ESTADOS_CUENTA.md`): cuentas por cobrar y por pagar con **fecha de corte** y antigüedad (vigente, 1-30, 31-60, 61-90, más de 90), documentos con saldo (doble clic abre el documento) y estado de cuenta de cada cliente o proveedor con saldo inicial y saldo corriente; exporta a CSV (Excel). El saldo se reconstruye desde los hechos (Total − pagos vigentes ≤ corte − notas de crédito aplicadas) y no de `Balance`; qué es cliente/proveedor y qué suma/resta sale de los parámetros del módulo (`DocRecipient`, `FinancialAffectation`), clones incluidos. Solo lee.
- **Datos de demostración de saldos** (`build/laboratorio/sembrar_demo_saldos.ps1`): 10 facturas de cliente y de compra «DEMO SALDOS…» en `BROSLMV_DESARROLLO`, con fechas atrasadas, cobros y pagos aplicados (receta SQL de `AplicarCobro.ctx`).
- **Prueba de humo #38** (`build/humo/casos/38_saldos_estados_cuenta.ps1`): el saldo reconstruido coincide documento por documento con `Balance` (corte = hoy) y con un cálculo independiente en SQL (corte anterior).
- **Plantillas «Crear documento»** (cuatro variantes: C# y Python × ventana HTML y Windows Forms; `instalador/scripts/CREAR_DOCUMENTO_*`, `docs/CREAR_DOCUMENTO.md`): crean factura de cliente, pedido, remisión, factura de compra, orden de compra y recepción de compra con el patrón completo (perfil del módulo, partidas con descuento e impuesto, inventario según `StockAffectation`, agenda de pago rehecha desde la condición de pago) y **documentos derivados**: partir de una o varias órdenes de compra (o un pedido) con solo lo que falta por surtir **por tipo**, ligando cada partida a la suya. El núcleo y el formulario HTML se escriben una sola vez en `build/plantillas_documentos/` y `generar.py` arma las cuatro.
- **Pruebas #39 y Python** (`build/humo/casos/39_crear_documento.ps1`, `build/plantillas_documentos/prueba_python.py`): la primera crea de verdad los seis tipos en el laboratorio y comprueba totales, vínculos, pendientes, kardex y agenda 50%-50%; la segunda ejecuta el núcleo Python con un `broslmv` simulado.
- **Plantillas «Cobro a cliente / Pago a proveedor»** (avanzadas, no nativas; cuatro variantes C#/Python × HTML/Windows Forms; `instalador/scripts/COBRO_PAGO_*`, `docs/COBRO_PAGO.md`): aplican un cobro o un pago a uno o varios documentos con saldo con la receta de SQL directo de siete tablas (operación financiera 248/247, aplicación, espejo, transferencia bancaria, impuestos proporcionales, nuevo saldo), una transacción por documento, folio con candado y saldo revalidado dentro de la transacción. No generan póliza ni manejan multimoneda; el aviso está en la ventana y en la documentación.
- **Pruebas #40 y Python de cobros** (`build/humo/casos/40_cobro_pago.ps1`, `build/plantillas_documentos/prueba_python_pagos.py`): la primera aplica cobros y pagos de verdad en el laboratorio (parcial, liquidación en efectivo, pago a dos facturas, rechazos); la segunda ejecuta el núcleo Python con un `broslmv` simulado.

### Cambiado
- **Las plantillas ya no se escriben a mano en `Consola.cs`**: una plantilla de fábrica es cualquier script de la carpeta `scripts` cuya cabecera diga `// Plantilla: <nombre>` (en Python `# Plantilla:`, en SQL `-- Plantilla:`),
  con `Categoria:` (carpeta del árbol) y `Documentacion:` opcionales. Agregar una plantilla ya no exige tocar el código del addon.
- **Instaladores** (`Instalar.ps1` y el `.exe`): refrescan en cada instalación todas las plantillas que traen ese marcador. `generar_instalador.ps1` convierte la documentación de cada plantilla desde `docs/<nombre>.md`.
- **Manual (§10.5):** `DestinationDocumentID` **no es letra muerta**: seis vistas nativas la leen (globalización de ventas y «asignar factura de compra a orden de compra»), también en una base de fábrica limpia. Quién la escribe de forma nativa **no está demostrado**: en dos empresas de clientes la traen 97 y 221 documentos, pero esas empresas tienen scripts propios. La nota anterior («no se usa») se corrigió.
## [2.99.0] — 2026-10-01 — SDK: funciones nativas de Comercial

### Agregado
- **24 funciones nuevas de `ctx.erp`** (C# y Python) sobre rutinas nativas de Comercial que ya existían pero no estaban envueltas, cada una con ficha en el catálogo y verificada en laboratorio con datos reales (`docs/SDK_FUNCIONES_NATIVAS.md`):
  - *Esquema y entorno:* `TableExists`, `FieldExistsInTable`, `GetModuleIDDocumentType`, `GetModuleDLLName`, `GetSecurityFunctionality`, `GetUserCanElevatePrivileges`.
  - *Parámetros por empresa (`engParameter`):* `GetDefaultValue`, `SaveDefaultValue`.
  - *Fecha y texto:* `GetLastDayMonth`, `DateFromString`, `ConvertDateTimeToUTC`, `GetFormatedDateValue`, `Pad`, `TruncateDouble`, `GetSerialNumberPrefix`, `GetSerialNumberNumValue`, `GetFormatedXML`, `GetMaxValueField`, `GetQRCode` (PNG en base64).
  - *Costos:* `GetCostLast`, `RecalcCostComercial`, `RecalcCostFiscal`.
  - *Cobros y pagos:* `RecalcPagosDocumento` (reparto de impuestos y saldos insolutos con la rutina de Comercial, `Payment.clsMain`) y `SaveAllTaxesPayment` (reparto de un cobro, sin inventar el que Comercial nunca generó). Cierra el hueco de los cobros insertados por SQL que quedaban sin reparto de impuestos.
- Caso de humo #34 (`build/humo/casos/34_sdk_funciones_nativas.ps1`).

### Corregido
- **`ctx.erp.AjustarSaldosInsolutos` nunca funcionó**: recibía un `documentId`, llamaba al motor con un solo parámetro y fallaba en silencio (`DISP_E_PARAMNOTOPTIONAL`, que `Com.Call` deja solo en `LastError`). Ahora recibe la **operación financiera** (`AjustarSaldosInsolutos(operacionId[, pagoConDocumentoId])`) y usa `Payment.clsMain`, que restauró los saldos en 12 de 12 cobros de prueba. El cambio de significado del argumento es seguro porque la versión anterior no tenía ningún efecto.

### Cambiado
- `ErpContext` pasa a ser `partial`; las funciones nuevas viven en `src/ErpSdkNativo.cs` (también incluido en `runner/BrosLMV.Runner.csproj`).

### Límites conocidos
- Pruebas hechas con copias locales de bases reales, nunca contra producción. Moneda extranjera en cobros: no validado. Crear un cobro completo por la vía nativa (objetos de `Document.dll`) sigue sin resolverse.

## [2.98.0] — 2026-09-29 — Manual y catálogo del SDK

### Agregado
- **Catálogo del SDK como única fuente** (`src/assets/sdk_catalogo.json`, incrustado en la DLL): 170 funciones públicas de `ctx.*` y `ctx.erp.*` (C#), del SDK de Python y de SQL/tokens,
  cada una con firma, descripción y ejemplo; **41 con ficha completa** (parámetros, qué devuelve, ejemplos en C# y Python, avisos y funciones relacionadas): consultas (`Scalar`, `Query`, `NonQuery`,
  `OpenConn`), `NuevoDocumento`, `AgregarArticulo`, `RecalcCompleto`, `Save`, `AffectStockNEW`, `RefreshGrid`, `AbrirDocumento`, `Timbrar`, `ShowHtml`, tokens y más. Se agregaron las 20 funciones
  públicas que no estaban documentadas (`OpenConn`, `ShowHtml`, `ShowHtmlFormulario`, `AbrirDocumento`, `Timbrar`, `RelacionarCFDI`…).
- **Manual del SDK** (HTML formal con buscador, filtro por lenguaje, guías y fichas): *Más opciones → Manual del SDK…*; también `docs/SDK_REFERENCIA.md` para leerlo en GitHub.
- **Guías** (`docs/SDK_GUIAS.md`): primer script en C#/Python/SQL, `Scalar`/`Query`/`NonQuery`/`OpenConn`, crear un documento paso a paso (con inventario, costos, saldos y póliza), refrescar el grid,
  tokens, ventanas y las reglas de BrosLMV para scripts que van a más de un cliente.
- **Panel de referencias de la Consola:** clic derecho sobre una función → *Ver ficha* (abre el manual justo ahí) o *Insertar ejemplo*. El panel ahora se llena del catálogo, no de listas en el código.
- **`build/sdk/verificar_catalogo_sdk.ps1`** (se corre en `generar_instalador.ps1`): el instalador no se genera si una función pública de `ctx`/`ctx.erp` no tiene entrada en el catálogo, o si una referencia
  cruzada está rota. Así el manual no se desactualiza. `build/sdk/generar_referencia_sdk.py` genera el manual desde el catálogo.

### Cambiado
- Para documentar una función nueva ya no se edita `Consola.cs`: se agrega su entrada a `src/assets/sdk_catalogo.json` (regla nueva en `CONTRIBUTING.md`).

## [2.97.1] — 2026-09-29 — Las claves no distinguen mayúsculas de minúsculas

### Corregido
- **`broslmv.mi_script`, `BrosLMV.Mi_Script` y `BROSLMV.MI_SCRIPT` son el mismo botón y el mismo script.** Antes la Consola conservaba la escritura tal cual y algunas comparaciones sí distinguían
  mayúsculas (los nombres reservados `CONSOLA`/`PRUEBA` del botón, favoritos y recientes de la Consola, y la lista de la biblioteca), así que dos escrituras de la misma clave podían tratarse como scripts distintos.
  Ahora todas esas comparaciones ignoran mayúsculas. Al guardar, si ya existe una clave igual con otra escritura no se duplica: se pregunta si reemplazarla y se conserva la escritura ya guardada.
  `CONSOLA` y `PRUEBA` quedan reservadas para guardar, sin importar cómo se escriban. El cuadro de guardar lo indica: «(no distingue mayúsculas)».
  (SQL y el sistema de archivos de Windows ya comparaban sin distinguir mayúsculas; por eso el botón siempre corrió el script correcto.)

## [2.97.0] — 2026-09-29 — Lenguaje sin recordar «lang:», clave siempre visible y respaldo de scripts

### Agregado
- **Selector de lenguaje** en la barra (botón *Lenguaje: C#* y clic en el lenguaje de la barra de estado): C#, Python o SQL. Al cambiarlo la Consola escribe (o quita) por ti la
  línea `# lang: python` / `-- lang: sql`; C# no lleva marca. Si el editor está vacío, deja un arranque mínimo (Python: `from broslmv import ctx`). Ya no hay que recordar la marca.
- **Respaldar todos los scripts…** (Más opciones): un archivo `.bros` por script de la empresa activa en la carpeta que elijas (con sus assets). Sirve de respaldo y para llevarlos a otra empresa o equipo.

### Cambiado
- **La clave del script es su nombre, sin nombre «bonito» aparte:** el script se llama igual que su botón (`BrosLMV.<clave>`). Al guardar, el cuadro muestra en vivo
  **«Se guardará como: BrosLMV.<clave>»** (los espacios y símbolos se cambian por `_`; se respetan mayúsculas y minúsculas). Así nadie escribe un nombre que luego no coincide con el botón.
- En la lista de **Plantillas** cada plantilla se muestra con su clave (`CREAR_DOC_DESDE_XML`); el nombre descriptivo queda en la ayuda emergente. El buscador encuentra por clave o por nombre.
- Manual: nueva sección «Dónde viven tus scripts» (SQL es la fuente de verdad; qué pasa si se borran archivos).

## [2.96.0] — 2026-09-29 — Editar botones que ya existen

### Agregado
- **Más opciones → Botones del ribbon…**: lista los botones del ribbon (por defecto los de BrosLMV; con «Incluir los de Comercial y otros productos» también los demás), con
  búsqueda por nombre, descripción o función. Al elegir uno se abre el mismo asistente en modo edición.
- **Cambiar nombre, descripción, ícono y la función que ejecuta** de cualquier botón (por ejemplo pasar uno de otro producto de `OtroProducto.X` a `BrosLMV.X`). En los
  botones que **no** son de BrosLMV solo se cambian esas propiedades (su ubicación y sus módulos no se tocan), se pide confirmación y se guarda copia.
- **Deshacer** restaura en su lugar el nombre, descripción, ícono y función anteriores (el `ControlID` no cambia, porque otras tablas de Comercial lo referencian).
  `zzBrosRibbonHist` guarda ahora el `ControlID` (se agrega la columna a las bases existentes).
- En **Editar botón** de un botón de BrosLMV, sección «Avanzado: función que ejecuta» para apuntarlo a otro script.

### Cambiado
- `RibbonAdmin`: una clave con punto (`Document.AbrirX`, `CFDI3.Y`) se trata como la función completa; una sin punto sigue siendo un script de BrosLMV. «Quitar botón» sigue
  limitado a botones de BrosLMV.

## [2.95.1] — 2026-09-29 — «Crear botón»: solo pestañas que sí se ven

### Corregido
- **El botón no aparecía** cuando se ponía en una pestaña que el módulo elegido nunca muestra. En Comercial cada pestaña se ve solo en cierto tipo de vista: «Lista»
  en las listas, «Contabilidad» solo en el catálogo de cuentas contables, «General» es propia de cada módulo, etc. Por ejemplo, un botón para *XML Recibidos*
  puesto en «Contabilidad» se guardaba bien pero no se veía nunca. El asistente ahora pide primero los **módulos** y **solo ofrece las pestañas que sí se ven ahí**
  (las demás salen desactivadas con la razón); con «En todos» avisa cuando una pestaña solo aparece en un tipo de vista («Lista (solo en las listas)»).
- La pestaña y la sección se resuelven **por módulo** al publicar: si el botón va a varios módulos y la pestaña es propia de cada módulo (como «General»),
  cada módulo recibe su fila en la sección de su propia pestaña (antes se usaba una sola, que solo servía a un módulo).

### Cambiado
- Paso 2 del asistente: primero **Módulos**, después **Pestaña** y **Sección**.
- Guía `docs/CREAR_BOTON.md`: explica qué pestañas se ven en qué módulos.

## [2.95.0] — 2026-09-29 — Asistente «Crear botón…» y catálogo de íconos BrosLMV

### Agregado
- **Asistente «Crear botón…»** (clic secundario sobre un script → *Crear botón…* / *Editar botón…*, o *Más opciones → Nuevo botón…* para crear el botón
  primero y el script después). Tres pasos con vista previa del ribbon: **1 · El botón** (nombre, descripción que sale al pasar el mouse, ícono),
  **2 · Dónde aparece** (pestaña y sección existentes o nuevas, en todos los módulos o solo en algunos) y **3 · Quién lo ve** (todos, grupos o usuarios;
  opcionalmente también en otras empresas). Ya no hay que escribir `BrosLMV.XXXX`, el nombre del ícono ni IDs. Guía: `docs/CREAR_BOTON.md`
  (botón *Ayuda* del asistente); diseño: `docs/DISENO_CREAR_BOTON.md`.
- **Catálogo de íconos BrosLMV:** 2,118 íconos modernos (colección Lucide, licencia ISC) convertidos a `.ico` (16/32/48 px) que el instalador copia a la carpeta de
  íconos de Comercial (`BrosLMV_<nombre>.ico`), con búsqueda en español y sugerencias según el nombre del botón. Junto a los 914 íconos nativos de Comercial y
  «Explorar…» para elegir un `.ico`/`.png` propio (se copia con el prefijo `BrosLMV_`). Licencia en `C:\BrosLMV\iconos\LICENCIA_Lucide.txt`.
- **Deshacer / Quitar:** cada cambio de un botón guarda copia en `zzBrosRibbonHist` (por empresa); el asistente puede restaurar el último estado o quitar el botón.
- Nuevas piezas: `src/RibbonAdmin.cs` (motor sobre `engRibbonTab/Group/Control/Menu`, todo en una transacción por empresa), `src/RibbonUi.cs` (ventana WebView2),
  `src/assets/crear_boton_app.html` (pantalla), `build/iconos/` (generador del catálogo; requiere Node.js al compilar).

### Cambiado
- `generar_instalador.ps1` genera la guía HTML y el catálogo de íconos antes de compilar; `Instalar.ps1` instala los íconos y el catálogo.
- **El instalador `.exe` (`instaladores/Empresas/RuntimeInstaller.cs`) hace ahora lo mismo que `Instalar.ps1`:** instala el catálogo de íconos, refresca
  la plantilla vigente `CREAR_DOC_DESDE_XML.ctx` y **mueve** las plantillas anteriores (PLANTILLA_*, EJEMPLO_*, PRUEBA_*, REQUISICION, SOLICITUD_COMPRA) a
  `scripts\_archivo\plantillas_anteriores_<fecha>\`. Antes solo lo hacía el script `.ps1`, así que quien actualizaba con el `.exe` no recibía esos cambios de la 2.94.0.
  `generar_exes.ps1` incluye la carpeta `iconos` en el paquete embebido.
- Solo se modifican botones `BrosLMV.*`; los nativos de Comercial no se tocan.

### Pendiente de verificar en Comercial
- Que el filtro por usuario (`IfUserIDIs`, una fila por usuario) lo respete el ribbon de Comercial, y si el botón aparece sin reiniciar tras `RefreshRibbon()`.
- Editar botones que no son de BrosLMV (por ejemplo los de otros productos, para cambiar su ícono o su función) queda para una versión posterior.

## [2.94.1] — 2026-09-29 — Consola: documentación siempre disponible y guardado más claro

### Corregido
- **«Ver documentación» ya no falla** con «No se encontró la documentación»: los HTML de las plantillas viajan **dentro de la DLL**
  (antes eran archivos sueltos en `C:\BrosLMV\docs\plantillas` que se perdían si no se copiaban). Si existe un archivo más nuevo en esa carpeta, sigue sirviendo de respaldo.
- Un script **Python sin la línea `# lang: python`** ya se reconoce (si su primera línea de código es `import x` o `from x import y`) en vez de intentar compilarse como C#.

### Cambiado
- **Categorizar** (clic secundario) ahora muestra un combo con las categorías que ya existen en la empresa (o permite escribir una nueva), igual que «Guardar como».
- **Guardar** acepta el nombre del botón con espacios y acentos («Crear docs XML» → `Crear_docs_XML`) y, para una plantilla, propone el nombre recomendado en su cabecera.
- Las plantillas muestran en su ayuda emergente el nombre con el que se guardan como botón (`BrosLMV.<NOMBRE>`).
- Plan de la Consola v3 documentado en `docs/PLAN_CONSOLA_V3.md`.

## [2.94.0] — 2026-09-28 — Documentos desde XML, ágil

### Agregado
- Plantilla C# **Crear documentos desde XML** (`CREAR_DOC_DESDE_XML.ctx`, con
  pestañas: Documentos, Proveedores, Partidas, Impuestos y Resultado). Crea Facturas de Compra o Gastos
  desde los CFDI recibidos con solo pulsar «Crear documentos»: da de alta los proveedores que falten,
  deja las partidas sin producto como renglón descriptivo (o crea el producto / exige uno, a elección) y
  muestra el avance. Detalle en `docs/CREAR_DOC_DESDE_XML.md`; diseño en `docs/DISENO_CREAR_DOC_DESDE_XML.md`.
- **El impuesto lo rige el documento:** se empareja la composición fiscal del XML (IVA, IEPS, retención de
  IVA y de ISR) con los tipos de impuesto existentes. Sin coincidencia exacta el documento no se crea y se
  sugiere el tipo de impuesto que falta; producto y tipo de gasto no cambian el impuesto.
- **Destinos por naturaleza, no por nombre:** ofrece como destino todo módulo cuyo tipo de documento, destinatario y
  recepción de XML coincidan con los de Compra y Gasto de fábrica, incluidos módulos copiados o renombrados.
- **Memoria por proveedor:** sugiere producto y tipo de gasto por proveedor + clave/descripción (mapa
  propio, historial de gastos de Comercial y clave SAT) y los aprende al crear el documento.

### Cambiado
- **Una sola plantilla:** la Consola solo ofrece «Crear documentos desde XML». Las plantillas y ejemplos anteriores (Orden de Compra, Recepción,
  Factura, Requisición, extracción de datos, dashboards, etc.) se retiraron por estar desactualizadas y quedaron archivadas en
  `docs/archivo/plantillas_2.93.0/`. Al actualizar, el instalador las **mueve** de `C:\BrosLMV\scripts\` a
  `scripts\_archivo\plantillas_anteriores_<fecha>\` (no las borra) y refresca la plantilla vigente.
- **Documentación de la plantilla:** clic secundario sobre la plantilla en la Consola → «Ver documentación» (ventana con la documentación
  completa); el código de la plantilla queda corto y legible.

### Corregido
- **`ctx.erp.RefreshGrid()` nunca refrescaba el grid:** llamaba a `XEngine.RefreshGrid` sin parámetros y fallaba en silencio con
  `DISP_E_PARAMNOTOPTIONAL`. Ahora le pasa el grid actual (`janusGrid`) y, como recarga todo y deja la vista al principio, restaura la
  fila que tenías (`Row` + `EnsureVisible` del grid). Todos los scripts que ya lo llaman empiezan a refrescar de verdad. Nuevo estándar:
  todo script que cambie datos visibles en una lista termina refrescando el grid (`CONTRIBUTING.md`, `MANUAL.md`).

### Corregido (respecto a la primera versión del importador)
- El alta de proveedor replica ahora las tablas que escribe Comercial al generar desde XML (entidad tipo 1,
  dirección fiscal, clave de identificación, información principal, rol de proveedor); antes escribía tres y
  con tipo de entidad distinto.
- Las fechas del documento usan la de **emisión** del XML (como Comercial); la agenda de pagos se calcula
  con el plazo real sobre esa fecha; método/forma de pago y uso de CFDI viven en `docDocumentCFD`.
- Se eliminaron los identificadores de impuesto fijos y el «tipo parecido»: sin coincidencia exacta se
  bloquea. Las retenciones ya salen del tipo de impuesto y solo se fuerzan si el total no cuadra con el XML.

## [2.93.0] — 2026-09-27 — Vencimientos de Factura de Compra: fórmula de `engPaymentTermDetail` corregida

> El único cambio en `src\` es el bump de `AssemblyVersion`; el arreglo vive en las plantillas
> de fábrica (`instalador\scripts\`). **Regenerar el instalador** para que llegue a instalaciones
> nuevas; las empresas ya provisionadas tienen su propia copia de la plantilla.

### Corregido
- **Las 6 plantillas de Factura de Compra** (`PLANTILLA_FACTURA_COMPRA_FORMS_CSHARP`,
  `..._FORMS_PYTHON`, `..._FORMS_SQL_PURO_CSHARP`, `..._WEBVIEW2_CSHARP`, `..._WEBVIEW2_PYTHON`,
  `PLANTILLA_EJEMPLO_FACTURA_COMPRA_CSHARP`) calculaban las fechas de la agenda de pago leyendo
  `PaymentUnit` como unidad y `PaymentPeriod` como cantidad. Es al revés: **`PaymentPeriodID` es
  la unidad** (1=día, 2=semana, 3=mes, 4=trimestre, 5=semestre, 6=año, catálogo `engRefCombo`
  `PaymentTermPeriod`) y **`PaymentUnit` es la cantidad**; `PaymentPeriod` casi siempre es 0.
  Efecto real: condiciones como "30/60/90 DIAS" quedaban venciendo **el mismo día** del
  documento (solo "2 SEMANAS" salía bien, por coincidencia). Verificado contra las condiciones
  reales de una empresa en producción; hallazgo tomado de un proyecto satélite que ya usaba la
  fórmula correcta. Documentado en `MANUAL.md` §10.4.

## [2.92.0] — 2026-09-27 — Dos bugs reales corregidos: `ctx.select_file`/`select_folder` desde Python y `AgregarSerie` en documentos de entrada

Motivado por el barrido a fondo de un proyecto satélite (migración de otra herramienta de
scripting a BrosLMV, botón por botón, en producción): dos bugs reales del addon compartido,
no de ese cliente, encontrados al migrar un gestor de adjuntos y una Recepción de Compra.

### Corregido
- **`ctx.select_file()`/`ctx.select_folder()` desde un script Python tronaban el proceso
  completo.** `RenderSelectFile`/`RenderSelectFolder` (en `HostClient.cs`) mostraban el
  diálogo de Windows (`OpenFileDialog`/`SaveFileDialog`/`FolderBrowserDialog`, todos WinForms)
  directo en el hilo que atiende el pipe de Python, que no está garantizado en modo STA —
  igual que ya le pasaba a WebView2 antes de que `RenderUiHtml` se moviera a un hilo STA
  dedicado (ver `archivo/CHANGELOG_ARCHIVO.md`), pero esas dos funciones nunca recibieron el mismo
  arreglo. Ahora corren en su propio hilo STA, igual que `RenderUiHtml`. Confirmado en
  producción con `AdjuntarArch`.
- **`ctx.erp.AgregarSerie(...)` fijaba `Quantity=-1` sin importar el tipo de documento.**
  Esa convención es correcta para documentos de SALIDA (Factura, Remisión, Pedido), pero un
  documento de ENTRADA (Recepción de Compra, Factura de Compra) necesita `Quantity=1` — con
  el valor fijo, las series quedaban registradas como si hubieran salido del almacén en vez
  de haber entrado. Confirmado en producción: Recepción de Compra 14768. Ahora acepta un
  parámetro opcional `quantity` (default `-1`, mismo comportamiento que antes para los
  llamadores existentes); `RecepcionOC` debe pasar `quantity=1` explícito.

## [2.91.0] — 2026-09-27 — Paginación real (Paged.js) para `htmlpdf/formatos/`

> El único cambio en `src\` es el bump de `AssemblyVersion`; lo demás vive en
> `htmlpdf\formatos\` y documentación nueva.

### Agregado
- `htmlpdf/formatos/paged.polyfill.min.js` — Paged.js v0.4.3 (MIT), disponible para cualquier
  plantilla que necesite encabezado/pie repetidos en cada hoja y "Página X de Y" real en el PDF
  (Chromium/WebView2 no resuelve `counter(page)` de `@page` sin esto). Ver
  [`PAGINACION_PDF.md`](PAGINACION_PDF.md) para el patrón completo: `string-set`/`string()`,
  spacer flex, el workaround de un bug real de Paged.js 0.4.3 que no repite `<thead>` entre
  hojas, y el contrato `window.__READY_FOR_PDF__` (ya soportado por `htmlpdf/Program.cs` desde
  antes).
- **Ninguna de las 10 plantillas existentes se modificó todavía** — este cambio solo trae la
  pieza lista para usarse; retrofitear una plantilla concreta queda pendiente (ver "Qué falta"
  en `PAGINACION_PDF.md`).

## [2.90.0] — 2026-09-15 — `ctx.erp.NuevoDocumento`/`AgregarArticulo`: Rate, PaymentTermID, CurrencyID, Title, SourceDocumentID, Comments, SourceDocumentItemID

Motivado por la migración de un script de facturación de pedidos desde otra herramienta de scripting a
BrosLMV: crear una Factura de Cliente desde un Pedido necesitaba conservar el tipo de cambio,
la condición de pago y el título del documento origen, enlazar `SourceDocumentID`, y anotar
`Comments`/`SourceDocumentItemID` en cada partida — nada de esto lo cubría el builder.

### Agregado
- `ctx.erp.NuevoDocumento(...)` acepta ahora `rate`, `paymentTermId`, `currencyId`, `title` y
  `sourceDocumentId` (todos opcionales). Los defaults reproducen EXACTO el comportamiento
  anterior (`Rate=1`, `PaymentTermID=1`, `CurrencyID=3`, sin `Title` ni `SourceDocumentID`) —
  las llamadas existentes con 3 argumentos posicionales (integraciones externas, pruebas de POS) no
  cambian de comportamiento.
- `ctx.erp.AgregarArticulo(...)` acepta ahora `comments` y `sourceDocumentItemId` (opcionales,
  mismo patrón de columna condicional que ya usaban `lote`/`serialNumber`/`deliverDocumentItemId`).
- **`ctx.erp.AgregarSerie(documentId, documentItemId, productId, serialNumber, depotId)`** —
  nuevo. Asigna una serie a una partida ya creada; para partidas con varias series se llama
  una vez por serie. Cierra el último hueco de SQL manual que quedaba en "copiar documento
  con series" (antes cada script portado reinventaba el mismo INSERT a mano).

### Cambiado
- Se eliminó una cadena `insertDoc` muerta dentro de `NuevoDocumento` (se construía pero nunca
  se ejecutaba — solo `batch` corría de verdad). No afecta comportamiento.

## [2.89.0] — 2026-09-10 — `.exe` robusto + Diagnóstico + botón Cotizador manual por módulo

> El único cambio en `src\` es el bump de `AssemblyVersion` (para que el instalador empaquete
> esta versión); lo demás vive en `BrosLMV.HtmlToPdf.exe` y en los scripts `.ctx`.

### Agregado
- **`BrosLMV.HtmlToPdf.exe` — robustez**: watchdog `--timeout <seg>` que mata el proceso si se
  cuelga; **códigos de salida** documentados (`0` ok · `1` argumentos · `2` navegación falló ·
  `3` falta WebView2 Runtime · `4` PrintToPdf falló / PDF vacío · `5` timeout · `6` excepción);
  bitácora en `C:\BrosLMV\logs\htmltopdf_YYYYMMDD.txt`; comprobación del **WebView2 Runtime**
  antes de arrancar; validación del HTML (vacío → error; sin `<body>` → aviso); en `--preview`
  el botón "Guardar PDF" espera a que la página esté lista (`window.__READY_FOR_PDF__`) y hace
  un chequeo de tamaño del PDF resultante.
- **Pestaña "Diagnóstico"** en *Configuración de formato*: comprueba motor HTML→PDF, WebView2,
  las 10 plantillas, las tablas `zzBros*`, la cuenta SMTP, los módulos con formato asignado, el
  enganche del botón Cotizador y que los controles nativos del ribbon estén **sanos**. Botón
  **"Reparar controles Cotizador"** (red de seguridad).

### Cambiado
- **Botón "Cotizador" dentro del documento — ahora se activa por módulo, manualmente.** Se quitó
  la acción masiva "Activar botón Cotizador en documentos" (había una versión que llegó a
  sobrescribir el `ControlExecute` de controles **nativos** del ribbon → error 438 al guardar).
  En su lugar, en la ficha de cada módulo de *Configuración de formato* hay un interruptor
  *"Usar el Cotizador de BrosLMV en este módulo"* que sólo toca el parámetro de módulo
  `engModuleParameter.CreateDocQuotationDLLFunction` (el punto de personalización oficial) y se
  niega a pisar un Cotizador personalizado ajeno.

### Corregido
- `repararCotizador` devuelve al ribbon nativo (`ControlExecute='CreateDocQuotation'`) cualquier
  control "Cotizador" que una versión vieja hubiera dejado apuntando a `BrosLMV.Cotizador`.

## [2.88.0] — 2026-09-10 — método COM `Cotizador()` (hook del botón dentro del documento)

### Corregido
- El botón "Cotizador" que aparece **dentro de un documento** se engancha con el parámetro de
  módulo *"Cotizador personalizado (DLL.Function)"* (`engModuleParameter.ParameterKey =
  'CreateDocQuotationDLLFunction'`) = `BrosLMV.Cotizador`. Ahí Comercial **invoca un método por
  su nombre** en el objeto COM (no `ExecuteFunction("Cotizador")` como el ribbon), así que la
  clase `BrosLMV.clsMain` necesitaba exponer `Cotizador()`. Sin él, al presionar el botón salía
  *"CreateQuoteProducts — Object doesn't support this property or method"*. Se agregó
  `public void Cotizador([Optional] object arg1)` que hace `ExecuteFunction("Cotizador")`.

## [2.87.0] — 2026-09-10 — "Generar documento (PDF)" + "Configuración de formato" + 10 formatos genéricos

> El único cambio en `src\` es el bump de `AssemblyVersion` (para que el instalador empaquete
> esta versión); la lógica vive en scripts `.ctx` + `BrosLMV.HtmlToPdf.exe` (proceso aparte).
> Sistema propio de BrosLMV para generar y enviar documentos en PDF, independiente del de
> Comercial (que no deja configurar Outlook, mete un HTML fijo y usa un editor de formatos
> viejo).

### Agregado
- **`BrosLMV.HtmlToPdf.exe`** (WebView2): modo `--preview` (ventana visible con "Guardar PDF" /
  "Imprimir") además del `--pdf` headless. Se instala en `C:\BrosLMV\htmlpdf\`.
- **`Cotizador.ctx`** (AppKey `BrosLMV.Cotizador`, slot dentro del documento abierto): resuelve
  las **mismas etiquetas** que un formato de Comercial —columnas del TVF
  `dbo.[vwLBSDocDocumentPrint40-DocumentID]`, referencias de `engAddendaFieldRef` con
  `{DocumentID}`/`{DocumentItemID}`, y `[Format(campo,#,##0.00)]`— sobre el `.html` real del
  formato, y lo renderiza con WebView2. Botones **Vista previa · Generar PDF · Enviar por correo**.
- **`ConfiguracionFormato.ctx`** (botón "Configuración de formato" en la pestaña *Soluciones LMV*) —
  **UI moderna en WebView2** (HTML/CSS/JS; C# solo hace el acceso a datos, puente por `postMessage`):
  - Árbol de módulos documentales **con los iconos reales de Comercial** (`engModule.Icon` →
    `C:\Program Files (x86)\Compac\ComercialSP\Icons\`, convertidos a PNG base64), agrupados por área,
    con buscador. Nodo "General (por defecto)".
  - Por módulo: **formato HTML** con *Nuevo… / Duplicar / Editar HTML / Quitar* (crea la fila en
    `engModulePrintFormat` + el archivo `.html`, desde copia / import / plantilla BrosLMV) y opción
    "usar también como predeterminado de Comercial"; **plantilla de correo**; **carpeta destino del
    PDF por módulo** (acepta rutas de red `\\SERVIDOR\…` para servidor-cliente); **patrón del nombre**
    con `[Etiquetas]` (incl. `[Modulo]`), chips para insertar y **vista previa en vivo**;
    "personalizar para este módulo" vs heredar de General.
  - Correo: cuenta **SMTP propia** (Outlook/Gmail/dominio; contraseña de aplicación — OAuth de
    navegador queda para una versión próxima) + editor de plantillas (asunto/cuerpo HTML/CC/BCC).
  - Tablas propias: `zzBrosFormatoConfig` (fila `ModuleID=0` = General; filas por módulo con
    `PdfPersonalizado`), `zzBrosCorreoConfig`, `zzBrosPlantillaCorreo` (contraseña SMTP cifrada con
    `ctx.erp.EncryptString`).
- **10 plantillas HTML genéricas** (`htmlpdf\formatos\*.html` → `C:\BrosLMV\formatos\`): Pedido de
  cliente, Remisión, Factura, Nota de crédito, Orden de compra, Recepción de mercancía, Documento
  de gastos (con *tipo de gasto* por partida), Entrada de almacén, Traspaso, Salida de almacén.
  Diseño gris/azul, encabezado con **QR** (`[QRBros]` → `GenerarDocumentoPDF.ctx` lo resuelve con
  XEngine `GetQRCode`), tabla de partidas con `thead` que se repite por página y renglones que no
  se cortan, totales + cantidad con letra, firmas. El botón "Instalar formatos BrosLMV" de
  *Configuración de formato* las copia, crea las filas `engModulePrintFormat`, las asigna por
  módulo y da de alta las referencias `engAddendaFieldRef` que necesitan
  (`PorcentajeIVALinea`, `PorcentajeDescuentoLinea`, `TipoGastoLinea`).
- `GenerarDocumentoPDF.ctx`: detecta si el formato es UTF-8 (BrosLMV) o windows-1252 (Comercial
  viejo) y lo lee bien; resuelve `[QRBros]` y `[Modulo]`.
- Instalador: `generar_instalador.ps1` empaqueta `htmlpdf\` + `formatos\`; **`RuntimeInstaller.cs`
  (el instalador con interfaz)** y `Instalar.ps1` copian `C:\BrosLMV\htmlpdf\`, `C:\BrosLMV\formatos\`
  y las 10 plantillas a la carpeta Formatos de Comercial de cada equipo; los scripts core
  (`Cotizador.ctx`, `ConfiguracionFormato.ctx`) siempre se refrescan.
- `ConfiguracionFormato.ctx`: botón **"Activar botón Cotizador en documentos"** — engancha el PDF
  de BrosLMV por el parámetro de módulo *"Cotizador personalizado (DLL.Function)"*
  (`engModuleParameter.CreateDocQuotationDLLFunction = 'BrosLMV.Cotizador'`), que es el punto
  oficial de personalización y **no toca el ribbon nativo**. Además repara automáticamente
  cualquier control `engRibbonControl` "Cotizador" que una versión anterior de este botón hubiera
  dejado con `ControlExecute='BrosLMV.Cotizador'` (eso rompía el guardado de documentos con el
  error 438 *"Object doesn't support this property or method"* — ver `dist/FIX_botones_cotizador.sql`).
- Resolvedor: protege los bloques `<script>`/`<style>` de la sustitución de etiquetas (la librería
  QR usaba `[x]` de acceso a arreglos). El QR se genera en la plantilla con `qrcode-generator`
  incrustado (XEngine no expone `GetQRCode` de imagen). `BrosLMV.HtmlToPdf.exe` fuerza
  `ShouldPrintBackgrounds=true` para que el PDF salga con los fondos de color.
- **Instalador**: `generar_instalador.ps1` compila `htmlpdf\` a `instalador\htmlpdf\`;
  `Instalar.ps1` lo copia a `C:\BrosLMV\htmlpdf\` y refresca los dos scripts core;
  `provision_empresa.sql` da de alta el botón "Configuración de formato" en el grupo BrosLMV
  (sección 4c).

## [2.86.0] — 2026-09-09 — `ctx.erp.AbrirDocumento`/`ctx.erp.AgregarRenglonExistente` (Document.clsMain)

> Investigando cómo poner un botón "Generar PDF" dentro de un documento abierto, se descubrió
> `Document.clsMain` — un objeto COM real y gratuito (parte del SDK, no de otra herramienta de scripting) que
> permite reabrir un documento **ya guardado** para leerlo/editarlo/mostrarlo en pantalla, algo
> que `ctx.erp.NuevoDocumento` no puede hacer (solo trabaja con documentos creados dentro de la
> misma ejecución). Confirmado con datos reales: se agregó un renglón a un documento existente
> y el total del encabezado se actualizó correctamente. Detalle completo, incluidos los errores
> reales encontrados en el camino y su corrección, en
> `material interno`.

### Agregado
- `ScriptContext.erp.AbrirDocumento(documentId, moduleId)` — abre la ventana real de un
  documento ya guardado, igual que si el usuario lo hubiera abierto desde la lista. Pensado
  para usarse al final de cualquier botón que genere un documento por script (p. ej.
  Requisición→Orden de Compra): el usuario lo ve de inmediato, sin tener que buscarlo.
- `ScriptContext.erp.AgregarRenglonExistente(documentId, moduleId, productId, cantidad, precio)`
  — agrega un renglón a un documento que ya existe (de una ejecución anterior), algo que
  `NuevoDocumento`/`AgregarArticulo` no permiten. Recalcula totales/impuestos internamente vía
  `RecalcCompleto` (ya probado en toda la investigación de Punto de Venta).

## [2.85.0] — 2026-09-02 — `ctx.HashPassword`/`ctx.VerifyPassword` (base de "Usuarios PV")

> Primer paso de construcción del Punto de Venta (ver `puntodeventa/DISENO.md` §9): sin forma
> de replicar cómo Comercial cifra sus propias contraseñas, los usuarios de la caja tendrán su
> propia credencial (`zzBrosPVUsuario`, ligada a `engUser.UserID` pero con su propio password),
> provisionada desde un botón "Usuarios PV" dentro de Comercial. Este cambio solo agrega el
> mecanismo de hash reutilizable — el botón en sí vive como script (`zzBrosScript`), no en el
> addon.

### Agregado
- `ScriptContext.HashPassword(password, out sal, out hash, out iteraciones)` y
  `ScriptContext.VerifyPassword(password, sal, hash, iteraciones)` — expone a cualquier script
  `.ctx` el mismo algoritmo PBKDF2-HMAC-SHA256 (210,000 iteraciones, comparación en tiempo
  constante) ya usado para la contraseña de la Consola (`ConsolaPasswordHash.cs`), sin duplicar
  el algoritmo ni exponer la clase interna. Los scripts Roslyn compilan como ensamblado aparte
  y no pueden ver tipos `internal` del addon — este wrapper es el punto de acceso correcto.

## [2.84.0] — 2026-09-02 — `ctx.Msg`/`ctx.Confirm` seguros en `BrosLMV.Runner` (headless)

> Encontrado validando la primera Venta creada vía SDK sin Comercial abierto (ver
> `puntodeventa/docs/01_primera_venta_sdk.md`): un script `# job: safe-offline` que llamaba
> `ctx.Msg()` corrió **60 veces más lento** (514s vs 8.6s del mismo script sin ese llamado) —
> `ctx.Msg`/`ctx.Confirm` son `MessageBox.Show(...)` sin ningún resguardo para contexto sin
> escritorio interactivo. Confirmado con el log de diagnóstico: todo el trabajo SQL real del
> script termina en <6s; el resto del tiempo es silencio total hasta que el proceso por fin
> continúa. Riesgo real: cualquier script marcado para correr sin supervisión (incluso desde
> Tarea Programada de Windows) que use `ctx.Msg`/`ctx.Confirm` puede colgarse un tiempo
> impredecible, o indefinidamente, esperando un clic que nadie va a dar.

### Corregido
- `ScriptContext.Headless` (nueva propiedad) — `BrosLMV.Runner` la activa al construir el
  contexto. Con `Headless=true`, `ctx.Msg` escribe al log en vez de abrir un diálogo real, y
  `ctx.Confirm` regresa `false` (nunca asume "sí" en un flujo sin supervisión) y también lo
  deja anotado en el log.
- Dentro de Comercial (Consola/botón), el comportamiento no cambia — `Headless` solo se activa
  en el Runner.

## [2.83.0] — 2026-08-24 — Auto-reparación de la biblioteca de scripts (zzBrosScript)

> Encontrado en una empresa migrada de equipo (`otro proyecto`): `zzBrosScript` venía de
> una versión vieja del esquema, sin las columnas `Categoria`/`HashSHA256`/`AprobadoPor`/
> `AprobadoEl` que versiones más recientes agregan. `BrosListar()` las pedía en el SELECT,
> tronaba con "Invalid column name", y el error se tragaba silenciosamente (`catch { return
> lista vacía }`) -- la Consola mostraba la carpeta "Scripts — <empresa>" vacía, SIN AVISO,
> como si no hubiera ningún script guardado. La reparación (`BrosAsegurarTablas()`, ya
> existía) solo se disparaba desde Guardar/Categorizar/Historial/Importar paquete -- pero
> esas acciones necesitan ver un script primero, y con el árbol vacío nunca se llegaba a
> disparar: candado cerrado sobre sí mismo.

### Corregido
- `CargarArbol()` ahora corre `BrosAsegurarTablas()` una vez por sesión, antes de listar --
  se autorepara sola la primera vez que se abre la Consola en una empresa con el esquema
  viejo, sin que el usuario tenga que hacer nada.
- Nueva opción "Reparar biblioteca de scripts" en el menú "Más opciones", por si hace falta
  forzarla a mano (Consolas viejas sin este fix, o para confirmar sin cerrar y reabrir).

### Agregado
- Al guardar un script nuevo (o "Guardar como"), el diálogo ahora también pide la
  categoría en el mismo paso -- combo editable: elige una de las que ya existen en la
  empresa o escribe una nueva. Antes había que guardar primero y usar "Categorizar…" como
  paso aparte; ahora el script nace ya dentro de su categoría en el árbol.

## [Instalador sin cambio de versión del addon] — 2026-08-13 — Panel de contraseña de Consola compacto

> Sin cambios en el binario del addon (sigue en `AssemblyVersion 2.82.0`). Rediseño de la
> pantalla del instalador tras feedback real: el panel de contraseña ocupaba demasiado
> espacio (párrafo largo + botón aparte) y empujaba fuera de vista la tabla de empresas.

### Corregido
- Panel de contraseña de la Consola: una sola fila compacta (antes: tarjeta con párrafo
  explicativo + botón "Cambiar contraseña" aparte). Detecta sola si la empresa
  seleccionada ya tiene contraseña activa y pide la actual antes de aceptar la nueva --
  ya no hace falta una ventana separada para cambiarla.
- Ventana `MainWindow` con `MinHeight`/`MinWidth` para que nunca quede la tabla de
  empresas sin espacio visible, sin importar el tamaño de pantalla.

## [2.82.0] — 2026-08-13 — Contraseña de la Consola (candado por empresa)

> La Consola ahora puede pedir contraseña antes de abrir -- pensado para empresas donde
> varios usuarios comparten el equipo y algunos "andan de tentones" moviendo scripts sin
> saber qué hacen. Se activa opcionalmente desde el instalador (checkbox al
> instalar/actualizar): si se activa, escribe un hash salteado (PBKDF2-HMAC-SHA256,
> 210,000 iteraciones -- guía OWASP 2023) en una tabla nueva, `zzBrosConsolaPass`, **nunca
> la contraseña en claro ni cifrado reversible** (no hace falta leerla de vuelta, solo
> compararla). Para cambiarla: correr el instalador de nuevo y usar el botón "Cambiar
> contraseña de una empresa ya instalada..." (pide la actual + la nueva + confirmación). Si
> se olvida, no hay forma de recuperarla -- hay que resetearla directo en SQL:
> `UPDATE zzBrosConsolaPass SET Habilitado=0 WHERE Id=1` (o `DELETE FROM zzBrosConsolaPass`)
> en la base de esa empresa.

### Agregado
- Tabla `zzBrosConsolaPass` (una sola fila, `Id=1` forzado por CHECK) en
  `provision_empresa.sql`, creada/migrada automáticamente al instalar o actualizar.
- `src/ConsolaPasswordHash.cs`: hash/verificación PBKDF2 salteado, compartido (enlazado, no
  copiado) entre el addon y el instalador -- un solo lugar donde vive el algoritmo.
- `src/ConsolaPasswordPromptForm.cs`: diálogo modal que bloquea la apertura de la Consola
  hasta escribir la contraseña correcta, si la empresa activa tiene el candado prendido.
- Instalador (`instaladores/Empresas`): casilla "Proteger la Consola con contraseña" al
  instalar/actualizar (aplica a las empresas seleccionadas en esa corrida), y ventana nueva
  "Cambiar contraseña de la Consola" (exige la contraseña actual antes de aceptar la nueva).

## [2.81.0] — 2026-08-08 — Nueva plantilla: Vincular XML CFDI al documento (Gastos y compras)

> Portado de un script real de otra herramienta de scripting ("XML recibidos por RFC") a BrosLMV nativo.
> El original dependía de una vista propia (`zzXMLRecibidos`) que había que crear a mano
> en cada base nueva. Se investigó su definición real y resultó estar armada enteramente
> sobre tablas nativas de Comercial (`docDocumentCFDiSAT`, `orgBusinessEntity`,
> `orgBusinessEntityMainInfo`) -- esta plantilla mete esa misma lógica inline, sin
> depender de ninguna vista externa: se puede copiar directo a cualquier empresa nueva.

### Agregado
- **`PLANTILLA_VINCULAR_XML_GASTOS_PYTHON.py`** — busca XML CFDI ya cargados en Comercial
  sin vincular a ningún documento (`docDocumentCFDiSAT.DocumentID=0`), filtrados por el
  RFC del proveedor del documento activo, y permite vincular uno o varios al documento en
  curso (actualiza `docDocumentCFD`/`docDocumentCFDiSAT`, con soporte de XML principal +
  secundarios). Pensado para el módulo de Gastos, pero no asume ningún módulo fijo — usa
  `ctx.get_selected_ids()` para trabajar sobre cualquier documento activo.
  Doble clic en un renglón abre un detalle completo del XML en ventana modal (fecha,
  importes, forma/método de pago, UUID, etc.) — funcionalidad nueva que el original no
  tenía. Sin dependencias de empresa (nombre de empresa, ruta de logo) hardcodeadas — el
  logo es opcional y se omite si no existe; el filtro de "empresa propia" usa el
  `OwnedBusinessEntityID` real del documento activo. La tabla auxiliar de auditoría
  (`ZZUuidAsociados`) se autocrea si no existe, mismo patrón que
  `PLANTILLA_AUTORIZACION_POR_MONTO_SQL_PURO.sql` con `BrosAutorizaciones`.

## [Instalador sin cambio de versión del addon] — 2026-08-08 — `BrosLMV.Runner.exe` ahora viaja dentro del instalador

> Sin cambios en el binario del addon (sigue en `AssemblyVersion 2.80.0`). Cambia el
> **empaquetado**: `build\generar_instalador.ps1` y `build\generar_exes.ps1`.

### Cambiado
- **`BrosLMV.Runner.exe` (el puente headless hacia XEngine, T3.3) ahora se compila y se
  incluye dentro de `payload.zip`, junto con `host\`/`workers\`.** Antes era un paso 100%
  manual fuera del instalador (compilar `runner\BrosLMV.Runner.csproj` y copiar el resultado a
  mano a `C:\BrosLMV\runner\` en cada servidor) — cualquier consumidor externo (como
  un CRM externo) tenía que hacerlo aparte, sin que el instalador lo supiera ni lo verificara.
  Ahora `RuntimeInstaller.cs` lo extrae y coloca en `C:\BrosLMV\runner\` como una carpeta más
  del runtime, igual que `host`/`workers`/`runtimes`. `generar_exes.ps1` aborta si
  `runner\BrosLMV.Runner.exe` no quedó en el payload, para no distribuir un instalador
  incompleto por accidente.
- Trae de una vez el fix de `BrosLMV.Runner` v0.3.0 (auto-sanado del ProgID de XEngine de 32
  bits, ver entrada de abajo) — cualquier instalación nueva hecha con este instalador ya lo
  incluye sin pasos aparte.

## [2.81.0] — 2026-08-07 (solo documentación) — 3 gotchas y 1 validación positiva, desde un consumidor externo real (un CRM externo)

> **Sin cambios en el binario del addon**: sigue en `AssemblyVersion 2.80.0` (no requiere
> recompilar ni re-registrar). Los hallazgos vienen de **un CRM externo** (proyecto
> separado), que consume `BrosLMV.Runner.exe` (mismo
> binario de este repo) como puente headless hacia XEngine para encolar y crear documentos
> reales (Entradas/Salidas, Órdenes de Compra, Recepciones de Compra) desde hace varios días
> en producción real, no solo prueba. En el camino se encontraron 3 riesgos/límites y se
> confirmó 1 decisión de producto pendiente — los 4 le pertenecen a BrosLMV/XEngine en
> general, no solo al CRM externo, y quedan documentados aquí. El fix de código del hallazgo de
> despliegue (ProgID de 32 bits) va en la entrada de arriba (`BrosLMV.Runner` v0.3.0).

### Documentado (gotcha — ver `MANUAL.md` §12)
- **Un trigger `AFTER INSERT` sobre `docDocument` (o cualquier tabla que XEngine use para
  crear documentos) corrompe la recuperación del ID recién insertado.** Confirmado por
  el CRM externo con una prueba controlada y reproducible: agregar un trigger que hace su propio
  `INSERT` en otra tabla con columna `IDENTITY` propia hace que `SCOPE_IDENTITY()` (patrón
  `INSERT ...; SELECT SCOPE_IDENTITY()` en un solo batch) devuelva un ID que **no coincide**
  con el real (desviado por 3 en la prueba); sin el trigger, 2/2 corridas correctas. No se
  investigó la causa raíz exacta a nivel de driver (podría ser el driver ODBC/PDO_SQLSRV con
  múltiples result sets cuando el trigger inserta en otra tabla con `IDENTITY` propia), pero
  el riesgo es real y grave: si `ctx.erp.NuevoDocumento()` (o cualquier código de
  BrosLMV/XEngine) obtiene internamente el `DocumentID` por este mismo mecanismo, un trigger
  puesto por CUALQUIER cosa (un cliente, un script de un usuario, una futura feature de
  BrosLMV) podría asociar partidas al documento equivocado, silenciosamente, sin ningún error.
  el CRM externo descartó ese diseño por esto mismo. **Advertencia dura agregada a `MANUAL.md`
  §12** (nueva sección ⚠️): nunca agregar un trigger `AFTER INSERT` sobre `docDocument` ni
  ninguna tabla que XEngine use para crear documentos.
- **Un producto con historial de kardex corrupto puede colgar `ctx.erp.AgregarArticulo`/`Save`
  indefinidamente, sin error ni timeout.** Ya conocido y documentado del lado del CRM externo
  (documentación del CRM externo) para un caso
  puntual (kardex mezclado por INSERTs SQL crudo previos a la integración; descartado que
  fuera retención de impuestos/`TaxTypeID` — se probó con y sin retención, mismo resultado;
  con un producto sin ese historial corrupto, funciona perfecto), pero es un riesgo sistémico
  de cualquier script que use `ctx.erp` de escritura: **no hay ningún timeout/watchdog** si el
  motor se cuelga por datos corruptos de un cliente real — hubo que matar el proceso a mano.
  Registrado en `MANUAL.md` §12 como límite conocido; **mejora futura** (no en esta sesión):
  evaluar un timeout duro en `BrosLMV.Runner`/`ctx.erp` de escritura para no depender de un
  operador matando el proceso a mano.

### Confirmado (decisión de producto — ver `ESTADO.md`)
- **`ctx.erp` de escritura headless (vía `BrosLMV.Runner`) es seguro de usar incluso con
  `ComercialSP.exe` abierto y en uso activo por personal real al mismo tiempo.** Varias
  entradas de `ESTADO.md` marcaban esto como "decisión de producto pendiente". el CRM externo
  aporta la primera evidencia real en producción (no sandbox): el Runner corrió manualmente
  mientras dos instancias de `ComercialSP`/`ComercialSP.bin`/`ComercialSP.mgr` estaban activas,
  sin conflicto, creando Entradas/Salidas de almacén, Órdenes de Compra (con
  impuestos/retenciones/kardex de compromiso) y Recepciones de Compra (con
  `DeliverDocumentItemID` cerrando el compromiso de la OC) reales, validados campo por campo
  contra documentos nativos. Anotado en `ESTADO.md` como el primer caso real de este tipo.

## `BrosLMV.Runner` v0.3.0 — auto-sanado de ProgID `XengineLib.clsMain` de 32 bits (2026-08-07), sin versión de addon

> Bug de despliegue real, encontrado y confirmado (por registro de Windows, no supuesto) en
> un consumidor externo de `BrosLMV.Runner.exe`: **un CRM externo** (proyecto
> separado), que usa el Runner como puente headless hacia XEngine desde
> hace varios días en producción real. Ahí el Runner fallaba **SIEMPRE** con `ERROR al crear
> XEngine standalone: No se encontró "XengineLib.clsMain" registrado en este equipo`, aun con
> Comercial Pro instalado y funcionando con normalidad.

### Corregido
- **Causa raíz confirmada en ese servidor:** el CLSID de `XengineLib.clsMain`
  (`{D5255125-CD90-48A8-BC48-762BE8531B5D}`) sí estaba bien registrado en la vista de 32 bits
  (`HKLM\SOFTWARE\WOW6432Node\Classes\CLSID\{D5255125-...}\InprocServer32` →
  `XEngineLib.dll`), pero el **mapeo ProgID→CLSID** (`XengineLib.clsMain`) solo existía en la
  vista de **64 bits** (`HKLM\SOFTWARE\Classes\XengineLib.clsMain`) — la vista de 32 bits
  (`HKLM\SOFTWARE\WOW6432Node\Classes\XengineLib.clsMain`) no existía. `BrosLMV.Runner` es un
  proceso de 32 bits (`PlatformTarget=x86`, correcto — `XEngineLib.dll` solo tiene COM de 32
  bits) y activa XEngine standalone por ProgID (`Type.GetTypeFromProgID("XengineLib.clsMain")`
  en `CrearXEngineStandalone`, `runner\Program.cs`) — sin el mapeo en `WOW6432Node`, la
  activación falla aunque la clase real esté perfectamente registrada. Depende de cómo el
  **instalador de Comercial Pro** registró `XEngineLib.dll` en ese equipo (no de nada que
  controle BrosLMV), así que puede repetirse en cualquier instalación del Runner en cualquier
  servidor/cliente.
- **`AsegurarProgIdXEngine32Bits()`** (nuevo, `runner\Program.cs`), llamado desde
  `CrearXEngineStandalone` antes de `Type.GetTypeFromProgID`: si el ProgID de 32 bits no
  existe pero sí existe el de 64 bits, copia el mapeo (`(default)` + subclave `CLSID`) a
  `WOW6432Node\Classes\XengineLib.clsMain` — mismo patrón que `instalador\Instalar.ps1` (paso
  7) ya usa para el ProgID propio (`BrosLMV.clsMain`). Es *best-effort*: envuelto en
  `try/catch` porque escribir en `HKLM` requiere permisos de administrador (el Runner
  normalmente corre elevado o como SYSTEM vía Tarea Programada, pero si no los tiene, no
  bloquea nada — simplemente deja pasar y el error normal de `GetTypeFromProgID` sale más
  abajo, ahora con un mensaje ampliado que apunta a `MANUAL.md` §12). Si el ProgID no existe en
  ninguna de las dos vistas, no toca nada (no es este bug conocido).
- Mensaje de error de `CrearXEngineStandalone` ampliado con la pista de `MANUAL.md` §12 cuando
  `GetTypeFromProgID` regresa `null`.

### Validado
- Los 33 casos de `build\probar_humo.ps1` (contra el sandbox real, `localhost\compac` /
  `ComercialSP`) siguen en verde después del cambio — incluyendo los que usan `ctx.erp`
  (creación real de documentos vía XEngine standalone), confirmando que el auto-sanado no
  rompe el camino existente.
- **Nota de honestidad, no se ocultó:** en el sandbox de este repo (Windows Server 2025,
  máquina de desarrollo) el ProgID de 32 bits de `XengineLib.clsMain` **tampoco existe** (se
  confirmó leyendo el registro directamente) y sin embargo `CrearXEngineStandalone` funciona
  de todas formas — es decir, esta máquina NO reproduce la falla que sí ocurrió en el servidor
  del CRM externo, probablemente por una diferencia de comportamiento del redirector de
  registro WOW64 entre versiones/configuraciones de Windows que no se investigó a fondo (fuera
  de alcance de esta sesión). El fix se deja de todas formas porque es puramente defensivo
  (no-op cuando no hace falta, confirmado por los 33/33 casos de humo en verde) y ataja
  exactamente la causa raíz confirmada por registro en el servidor real donde SÍ se reprodujo.
- **Pendiente real:** no se pudo probar este fix específico contra el servidor del CRM externo
  (ya se corrigió ahí a mano, por SSH, antes de que existiera este fix) ni contra ningún otro
  servidor con la falla real presente — la próxima vez que se despliegue el Runner en un
  equipo nuevo es la oportunidad de confirmarlo end-to-end.

