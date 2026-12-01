# BrosLMV.Descargas — Documentación del proyecto

> Estado a 2026-08-12: **backend y UI funcionando de punta a punta contra el SAT real** (autenticación, solicitud, verificación y descarga de CFDI probadas en producción con la FIEL de Empresa de pruebas, RFC EDP010101AAA). Este documento existe para poder retomar el proyecto en una conversación nueva sin perder contexto.

## Historial de versiones del instalador

### 3.5.0 — 2026-12-01 — Ningún XML perdido, servicio que no falla en silencio e interfaz nueva

**Metadata: confirmada.** La descarga de Metadata (el reporte del SAT de qué CFDI existen) **funciona y está probada con clientes reales** en producción (confirmado por el dueño, 2026-11-30): se descargan los reportes, llenan `CfdiMetadata` y alimentan la verificación «el SAT reporta N vigentes y los N están descargados». La investigación de 2026-10-02 (más abajo) queda como historia; ya no es una hipótesis.

Ningún XML perdido (regla número uno):
- **Desfase de segundos** (`Cola/DesfaseSolicitud.cs`, una sola función): el SAT rechaza una solicitud con exactamente los mismos parámetros (5002, «Se han agotado las solicitudes de por vida»), pero acepta como nueva una que cambie un segundo. Ante esos rechazos, y cada vez que se vuelve a pedir un rango (barrido, retroactivo, faltantes, paquete perdido, «Nueva descarga» manual, `--solicitar`), se manda una variante **ensanchada** (inicio −1 s, fin +1 s, inicio −2 s…): nunca se achica el rango ni se repite una variante. Sustituye al ensanche por días.
- **Un XML que no se pudo guardar ya no se pierde**: el ZIP del SAT se guarda primero en `<carpeta>\_paquetes`; si algún XML falla, el paquete queda pendiente y se reprocesa desde ese ZIP sin volver a pedírselo al SAT; tras 6 reintentos el rango deja de contar como cubierto y se vuelve a pedir. Barrido horario de XML que están en disco y no en la base. Un fallo con Comercial nunca impide guardar el CFDI.
- **Días cubiertos solo si se pidieron completos** (`Huecos.DiasCompletos`): una variante que empieza 23:59:59 del día anterior no da por descargado ese día. El retroactivo pedía el último día hasta las 00:00 y lo contaba como cubierto; ahora llega a 23:59:59.
- **Freno**: 8 rechazos seguidos del SAT por empresa/dirección/tipo pausan las solicitudes 3 h (un aviso, una vez).
- **Candado común** (`sp_getapplock`) para servicio, CLI e interfaz: ya no descargan el mismo paquete a la vez.
- **ADD**: los XML que CONTPAQi rechaza se recuerdan (`AddCargaRechazada`) y no se reintentan cada pasada; si no hay XML nuevos no se recorre nada.

Servicio que no falla en silencio:
- **Contraseña cifrada**: `servicio.json` y `config.json` guardaban la cadena de conexión (con la contraseña de SQL) en texto plano. Ahora van cifradas (DPAPI de máquina) y `servicio.json` solo lo leen SYSTEM y Administradores; el formato viejo se migra solo al leerlo. Después de actualizar conviene **cambiar la contraseña de SQL** que estuvo expuesta.
- **Instalador honesto**: solo dice «Listo» si el servicio quedó corriendo. **Recuperación sin límite** (antes 3 reinicios en 24 h y se quedaba detenido) e inicio automático retrasado; se aplica también al actualizar.
- **Vigilante**: tarea programada cada 15 min (`--vigilar`) que levanta el servicio si se detuvo y lo anota. Nada sale del equipo.
- **Bitácora con niveles** `[INFO]`/`[AVISO]`/`[ERROR]`; los hallazgos de Salud se anotan solo cuando aparecen, cambian o se resuelven (antes, cada hora como «ERROR»); rotación a 20 MB y borrado a 12 meses.
- **Versión visible** (3.5.0) en la aplicación, la bitácora y los archivos (antes decían 0.0.0.0). Única fuente: `descargas/VersionDescargas.props`.
- **«Copiar diagnóstico»** completo (versión, servicio, latido, avisos, errores recientes), sin contraseñas y con RFC enmascarados. Tiempos límite explícitos en las llamadas al SAT.

Interfaz nueva (de 15 pantallas a 5 + Ajustes): **Inicio** con la franja «¿falta algún XML?» contra el reporte del SAT, **Comprobantes**, **Descargas del SAT** (año mes por mes), **Cargar a CONTPAQi** (Comercial, Contabilidad y Premium en un solo lugar), **Reportes** (selector) y **Ajustes** (empresas, descarga automática, salud, actividad, avanzado). Alta de empresa como asistente de 3 pasos. Sin emojis, sin jerga técnica a la vista, colores solo desde `Tokens.xaml`.

Pruebas: 131 (antes 81). Para volver atrás: etiqueta `respaldo/descargas-antes-confiable`.

### 3.4.0 — 2026-10-18 — Contabilizador, fase 3.1: «Terceros y cuentas»

- **Agregado**: sección **CONTABILIZADOR → Terceros y cuentas** (solo para empresas con Contabilidad). La cuenta de cada cliente y proveedor **por rol y por moneda**: provisión, gasto, provisión/gasto complementarias, anticipo, cliente, ingreso. Un proveedor puede tener cuenta en pesos, en dólares y en euros, y otra de anticipos; ya no depende del campo único de Contabilidad.
- **Sincronizar con Contabilidad** (solo lectura): copia el catálogo de cuentas (moneda, afectable, baja, uso de segmento), los clientes y proveedores y las cuentas que ya tienen (la moneda de cada cuenta decide su fila), y agrega los terceros de **tus CFDI que Contabilidad no conoce** (filtro «Solo en tus CFDI»). Los terceros de Contabilidad sin RFC se emparejan por nombre con tus CFDI; los RFC genéricos (extranjero, público en general) se distinguen por nombre.
- **Editar**: doble clic en un tercero abre sus cuentas; la cuenta debe existir, ser afectable y de la misma moneda (si es de otra moneda se guarda con aviso). **Lo que escribes es «Manual» y nunca se pisa al sincronizar.**
- **Excel en masa**: *Exportar a Excel* genera un libro (sin macros) con la hoja «Asignaciones» (una fila por cuenta, listas desplegables de rol y moneda, nombre de la cuenta por fórmula, columna Acción = BORRAR), «Catálogo», «Listas» y «Cómo usar». *Importar de Excel* lee el libro, **valida todo antes** (errores, avisos) y solo aplica lo que confirmes.
- **Esquema** (se crea solo): `ContaCuentaCache`, `ContaTercero`, `ContaTerceroCuenta`. Consola: `--sincronizar-conta --rfc X --conn …`. 81 pruebas (5 nuevas).
- Probado con la empresa de prueba: 949 cuentas, 1,314 terceros (23 solo en CFDI) y 179 cuentas asignadas leídas.
- **Pendiente de la fase 3.1**: crear cuentas y terceros en Contabilidad desde aquí (SDK) y aprender cuentas de pólizas históricas; la importación de los asientos nativos va con las reglas (fase 3.2).

### 3.3.0 — 2026-10-18 — Base del Contabilizador: servicio del SDK de Contabilidad

- **Agregado** (`Cola\ContabilidadSdk.cs`): servicio que usa el SDK COM de Contabilidad desde Descargas (64 bits, sin puente): `ListarEmpresas`, `Abrir(alias, usuario, clave)`, `CrearPoliza` (todo o nada; relee Id, ejercicio, periodo, folio y GUID de póliza y movimientos), `AsociarCfdi` (a póliza o a movimiento) y `BorrarPoliza` (póliza + movimientos + asociaciones, base del «deshacer»). Todo en un hilo STA propio.
- **Consola**: `--sdk-probar` lista las empresas que ve el SDK; con `--sdk-empresa ctXXX --sdk-cuenta1 … --sdk-cuenta2 … [--sdk-segmento …] [--sdk-uuid …]` crea una póliza de Diario **sin afectar** de prueba, la relee, asocia el CFDI y **la borra**. Solo para empresas de prueba.
- **Probado en vivo** (laboratorio y empresa de prueba): crear, folio automático, asociar CFDI, borrar, repetido y entre empresas; los conteos de pólizas y asociaciones volvieron a su valor original.
- No cambia nada que el usuario vea todavía; es la primera pieza del Contabilizador (plan: `docs\desarrollo\PLAN_CONTABILIZADOR.md`, fase 3.0).

### 3.2.0 — 2026-10-18 — Validación: el total del documento contra el del CFDI

- **Agregado**: el Mapa compara el total de cada documento de **Comercial Pro / Premium** contra el total de su CFDI. Si no cuadran (más de 0.01) aparece la pestaña **«Total distinto (N)»** con esos CFDI, y en el detalle del CFDI la tabla de documentos muestra **Total CFDI** y **Diferencia** en rojo con el aviso: suele ser una retención, un descuento o un impuesto que falta en el documento (caso real: compra de 3,480.00 para un CFDI de 3,382.50 porque no se capturó la retención).
- **Qué se compara**: CFDI de Descargas de tipo ingreso/egreso en pesos; los pagos (total 0) y los CFDI en otra moneda no se comparan (el total del documento no es comparable sin tipo de cambio). Los documentos cancelados no cuentan; si un CFDI tiene varios documentos del mismo sistema se comparan sumados.
- Sin cambios de esquema. 76 pruebas.

### 3.1.0 — 2026-10-18 — Cargar los XML al ADD de Comercial Premium

- **Agregado**: Descargas carga los CFDI (recibidos y emitidos) al **ADD de Comercial Premium**, igual que ya hacía con Contabilidad. El ADD de Premium tiene el mismo esquema y se carga por el mismo servicio de CONTPAQi (SACI) con el `CGUIDDSL` y `CGUIDEMPRESA` de `admParametros`; se probó con la empresa de prueba y el usuario `SUPERVISOR` sin contraseña.
- **Configuración** (Empresas y e.firma → Editar → Premium): usuario, contraseña (cifrada con DPAPI, atada al equipo), «Probar acceso» y «Cargar automáticamente lo nuevo después de cada descarga» (apagado por defecto).
- **Dónde se usa**: botón **«Cargar a Premium»** en el Mapa de CFDI (lo que falta en el mes que ves o en todos), la carga automática del servicio y de «Revisar pendientes», y la consola `--cargar-premium --rfc X --conn ... [--max N]`.
- **Idempotente**: se confirma leyendo el `Comprobante` del ADD, no lo que diga el servicio, y lo que ya está no se repite.
- **Mapa**: un XML cargado al ADD de Premium que Premium todavía no registra en `admFoliosDigitales` aparece como «En el ADD (sin documento)». Premium lo registra al asociarlo a un documento (estado «Con documento»).
- **Esquema** (se crea solo): `EmpresaPremium` gana `Usuario`, `ClaveCifrada`, `CargaAutomatica`. 75 pruebas.

### 3.0.1 — 2026-10-18 — Premium también registra recibidos

- **Corrección**: Comercial Premium **sí guarda los CFDI recibidos** (los carga a su ADD, que tiene el mismo esquema que el de Contabilidad). Se comprobó con una compra real: `admFoliosDigitales` los registra con `CESTADO` 11 (cargado al ADD, sin documento) o 13 (asociado a una compra, con `CIDDOCTO` y `CIDDOCTODSL` = GuidDocument del ADD).
- El Mapa y el detalle del CFDI ya muestran Premium también para **recibidos** («En el ADD (sin documento)» / «Con documento»); desaparece el «n/a». La tarjeta cuenta emitidos y recibidos.
- **Pendiente**: cargar los recibidos de Descargas al ADD de Premium (mismo mecanismo SACI con el `CGUIDDSL` de `admParametros`; falta el usuario de Premium).

### 3.0.0 — 2026-10-18 — Conector de solo lectura con Comercial Premium

- **Agregado: Comercial Premium** como tercer sistema por empresa (Empresas y e.firma → Editar → «CONTPAQi Comercial Premium»). Se elige la base `adXXX` de Premium (se propone la del mismo RFC; «Actualizar lista» relee el servidor).
- **Qué lee (solo lectura)**: `admFoliosDigitales` ⋈ `admDocumentos` ⋈ `admDocumentosModelo`. Por cada CFDI **emitido** que Descargas conoce dice si Premium lo timbró (**Timbrado / Cancelado / Pendiente**) y con qué documento (tipo, serie y folio, fecha, total). No escribe nada en Premium.
- **Límite de Premium**: no guarda los CFDI **recibidos** (las compras no llevan UUID) y su ADD es propio por empresa; por eso en recibidos la columna dice «n/a». Detalle en `Entrenamiento\comercial_premium\ANALISIS_CFDI_PREMIUM.md`.
- **Mapa de CFDI**: tarjeta y columna «Premium» (solo si la empresa lo usa), y en el detalle del CFDI aparecen sus documentos de Premium junto a los de Comercial Pro (sin «Ver documento» para Premium).
- **Esquema** (se crea solo): `EmpresaPremium` y columna `Sistema` en `CfdiDocumentoComercial`. 75 pruebas automáticas.
- **Pendiente**: crear documentos en Premium y comparar contra su ADD (hace falta ver un cliente real con ambos sistemas).

### 2.9.0 — 2026-10-18 — Perfil por empresa: Descargas sirve con o sin CONTPAQi

- **Agregado: «Sistemas de CONTPAQi que usa esta empresa»** (Empresas y e.firma → Editar, y al agregar una empresa): *Comercial Pro*, *Contabilidad (ADD y pólizas)* y *Comercial Premium* (próximamente, aún sin integración). Descargas funciona **sola** —baja, ordena y analiza los XML, y genera expedientes en Excel—; cada sistema que marques activa su integración y sus pantallas, y **lo que no marques no aparece**.
- **Qué cambia según el perfil**: el menú oculta *Vínculos con Comercial* y *Cancelaciones* si no hay Comercial Pro; en *Descargas del SAT* solo salen «Sincronizar con Comercial» / «Cargar a Contabilidad» y «Configurar Contabilidad» para los sistemas usados; en *CFDI* «Crear documentos» solo con Comercial Pro; el *Panel* muestra el estado del sistema que sí se usa (o «Solo descarga»); en *Empresas* las columnas dicen «No aplica»; y el *Mapa de CFDI* solo muestra (y solo lee) los sistemas de la empresa: sin ninguno compara el SAT contra tus XML.
- **Empresas existentes**: no pierden nada. Si nunca tuvieron perfil se **deduce** de lo que ya tenían configurado (conexión o carpetas de Comercial → Comercial Pro; configuración de Contabilidad → Contabilidad) y se guarda al editar.
- **Desmarcar un sistema** quita su configuración de Descargas (con confirmación) y **borra lo que el Mapa había leído de él**; no toca nada dentro de Comercial ni de Contabilidad (lo ya importado o cargado se queda ahí). El servicio automático, la sincronización y la carga al ADD ya solo actúan sobre lo configurado, así que un sistema desmarcado deja de recibir XML.
- **Esquema** (se crea solo): `EmpresaPerfil`. 74 pruebas automáticas (2 nuevas: deducción, prioridad del perfil guardado y borrado de lecturas).
- **Comercial Premium**: pendiente de investigación; hace falta una base o instalación de muestra para ver dónde guarda el UUID y el XML (posiblemente comparte el ADD con Contabilidad, por lo que la carga al ADD ya le serviría).

### 2.8.0 — 2026-10-18 — Expediente de CFDI en Excel (devoluciones y aclaraciones)

- **Agregado: «Expediente»** (botones en *Mapa de CFDI* y en *Reportes ejecutivos*). Pide periodo, qué CFDI (ambos / recibidos / emitidos), si incluye nómina y cancelados, y genera un `.xlsx` **que no depende de ningún sistema CONTPAQi**. Hojas: **Resumen** (totales por tipo, impuestos, PPD, IVA por flujo de efectivo, observaciones) · **CFDI** (todos los campos: emisor y receptor, uso, método y forma de pago, moneda y tipo de cambio, IVA 16 % / 8 %, base 0 % y exenta, IEPS, IVA y ISR retenidos, impuestos locales, estatus SAT y fecha de cancelación, código 69-B, complementos, archivo) · **Conceptos** (clave SAT, unidad, objeto de impuesto, IVA por concepto) · **Impuestos** (por tasa, retenciones y locales) · **Pagos (REP)** (un renglón por documento relacionado: parcialidad, saldos, cuentas ordenante/beneficiaria, IVA del pago) · **PPD vs REP** (pagado, saldo y estado de cada CFDI a plazo: *Pagado / Pago parcial / Sin complemento de pago / Cancelado*) · **Flujo de efectivo (IVA)** · **Complementos** (nómina, comercio exterior, carta porte, divisas, impuestos locales, estado de cuenta de combustible…) · **Observaciones**.
- **IVA por flujo de efectivo** (base de una devolución de IVA): IVA de los CFDI pagados en una exhibición (PUE) en la fecha del CFDI + IVA de cada pago (REP) en la fecha del pago − notas de crédito; recibidos = IVA acreditable, emitidos = IVA trasladado cobrado. Si el complemento de pago no desglosa impuestos (1.0), el IVA se **estima** proporcional al pago y se marca. Solo cuenta lo que está en el periodo elegido (amplía el periodo para incluir pagos de facturas anteriores).
- **Observaciones**: PPD sin REP (más de 30 días), PUE con forma de pago 99, PPD con forma distinta de 99, pagos en efectivo > $2,000, proveedores en lista 69-B (código distinto de 200/201), CFDI cancelados, pagos aplicados a un CFDI cancelado, pagos de facturas fuera del periodo o en moneda extranjera, y serie/folio repetidos.
- Lee los XML directamente (CFDI 3.3 y 4.0; pagos 1.0 y 2.0; por nombre local, sin depender de espacios de nombres) en paralelo: ≈ 3 segundos por cada 1,300 XML. Un XML faltante o ilegible no detiene nada: queda como observación.
- **Línea de comandos**: `--expediente-resumen --rfc X --desde yyyy-MM-dd --hasta yyyy-MM-dd --conn …` imprime el resumen sin generar el Excel.
- Probado con la empresa de prueba (2026: 4,375 CFDI, 1,689 pagos aplicados) y 4 pruebas automáticas con XML sintéticos (IVA por tasa, impuestos locales, REP 2.0 y 1.0, estado PPD, flujo de efectivo). 72 pruebas.

### 2.7.1 — 2026-10-18 — Mapa de CFDI: también lo que solo está en el ADD

- **Cambiado**: el universo del mapa ya no es solo lo que Descargas bajó: incluye los CFDI de la empresa que **están en el ADD y no en tus XML**. Columna **«Solo en el ADD»** y pestaña del mismo nombre: dicen **qué meses faltan por descargar del SAT**. «Con póliza» y «Sin póliza» ahora cubren todo el ADD, no solo lo descargado. Tabla nueva `CfdiExterno` (se llena al verificar el ADD). Un CFDI externo no cuenta como faltante en Comercial; al descargarlo deja de ser externo.
- Hallazgo con un respaldo realista de Contabilidad (65,000 comprobantes de 2022 a 2026, 27,757 pólizas): Descargas solo tenía desde noviembre de 2025 (≈ 18,000 CFDI del ADD sin nómina sin descargar). Verificar los cuatro sistemas tarda ≈ 6 segundos.

### 2.7.0 — 2026-10-18 — Mapa de CFDI: dónde está cada CFDI

- **Agregado: página «Mapa de CFDI»** (menú Trabajo). Para la empresa activa muestra, por mes y dirección (recibidos/emitidos), cuántos CFDI hay en **el SAT** (Metadata), **tus XML** (en disco), **Comercial Pro**, el **ADD de Contabilidad** y **pólizas**, y cuántos **faltan** en cada sistema (solo vigentes). Tarjetas con los totales, filtro «Incluir nómina» (por defecto sigue la opción de la empresa), pestañas *Faltan en el ADD / Faltan en Comercial / Sin póliza / Todos* y lista de CFDI de lo seleccionado (doble clic = detalle).
- **La verdad se lee, no se supone**: **«Verificar ahora»** consulta cada sistema en solo lectura (XML en disco; `docDocumentCFDiSAT` + `docDocument` de Comercial; `Comprobante` del ADD; `AsocCFDIs` + `Polizas` + `MovimientosPoliza` de Contabilidad) y guarda el resultado (`CfdiEstadoSistema`, `VerificacionSistema`, `CfdiPoliza`, `CfdiDocumentoComercial`). Cada sistema es independiente: si uno falla o no está configurado, los demás siguen y el motivo se muestra. Las banderas «sincronizado» de antes solo dicen que BrosLMV lo mandó alguna vez.
- **Acciones sobre lo que falta**: **Cargar al ADD** (con estimación de tiempo: ~50 XML/min) e **Importar a Comercial** actúan solo sobre lo que falta en lo que estás viendo (el mes seleccionado o todos) y después **vuelven a leer** ese sistema. **Exportar a Excel**: hoja *Por mes* y hoja *CFDI* (con el estado en cada sistema).
- **Detalle de un CFDI → «En los sistemas»**: estado en cada sistema, **documentos de Comercial** generados con **«Ver documento»** (vista previa de solo lectura leída de SQL, funciona con Comercial cerrado y **no bloquea**: se pueden abrir varios) y el **historial de pólizas** de Contabilidad (póliza, fecha, rol —provisión / cobro / pago / cancelación—, concepto, cargos y abonos). Un CFDI puede estar en varias pólizas.
- **Línea de comandos**: `--verificar-sistemas --rfc X --conn …` (imprime el resumen) y `--cfdi <UUID>` (abre Descargas directo en el detalle de ese CFDI).
- **Esquema** (se crea solo): `CfdiEstadoSistema`, `VerificacionSistema`, `CfdiPoliza`, `CfdiDocumentoComercial`.
- Probado en la empresa de prueba: los totales coinciden con las consultas directas (SAT 12,970 · XML 15,737 · Comercial 15,737 con 1 documento · ADD), y cargar los 15 emitidos de octubre al ADD bajó «faltan» de 15 a 0 releyendo el ADD. 67 pruebas automáticas.

### 2.6.1 — 2026-10-18 — Contabilidad: configuración a la vista

- **Cambiado**: la conexión con Contabilidad ya no está escondida detrás de un clic derecho. Se configura en **Empresas y e.firma → Editar**, en la tarjeta nueva **«Integración con CONTPAQi Contabilidad»** (junto a la de Comercial): empresa de Contabilidad (se propone la que tiene el mismo RFC), usuario, contraseña, carga automática y **Probar acceso**. Funciona también al **agregar** una empresa nueva. La lista de empresas tiene la columna **Contabilidad** (Automática · ctXXX / Manual / Sin configurar). En «Descargas del SAT» hay un botón visible **Configurar Contabilidad** junto a «Cargar a Contabilidad». Si eliges una empresa de Contabilidad de otro RFC, avisa antes de guardar.

### 2.6.0 — 2026-10-17 — Carga de XML al ADD de CONTPAQi Contabilidad

- **Agregado**: botón **Cargar a Contabilidad** (Descargas del SAT). Sube los XML descargados al ADD de la empresa de Contabilidad que elijas, igual que el importador de CONTPAQi, sin abrir Contabilidad. **Clic derecho** en el botón (o la primera vez que lo pulsas) abre la configuración: empresa de Contabilidad (se propone la que tiene el mismo RFC), usuario, contraseña (cifrada con DPAPI del equipo, puede ir vacía) y «Cargar automáticamente lo nuevo después de cada descarga». **Probar acceso** inicia y cierra sesión sin cargar nada.
- **Cómo funciona**: no escribe por SQL en las bases del ADD. Busca el `GuidDSL` de la empresa en `ctXXX.dbo.Parametros`, abre una sesión de tipo SACI en el servidor de aplicaciones de CONTPAQi (`127.0.0.1:9080/saci`) y le entrega los XML en lotes de 50 (recibidos y emitidos por separado: los emitidos usan `SetDocumentsIssued`). Lo hace un script de Windows PowerShell 5.1 embebido (`CargaAdd.ps1`) porque las DLL de CONTPAQi (`ConvertidorADD`) son .NET Framework.
- **Idempotente**: antes de cargar lee los UUID que ya están en el ADD (`Comprobante`) y solo manda los que faltan; después vuelve a leer y cuenta como cargado únicamente lo que de verdad quedó. Marca `CfdiRecibido.FechaCargadoContabilidad`. Cargar dos veces no duplica.
- **Automático**: el servicio y «Revisar pendientes» cargan lo nuevo después de bajar del SAT si la empresa tiene la carga automática activa. Un fallo de Contabilidad se anota en la Bitácora y nunca detiene la descarga.
- **Esquema**: tabla `EmpresaContabilidad` (RFC, base ctXXX, usuario, clave cifrada, carga automática) y columna `CfdiRecibido.FechaCargadoContabilidad`. Se crean solas.
- **Requisitos**: esa máquina debe tener CONTPAQi Contabilidad con su servidor de aplicaciones (`Saci_CONTPAQi`) y la carpeta `C:\Program Files (x86)\Compac\ConvertidorADD`. El RFC de la empresa de Contabilidad debe ser el mismo que el de Descargas.
- **Ritmo**: ~50 XML por minuto (CONTPAQi valida el certificado de cada uno). Las cargas grandes tardan; no bloquean la descarga del SAT.
- Detalle técnico y hallazgos: `Entrenamiento\contabilidad\ADD_SACI_CARGA_DE_XML.md`.

### 2.5.1 — 2026-10-13 — Crear documentos: sin aviso de error falso

- **Corregido**: al terminar la ventana de crear documentos, Descargas mostraba «No se pudo abrir la creación de documentos» aunque los documentos ya estaban creados (el código de salida del Runner no era 0 al cerrar). Ahora se considera correcta toda ejecución cuya salida incluya «OK (…)».

### 2.5.0 — 2026-10-12 — Se abre desde Comercial, cobertura por año y carga manual

- **Agregado**: la aplicación acepta `--rfc <RFC>`. Si ya hay una copia corriendo (también escondida en la bandeja), la nueva **no abre otra ni muestra el aviso «ya está corriendo»**: le pide a la primera que se muestre y abra esa empresa, y se cierra. Se avisan por un evento con nombre (`Global\BrosLMV.DescargasUI.Mostrar`) y un archivo pequeño en `%ProgramData%\BrosLMV\descargas_abrir.txt`.
- **Corregido**: el candado de instancia única fallaba si la segunda copia no podía abrir el mutex con los derechos de `Create` (`UnauthorizedAccessException`), y se creía la primera. Ahora lo abre solo con `Synchronize` para confirmar que existe.
- **Para qué**: la plantilla de BrosLMV `ABRIR_DESCARGAS` pone un botón en Comercial que abre Descargas con el RFC de la empresa activa.
- **Agregado**: botón **Crear documentos** en la página CFDI (pestaña Recibidos). Consulta en Comercial (`docDocumentCFDiSAT`, por UUID) cuáles de los marcados ya están cargados y sin documento, deja `%ProgramData%\BrosLMV\crear_doc_pedido.json` (RFC, fecha y `DocSATID`), pide el usuario de Comercial (lo recuerda por empresa) y lanza `C:\BrosLMV\runner\BrosLMV.Runner.exe --appkey CREAR_DOC_DESDE_XML --bd <base> --userid <n>`: la plantilla toma el pedido (vale 24 h y se consume) y abre su ventana **sin abrir Comercial**. Si el Runner no está instalado, explica cómo terminar el paso en Comercial. Código en `descargas-ui\CreadorDocumentos.cs`.
- **Agregado**: **Cobertura por año** (botón en Salud): una fila por año y tipo (Recibidos / Emitidos) y una celda por mes. El color sale de los días que ninguna solicitud buena cubre (los mismos rangos y huecos de Salud) y el número es la cantidad de CFDI de ese mes en el equipo. Los meses anteriores al año de inicio configurado salen en gris claro, no en rojo. Solo lee la base local.
- **Agregado**: **alerta de vigencia de la e.firma** en Salud (lee el `.cer`, sin contraseña): vencida o a ≤ 7 días = crítico, ≤ 30 días = aviso, y avisa si el archivo no existe.
- **Agregado**: **Cargar XML o ZIP…** (botón y arrastrar y soltar sobre el tablero de la empresa). Mete XML sueltos, ZIP del portal del SAT o carpetas por el mismo camino que los paquetes del servicio (carpeta con su estructura, registro en la base, pase a Comercial si está configurado). Solo entra un comprobante si la empresa es su emisor o receptor; el tipo sale de los RFC. Reimportar no duplica. Código en `descargas/Cola/CargaManual.cs`; 6 pruebas nuevas (48 en total).
- **Agregado**: **Indicadores fiscales** (menú lateral). 11 reglas predefinidas sobre los CFDI del equipo, con conteo y lista de casos por empresa y periodo (este mes, este año, últimos 12 meses, año pasado, todo): emisor en lista 69-B, pagos que superan al ingreso, PUE con forma 99, PPD con forma distinta de 99, PPD sin complemento de pago (>30 días), parcialidad repetida, efectivo > $2,000, cancelación en proceso, posibles duplicados, uso S01 y pagos a facturas que no están en el equipo. Doble clic abre el detalle del CFDI; se exportan a Excel. Son señales para revisar, no dictámenes.
- **Agregado**: **indicadores propios**: consultas SQL de solo lectura sobre la base local (parámetros `@rfc`, `@desde`, `@hasta`), con nombre, importancia y botón «Probar». Se guardan en la tabla nueva `IndicadorPersonalizado`. Se rechaza todo lo que no sea SELECT/WITH (INSERT, UPDATE, DELETE, EXEC, INTO, `;` intermedios…) y se ejecutan dentro de una transacción que siempre se revierte. Código en `descargas/Datos/Indicadores.cs`; 13 pruebas nuevas (61 en total).
- **Rediseño completo de la interfaz** (ver `docs/desarrollo/DISENO_DESCARGAS.md`): una sola ventana con menú lateral por secciones (Trabajo, Revisión, Análisis, Sistema), selector de empresa con la e.firma por vencer a la vista, íconos vectoriales y un sistema de diseño propio (`Estilos\`). Cada función es ahora una **página** dentro de la ventana, no una ventana modal aparte.
- **Agregado**: **Panel** de inicio por empresa: estado del servicio, de la e.firma, de Comercial y del último XML; facturas recibidas y emitidas del mes con su variación; casos por revisar del año; cobertura del año; lista «Requiere atención» (salud + indicadores) con acceso directo, acciones rápidas y últimas solicitudes. Insignias en el menú (indicadores con casos, alerta de salud).
- **Cambiado**: la empresa activa se elige una vez (selector del menú) y todas las páginas trabajan con ella; antes cada ventana pedía la suya. Tabla de CFDI con filtros ordenados, estatus en pastillas, selector de fecha en español y totales como cifras. «Actividad» y «Bitácora» son dos pestañas de una página. Estados vacíos con mensaje en todas las tablas.
- **Corregido**: la tabla de **Conciliación mensual** salía con las columnas Tipo, SAT reporta, Vigentes, Cancelados, XML descargados y Faltan vacías (la fila exponía campos y WPF solo enlaza propiedades).
- Esquema SQL: solo se agrega la tabla `IndicadorPersonalizado` (se crea sola al abrir la aplicación); nada existente cambia.

### Sin publicar — 2026-10-02 — Metadatos al estilo SmartXML y renovación del token (Metadata confirmada después: ver 3.5.0)

- **Cambiado**: Metadata ya no se pide por meses cerrados del pasado. Cada hora (nunca de 00:00 a 00:59) y por dirección se piden **dos rangos que terminan hoy 23:59:59**: del 1-ene del año a hoy y de hace 3 días a hoy. Recibidos manda `EstadoComprobante="Todos"`; Emitidos no manda el atributo (`AutoSolicitador.MetadatosAsync`, origen `SmartXML` en `SolicitudDescarga`).
- **Por qué**: según el dueño, SmartXML (el sistema anterior) sí descargaba metadatos con esa cadencia y esos rangos. **Ese dato no está en este repositorio y no se pudo verificar desde aquí.** No está demostrado cuál de los factores (rango, cadencia, hora, `Todos`) importa; se replica lo que se dice que funcionaba y se mide.
- **Salvaguardas**: una solicitud de Metadata sin avanzar tras 6 h se marca «Vencida» y se vuelve a pedir; si hay 8 o más sin terminar, no se piden más; un rechazo (p. ej. 5002) se reintenta en el siguiente ciclo horario.
- **Riesgo conocido**: dentro de un mismo día los dos rangos tienen **los mismos parámetros** cada hora; el SAT puede contestar 5002/5005 (repetidas). Hoy solo se registra y se reintenta.
- **Corregido**: renovación del token cada 4 minutos (bug 26).
- Sin cambio de versión del instalador ni del esquema SQL por esta parte.

#### Metadata: estado de la investigación (2026-10-02)

| Intento | Qué se probó | Resultado medido |
|---|---|---|
| Meses cerrados, sin `EstadoComprobante` | 13 solicitudes (agosto) | Ninguna terminó (se creyó un estado «0» perdido: bug 18, real pero no era la causa de fondo) |
| Meses cerrados, `EstadoComprobante="Todos"` | 18 solicitudes (2026-10-01) | Siguieron «Aceptada» hasta vencer |
| Ráfaga de verificaciones | hasta 18 cada 10 min | 17 × 404 «Error no controlado», 3 × 300 «Token inválido» (bugs 25 y 26) |
| Dos rangos hasta hoy, cada hora (estilo SmartXML) | en producción con clientes | **Funciona**: los reportes terminan y llenan `CfdiMetadata` (confirmado 2026-11-30) |

**Resuelto (2026-11-30): Metadata funciona y está probada con clientes reales.** Lo que sigue es el registro de la investigación anterior. En total, de unas 66 solicitudes de Metadata de la empresa de pruebas **ninguna llegó a «Terminada»** y `CfdiMetadata` sigue vacía. Para medir el intento nuevo: `SELECT Tipo, Estatus, COUNT(*) FROM SolicitudDescarga WHERE TipoSolicitud='Metadata' AND Origen='SmartXML' GROUP BY Tipo, Estatus` (debe aparecer «Terminada» en minutos). Si no aparece en 24 h, el factor no era la forma de la petición.

### 2.4.0 — 2026-10-01 — Rediseño visual ejecutivo y exportación en Excel corporativo

- **Agregado**: motor de reporteo ejecutivo en Excel (`ExcelReporteEjecutivo.cs`) con ClosedXML v0.104.2: libro multi-hoja con diseño corporativo (Resumen Ejecutivo con KPIs y tarjetas, Cuentas por Cobrar con antigüedad de saldos, Cuentas por Pagar, Inconsistencias Fiscales Anexo 20, Notas de Crédito y Detalle de CFDIs del Mes).
- **Agregado**: botón de exportación ejecutiva integral (.xlsx) y botones de exportación directa por pestaña en la ventana de Reportes.
- **Agregado**: barra inferior de totales financieros en tiempo real en `DescargasWindow` (muestra suma de Subtotal, IVA, Retenciones y Total del filtro activo).
- **Agregado**: consulta y tabla de Top Clientes del mes (ventas) para análisis simétrico con Top Proveedores.
- **Mejorado**: rediseño gráfico integral de `MainWindow`, `ReportesWindow` y `DescargasWindow`: paleta corporativa coherente (#15324F navy, #2D6FE0 azul primario, acentos suaves), espaciado visual sin amontonamiento, estados hover elegantes en la barra lateral y tarjetas operativas con indicadores de estatus suaves.
- **Corregido**: exportación de `DescargasWindow` ahora escribe números y decimales nativos en Excel con filas de totales automáticas (`=SUM(...)`), congelado de encabezados y ajuste dinámico de columnas (se eliminaron advertencias de texto de Excel).

### 2.3.0 — 2026-10-01 — Confiabilidad y control

- **Agregado**: pantalla y comando de **Salud**, **conciliación mensual**, propagación de **cancelaciones a Comercial** con lista de revisión, **lista 69-B**, **vínculos con Comercial** (sugerencias y totales distintos), **respaldo cifrado** de las empresas y **34 pruebas automáticas** (ver «Confiabilidad y control»). Latido del servicio y avisos locales en el Registro de eventos de Windows.
- **Corregido**: Metadata ahora manda `EstadoComprobante` y tiene su propia cobertura (bug 24, por confirmar contra el SAT); la autoreparación de nombres `[UUID]` corre en el servicio y registra un solo resumen.
- **2.2.3 no se instaló en ningún equipo**; la 2.3.0 la reemplaza. Actualizar: ejecutar el instalador encima. Volver atrás: instalador 2.1.1 (las columnas y tablas nuevas no estorban).

### 2.2.3 — 2026-10-01 — Reportes sin cierres

- **Corregido**: doble clic en una fila de las tablas de Reportes cerraba la aplicación (bug 23). Cualquier error de la interfaz se anota y se avisa en vez de cerrar el programa.
- **2.2.2 no se instaló en ningún equipo**; la 2.2.3 la reemplaza.

### 2.2.2 — 2026-10-01 — XML visibles en Comercial

- **Corregido**: «Archivo no encontrado» al abrir un XML recibido/emitido importado por Descargas (el archivo no se colocaba donde Comercial lo busca ni existía la ruta configurada) y CFDI de predial que no se podían importar por `CondicionesDePago` demasiado largo (bug 21); archivos nombrados literalmente `[UUID].xml` (bug 22).
- **Cambiado**: el importador ahora coloca el XML en `<RutaXML…>\Procesado\<uuid>.xml` y crea, si falta, el registro mínimo de rutas en `orgBusinessEntityCFD`.
- **2.2.1 no se instaló en ningún equipo**; la 2.2.2 la reemplaza.

### 2.2.1 — 2026-10-01 — Todos los meses del año, no solo enero

- **Corregido**: el alta de una empresa pedía solo un mes; febrero en adelante no se pedía nunca; un rechazo 5002 detenía todos los demás meses; y la bitácora podía tumbar el proceso con *Access denied* (bug 20).
- **Cambiado**: se piden todos los meses pendientes en una pasada (hasta 36), un tramo rechazado se omite y se sigue, ante 5002 se repite de inmediato con el rango ensanchado, y se quitó el freno por rechazos seguidos.
- **2.2.0 no se llegó a instalar en ningún equipo**; la 2.2.1 lo reemplaza. Actualizar y volver atrás: igual que en la 2.2.0.

### 2.2.0 — 2026-10-01 — Sin lagunas, estatus al día y servicio que se reinicia solo

- **Corregido**: solicitudes que el SAT aceptaba pero se perdían por un estado inválido (bug 18, Metadata «atorado»); lagunas de descarga por avanzar solo desde la última fecha, paquetes fallidos sin reintento, freno definitivo por rechazos y solicitudes que nunca terminaban (bug 20); servicio que se quedaba detenido por falta de `failureflag` (bug 20).
- **Agregado**: mapa de días cubiertos y petición de todos los huecos; barrido semanal de 12 meses; verificación de faltantes contra Metadata; estatus Vigente/Cancelado cada 30 min con historial `CfdiEstatusHistorial` (bug 19); latido por hora y vigilante de 40 min en el servicio.
- **Actualizar un equipo con la versión anterior**: ejecutar el instalador 2.2.0 encima (detiene, reemplaza y vuelve a registrar el servicio con `failureflag`). La base de datos se actualiza sola al primer arranque (esquema idempotente) y las solicitudes dañadas con estatus `0` se rescatan.
- **Volver a la 2.1.1**: ejecutar el instalador 2.1.1; las columnas y tablas nuevas no estorban.

## 1. Qué es esto

Subproducto independiente de BrosLMV (no comparte versión ni instalador con el addon de Comercial PRO). Descarga los CFDI (XML) de un contribuyente directo del **Servicio de Descarga Masiva de CFDI del SAT** (protocolo SOAP oficial, no scraping), los guarda en una base de datos SQL Server **propia**, y expone una interfaz de escritorio WPF para gestionarlos.

**Decisiones de producto explícitas del usuario (no negociables, ya tomadas):**

- **No vincula automáticamente** los XML a documentos de Comercial Pro. Solo los deja disponibles para asociación manual — "solo quiero dejarlos disponibles".
- Debe llevar **auditoría/histórico real** en su propia BD: cambios de estatus de cancelación a través del tiempo, relaciones entre CFDI (notas de crédito, sustituciones).
- Debe soportar **disparo automático y manual**, con reintentos, bajo consumo de recursos (pensado para Tarea Programada de Windows).
- **La contraseña de la FIEL SÍ se guarda** (cifrada). Cita textual del usuario: *"si quiero que la contraseña la guarde en algún lado encriptada si quiere pero que si la guarde, no puede pedirla cada vez, si no no servirá hacerlo automático"* — pedirla cada vez rompe el propósito de automatizar.
- **Catálogo de empresas propio**, independiente de cómo esté organizada la base de Comercial Pro (una sola base de Comercial puede agrupar varias razones sociales/RFC).
- Cifrado con **DPAPI atado a esta máquina** (mismo mecanismo que ya usa el addon para su cadena de conexión en `src\Rutas.cs`), no portable entre equipos — decisión explícita, confirmada vía pregunta directa al usuario.
- La UI debe **abrir mostrando el listado de empresas primero**, no un formulario de configuración.

## 2. Estructura de carpetas

```
descargas/                          <- motor + CLI (net8.0, consola)
  Sat/
    SatFirmaXml.cs                  <- carga FIEL, firma XML-DSig (3 variantes)
    SatSoapClient.cs                <- los 4 clientes SOAP contra el SAT
  Datos/
    EsquemaSql.cs                   <- DDL idempotente de la BD propia
    BrosSatDb.cs                    <- acceso a datos (todo parametrizado)
    CfdiXmlParser.cs                <- parseo de CFDI 3.3 / 4.0
    DpapiHelper.cs                  <- cifra/descifra contraseña de FIEL
  Cola/
    SolicitudWorker.cs              <- una "pasada" del motor de cola automática
    SolicitudChunker.cs             <- parte un rango de fechas en tramos de mes (compartido UI/CLI)
    OrganizadorArchivos.cs          <- decide carpeta + nombre de archivo de cada XML (configurable por empresa)
    Bitacora.cs                     <- log a consola + archivo fijo en %LOCALAPPDATA%
  Program.cs                       <- CLI (--cer/--key/--password/--auto/...)
  BrosLMV.Descargas.csproj
  DOCUMENTACION.md                  <- este archivo

descargas-ui/                       <- interfaz de escritorio (net8.0-windows, WPF)
  MainWindow.xaml(.cs)              <- pantalla inicial: listado de empresas + detalle
  EmpresaWindow.xaml(.cs)           <- alta Y edición de empresa (Nombre/RFC/.cer/.key/password + carpeta/estructura/plantilla de XML)
  ConexionWindow.xaml(.cs)          <- primer arranque: cadena de conexión SQL
  SolicitarWindow.xaml(.cs)         <- diálogo para lanzar una SolicitaDescarga manual (parte el rango en meses)
  BitacoraWindow.xaml(.cs)          <- visor de la bitácora (Cola/Bitacora.cs) dentro de la app
  Configuracion.cs                  <- config.json junto al exe (solo cadena de conexión)
  BrosLMV.DescargasUI.csproj        <- enlaza (no copia) los .cs de descargas/
```

Patrón reutilizado del resto del repo: los `.cs` de `descargas/` se **enlazan** (`<Compile Include="..\descargas\..." Link="..." />`) dentro de `descargas-ui`, nunca se duplican — un solo origen de verdad.

## 3. El protocolo del SAT (Servicio de Descarga Masiva de CFDI)

Real, documentado, verificado contra producción — **no** es el manual PDF de 2022 del SAT, que está desactualizado en varios puntos (ver sección de trampas). Son 4 operaciones SOAP en **2 hosts distintos**.

### 3.1 Autenticacion.svc
`https://cfdidescargamasivasolicitud.clouda.sat.gob.mx/Autenticacion/Autenticacion.svc`

Única llamada firmada directamente con la FIEL vía **WS-Security** (Timestamp + BinarySecurityToken + XML-DSig con C14N exclusivo, `KeyInfo`/`SecurityTokenReference`). Devuelve un token válido ~5 minutos. **No consume cupo diario.**

Implementado en `SatFirmaXml.FirmarAutentica` + `SatSoapClient.AutenticarAsync`.

### 3.2 SolicitaDescargaService.svc (mismo host que Autenticacion)
Partido en 3 operaciones — **no** es una sola operación genérica como decía el manual viejo:
- `SolicitaDescargaEmitidos`
- `SolicitaDescargaRecibidos`
- `SolicitaDescargaFolio`

Usa el token de Autenticación vía header HTTP `Authorization: WRAP access_token="..."`, **más** su propia firma XML-DSig separada — estilo "enveloped" (C14N estándar, transform `enveloped-signature`, `KeyInfo`/`X509Data` con `X509IssuerSerial` + `X509Certificate`; distinto estilo de firma que Autenticación).

Puntos que rompieron en pruebas reales y ya están corregidos:
- `RfcReceptor` es un **atributo XML plano**, no un elemento anidado `<RfcReceptores>` (el manual viejo decía lo segundo).
- `EstadoComprobante="Vigente"` es **obligatorio** cuando `TipoSolicitud="CFDI"` (descarga de XML) — si falta, el SAT regresa `CodEstatus=301`.

**Esto SÍ consume cupo diario real** — el código lo protege detrás del flag explícito `--solicitar` en el CLI y de una confirmación en la UI (`SolicitarWindow` muestra "⚠ gasta cupo real").

Implementado en `SatFirmaXml.FirmarSolicitud` + `SatSoapClient.SolicitarDescargaAsync`.

### 3.3 VerificaSolicitudDescargaService.svc (mismo host)
Una sola operación, **no** consume cupo diario, se puede llamar tantas veces como se quiera. Petición: `<solicitud IdSolicitud=".." RfcSolicitante="..">` + firma enveloped (mismo estilo que 3.2).

Respuesta: `EstadoSolicitud` (1=Aceptada, 2=EnProceso, 3=Terminada, 4=Error, 5=Rechazada, 6=Vencida), `NumeroCFDIs`, lista repetida de `IdsPaquetes`.

Implementado en `SatFirmaXml.FirmarVerificaSolicitud` + `SatSoapClient.VerificarSolicitudAsync`.

### 3.4 DescargaMasivaService.svc (**host distinto**, sin "solicitud" en el nombre)
`https://cfdidescargamasiva.clouda.sat.gob.mx/...`

Petición: `<PeticionDescargaMasivaTercerosEntrada><peticionDescarga IdPaquete=".." RfcSolicitante="..">` + firma enveloped.

**Trampa real encontrada**: el estatus de la respuesta (`CodEstatus`/`Mensaje`) viene en el **SOAP Header** (`<h:respuesta .../>`), no en el Body. `GetElementsByTagName("respuesta")` no encuentra un elemento con prefijo — hubo que buscar por `LocalName` iterando todos los elementos.

**Límites duros del SAT**: máximo **2 descargas por paquete**, el paquete vive **72 horas**.

Implementado en `SatFirmaXml.FirmarPeticionDescarga` + `SatSoapClient.DescargarAsync`.

### 3.5 Cómo se descubrieron las trampas
No por prueba y error contra el SAT (cada intento fallido en 3.2/3.4 gasta tiempo/cupo) — se verificó contra el **WSDL en vivo real** (`?wsdl`, `?xsd=xsd0`) y fuentes externas antes de cada corrección, y se probó primero con certificados/firmas de prueba desechables offline cuando fue posible (ej. el bug de `<KeyInfo><KeyInfo>` duplicado se encontró así, sin gastar ninguna llamada real).

## 4. Modelo de datos (BD propia, `descargas/Datos/EsquemaSql.cs`)

DDL 100% idempotente (`IF NOT EXISTS` en cada `CREATE`), se corre en cada arranque — no hay sistema de migraciones aparte todavía porque el esquema es chico.

| Tabla | Propósito |
|---|---|
| `Empresa` | Catálogo propio del descargador: `EmpresaID, Nombre, RFC (UNIQUE), RutaCer, RutaKey, PasswordCifrada (DPAPI), Activa, FechaAlta`, más `CarpetaXml, EstructuraCarpetas, PlantillaNombreArchivo` (**2026-08-14**, configurables por empresa desde `EmpresaWindow` — ver sección 7). No depende de cómo esté organizada la BD de Comercial. |
| `SolicitudDescarga` | Cada `SolicitaDescarga` hecha: `IdSolicitud, EmpresaID (FK nullable), RfcSolicitante, Tipo (Recibidos/Emitidos), TipoSolicitud (CFDI/Metadata, 2026-08-14), FechaInicial/Final, Estatus, NumeroCFDIs, Origen (Manual/Automatica), FechaSolicitud, FechaUltimaVerificacion`. |
| `SolicitudDescargaPaquete` | Paquetes (`IdPaquete`) que una solicitud reportó listos; `VecesDescargado` (tope 2), `FechaUltimaDescarga`. |
| `CfdiRecibido` | Un XML descargado y parseado: UUID (`UNIQUE`, evita duplicados), emisor/receptor, `Subtotal`/`Descuento`/`IVA`/`Retenciones`/`Total` (para CFDI tipo Pago, `Total` se llena sumando `MontoTotalPagos` del complemento — ver bug #15), forma/método de pago, moneda, `TipoCambio`, `EstatusSat` (Vigente/Cancelado), `Archivado` (saca del historial visible sin borrar fila ni XML), `RutaArchivoXml`, `FechaDescarga`. |
| `CfdiConcepto` | Las partidas del CFDI (`ClaveProdServ`, `Descripcion`, `Cantidad`, `ValorUnitario`, `Importe`) — **usada desde 2026-08-14** (`CfdiXmlParser.Conceptos`, `BrosSatDb.GuardarConceptos`/`ObtenerConceptos`, visible en `CfdiDetalleWindow`). Deliberadamente sin desglosar impuestos por partida ni complementos especiales de nómina (decisión explícita del usuario: "los de nómina no necesitamos darle tanto problema con eso"). El XML original en `RutaArchivoXml` es siempre la fuente de verdad completa. |
| `CfdiRelacion` | Relaciones entre CFDI (notas de crédito, sustituciones) vía `UUID`/`UUIDRelacionado`/`TipoRelacion`. |
| `CfdiVinculo` | Reservada, **aún sin usar desde la UI** — pensada para el día que se asocie un CFDI a un `docDocument` de Comercial Pro (`DocumentID` es una referencia lógica, sin FK real entre motores/bases distintas). |

La BD vive separada de la de Comercial Pro a propósito: Comercial solo la **consulta**, nunca la escribe, y el esquema puede evolucionar libremente.

## 5. Seguridad — decisiones y su porqué

- **Contraseña de la FIEL**: cifrada con DPAPI (`ProtectedData.Protect`, `DataProtectionScope.LocalMachine`) + entropía fija propia (`DpapiHelper.cs`). Atada a la máquina donde se cifró — si alguien copia la BD o el archivo a otro equipo, no la puede descifrar ahí. Se descifra solo en memoria, en el momento exacto de usarla (`MainWindow.CargarFielEmpresa`), nunca se vuelve a mostrar ni pedir al usuario.
- **Nunca en texto plano**: ni en la BD, ni en `config.json` (que solo guarda la cadena de conexión SQL), ni en logs.
- **Validación temprana**: `EmpresaWindow` intenta cargar la FIEL de verdad (`SatFirmaXml.CargarFiel`) ANTES de guardar — si la contraseña está mal, se sabe al momento de darla de alta, no en la primera corrida automática sin nadie viendo.
- **Todo el acceso a SQL es parametrizado** (`SqlParameter`/`AddWithValue`), nunca concatenación de strings hacia SQL — ver `BrosSatDb.cs`.
- **Llamadas reales al SAT siempre detrás de flags explícitos**: el CLI requiere `--autenticar`/`--solicitar` por separado; la UI muestra advertencia de "gasta cupo real" antes de cualquier `SolicitaDescarga`.

## 6. Bugs reales encontrados y su causa raíz (para no repetirlos)

1. **`<KeyInfo><KeyInfo>` duplicado** en la firma WS-Security de Autenticación — `SignedXml` ya envuelve el `KeyInfo`, no había que hacerlo de nuevo en `BinarySecurityTokenReferenceClause.GetXml()`. Encontrado con un certificado de prueba desechable, sin gastar llamadas reales.
2. **`RSA.ImportEncryptedPkcs8PrivateKey` no existe en net48** — por eso `descargas/BrosLMV.Descargas.csproj` (y `descargas-ui`) apuntan a **net8.0**, no al net48 del resto del addon. Deliberado, documentado en el propio `.csproj`.
3. **404 en la URL de `SolicitaDescarga`** — segmento de ruta y mayúsculas/minúsculas incorrectos; corregido verificando contra documentación externa, no a prueba y error.
4. **500 "ActionNotSupported"** — el nombre real de la operación es `SolicitaDescargaRecibidos`/`Emitidos`/`Folio`, no un genérico `SolicitaDescarga`; confirmado contra el WSDL real en vivo.
5. **`CodEstatus=301`** — faltaba el atributo `EstadoComprobante="Vigente"` en la petición de tipo `CFDI`.
6. **`CodEstatus` vacío al descargar** — el estatus viene en el SOAP Header con prefijo (`<h:respuesta>`), `GetElementsByTagName` no lo encuentra; hubo que buscar por `LocalName`.
7. **`EXEC('...' + QUOTENAME(@x))` no parsea en T-SQL** ("Incorrect syntax near 'QUOTENAME'") — limitación real del parser, confirmada con `sqlcmd`. Hay que precalcular `QUOTENAME` en una variable aparte antes de concatenar (ver `MainWindow.AsegurarBaseDeDatos`).
8. **SQL Server no deja conectar directo a una base inexistente**, ni con Windows Auth — hay que conectarse primero a `master` y crear la base si falta, ANTES de abrir la conexión real.
9. **Binding de WPF silenciosamente roto**: `{Binding X}` solo resuelve **propiedades** públicas (`{ get; set; }`), no **campos** públicos — sin excepción, la celda simplemente queda en blanco. Las clases `EmpresaRow`/`SolicitudRow`/`CfdiRow` de `MainWindow.xaml.cs` tuvieron que convertirse de campos a propiedades. (Primera hipótesis descartada: el bug de contraste de `SystemColors.Highlight*` de WPF — no era la causa real, aunque los overrides de brushes que se agregaron para probarla se quedaron como estilo defensivo razonable.)
10. **Fechas mostrándose un día adelantado**: columnas `DATETIME2` llenadas con `SYSUTCDATETIME()` se leen con `DateTime.Kind = Unspecified` vía `SqlDataReader.GetDateTime` — `.ToLocalTime()` sobre eso es un no-op. Corregido marcando explícitamente `DateTime.SpecifyKind(reader.GetDateTime(...), DateTimeKind.Utc)` al leer (`BrosSatDb.ObtenerSolicitudesRecientes`) y llamando `.ToLocalTime()` recién al formatear para mostrar (`MainWindow.CargarDetalle`).
11. **Filesystem insensible a mayúsculas de Windows**: borrar la carpeta vieja `Assets/` (WebView2) con `rm -rf` se llevó por delante la recién creada `assets/` (minúsculas) del mismo directorio — hubo que volver a copiar los PNG.
12. **`EmpresaWindow` sin espacio para los botones Guardar/Cancelar**: diálogo de alto fijo (420) y `ResizeMode="NoResize"` — el contenido se salía del área visible sin scroll ni forma de agrandar. Corregido con `Height="520" MinHeight="480"` y `ResizeMode="CanResizeWithGrip"`.
13. **Comentarios XML con `--` rompen `.csproj`** (`MSB4025`) — pasó varias veces en ambos `.csproj` de este proyecto; evitar doble guion dentro de comentarios XML.
14. **Comillas literales rompen un string verbatim de C#** (`@"..."`) — un comentario SQL dentro del DDL de `EsquemaSql.cs` con comillas `"así"` cerró el string antes de tiempo (155 errores de parseo en cascada). Mismo tipo de trampa que el bug 13 pero con C#, no XML — cualquier comentario dentro de un `@"..."` debe evitar comillas dobles sueltas (o escaparlas como `""`).
15. **`Total="0"` en CFDI de tipo Pago (REP)** — el comprobante de tipo `P` no trae el monto real en el atributo `Total` del nodo raíz; el monto de verdad está en el complemento de Pagos, en uno o más nodos `<Pago MontoTotalPagos="...">`. `CfdiXmlParser` ahora detecta `TipoComprobante="P"` y suma esos nodos (buscados por nombre local, sin atarse a si el complemento es Pagos 1.0 o Pagos20).
16. **Paquetes grandes (1332 CFDIs) se descargan "exitosos" pero vacíos** — `DescargaMasivaService.svc` puede responder con `<Paquete>` presente (nodo existe, `CodEstatus` de éxito) pero **con contenido base64 vacío (0 bytes)**. El código original solo revisaba que el nodo `<Paquete>` existiera, así que marcaba `Exito=true` y tronaba después al abrir un ZIP de 0 bytes ("Central Directory corrupt"), perdiendo el `CodEstatus`/`Mensaje` real. Corregido en `SatSoapClient.DescargarAsync`: un paquete de 0 bytes decodificados ahora se trata como error real, exponiendo `CodEstatus`/`Mensaje`. Con el fix, el SAT reveló el motivo real en un caso de prueba: **`CodEstatus=5008 Mensaje="Maximo de descargas permitidas"`** — el SAT SÍ contó como consumidas las 2 descargas permitidas del paquete aunque ambas regresaron vacías, dejando ese paquete irrecuperable por este canal. Sospecha (no confirmada): paquetes muy grandes (order de magnitud >1000 CFDIs) pueden estar cerca de un límite práctico del SAT que hace que el servidor falle en armar el ZIP pero aun así consuma el intento de descarga — si se repite, vale la pena partir la `SolicitaDescarga` en rangos de fecha más chicos para evitar paquetes tan grandes. `SolicitudWorker` también se blindó: si el ZIP falla al abrir por cualquier otra razón, ahora guarda los bytes crudos en disco (`_crudo_no_es_zip.bin`) en vez de perder la evidencia, y de todos modos registra el intento (el SAT ya lo contó del lado suyo aunque el cliente no haya podido usarlo).
17. **"Terminada" en la UI no significaba que los datos llegaron** (reportado directo por el usuario 2026-08-14: *"dice terminado y da los numero de CFDIS, no tiene sentido"*) — `Estatus="Terminada"` en `SolicitudDescarga` solo refleja que el SAT ya **procesó la solicitud** (`EstadoSolicitud`), algo completamente distinto de si la **descarga del paquete** funcionó (bug #16). Con el caso real de arriba, la solicitud se veía "Terminada, 1332 CFDIs" en la cola aunque cero CFDIs habían llegado a la base — engañoso. Corregido: nueva columna `SolicitudDescargaPaquete.UltimoError` (motivo real del último intento fallido, `NULL` si el último intento fue exitoso), y `SatDescargaResultado.RespuestaSatRecibida` distingue "el SAT respondió con un SOAP real (cuenta contra las 2 descargas)" de "falló antes de llegar al SAT (seguro reintentar sin penalidad)". La UI ahora muestra "Error de descarga" (agrupado en la pestaña Rechazadas/Error) en vez de "Terminada" cuando un paquete agotó sus 2 intentos sin éxito, con una columna nueva mostrando el `CodEstatus`/`Mensaje` real.

18. **Solicitudes que el SAT acepta y aquí «no funcionan» (Metadata y algunas de CFDI)** (reportado 2026-09-30: *"no me gusta que los metadatos los acepte el SAT y no funcione aquí, otros sistemas sí lo hacen"*). Causa raíz, confirmada en la base de este equipo: cuando `VerificaSolicitudDescarga` contestaba **sin un `EstadoSolicitud` válido (1 a 6, por ejemplo 0)**, `SolicitudWorker` guardaba ese valor tal cual como `Estatus = '0'`. Como la lista de pendientes solo incluye `Aceptada`/`EnProceso`, la solicitud **salía de la cola para siempre y nunca se volvía a preguntar al SAT**, aunque lo terminara minutos después. Resultado real: **26 solicitudes** quedaron en `'0'` (20 de Metadata y 6 de CFDI; ninguna con paquetes ni `UltimoCodEstatus`), y de ahí la conclusión equivocada de que *«Metadata se queda atorado en 13 de 13 intentos»* (comentario de `Cola/AutoSolicitador.cs`, y el reintento semanal que se puso por eso). La librería de referencia `phpcfdi/sat-ws-descarga-masiva` trata un `EstadoSolicitud` fuera de 1–6 como *Desconocido* y sigue consultando; no lo da por terminado. Corregido: (a) `SolicitudWorker` ya no sobrescribe el estatus con un valor inválido: conserva `Aceptada`/`EnProceso`, anota `UltimoCodEstatus`/`UltimoMensaje` (`BrosSatDb.RegistrarVerificacionSinEstado`) y lo reintenta en la siguiente pasada, escribiendo en la bitácora `EstadoSolicitud`, `CodEstatus`, `CodigoEstadoSolicitud` y `Mensaje` reales; (b) `SatSoapClient.VerificarSolicitudAsync` busca el resultado por nombre local y lee los atributos sin distinguir mayúsculas (como la librería de referencia); (c) `EsquemaSql` regresa a `EnProceso` las filas dañadas (`Estatus IN ('0','')`) para que la siguiente pasada las vuelva a verificar. **Pendiente de confirmar contra el SAT real**: qué contesta exactamente en esos casos (la bitácora ahora lo dice) y si las solicitudes antiguas ya vencieron (el SAT responderá `Vencida`, y entonces habrá que volver a solicitar ese tramo). Si Metadata ya completa bien, se puede quitar el reintento semanal de `AutoSolicitador`.

19. **El estatus Vigente/Cancelado solo se refrescaba una vez al día y dependía de Metadata** (reportado 2026-09-30: *"tenemos que todo el tiempo estar actualizando estatus"*). Metadata es el canal del SAT que informa cancelaciones, pero estaba roto (bug 18); y la verificación pública corría una vez cada 20 h, una consulta tras otra, sin reintentos. Ahora la actualización **no depende de Metadata**: el servicio corre `VerificarEstatusAsync` cada **30 min**; cada pasada toma los CFDI con la revisión más vieja (`BrosSatDb.ObtenerCfdiParaVerificar`: los de los últimos 120 días se revisan cada **6 h**, los demás cada **24 h**, incluidos los archivados), con 4 consultas en paralelo, 3 intentos por CFDI y tope de 800 CFDI / 12 min por pasada (lo que no alcance sigue en la siguiente). Medido: 800 consultas en 45 s. Además: `"No Encontrado"` **ya no pisa** un estatus bueno (solo marca la fecha de revisión; antes sobrescribía `EstatusSat`), se guarda `EstatusCancelacion` (p. ej. «En proceso») y cada cambio queda en la tabla nueva **`CfdiEstatusHistorial`** con la fecha en que se detectó. Si Metadata llega a funcionar, solo suma una segunda fuente. **No incluye todavía**: avisar o marcar el documento en Comercial cuando un CFDI pasa a Cancelado.

20. **Lagunas de descarga y servicio que se detiene** (reportado 2026-09-30, de un cliente real: si fallaba la descarga del día 17 y se descargaba el 19, el 17 se olvidaba; y el servicio dejaba de descargar hasta abrir la app y dar una solicitud nueva). Causas y arreglos:
    - **Avance por «última fecha» (`ObtenerUltimaFechaCubierta` = `MAX(FechaFinal)`)**: una solicitud buena posterior tapaba para siempre un hueco anterior. Ahora `BrosSatDb.ObtenerRangosCubiertos` arma el **mapa de días cubiertos** (cada solicitud con su propio rango) y `Huecos.PrimerHueco` devuelve el primer tramo sin cubrir desde `AnioInicioDescargas`; `AutoSolicitador` pide ese hueco, el más antiguo primero. Cuenta como cubierta una solicitud `Terminada` sin paquete perdido (2 descargas con error) ni paquete nunca bajado pasadas 72 h, o una `Aceptada`/`EnProceso` de menos de 3 días. Probado con el caso real (días 1–16 y 19–20 cubiertos → hueco 17–18).
    - **Paquetes que fallaban una vez no se reintentaban**: solo se bajaban los de `VecesDescargado = 0`. Ahora se reintentan también los de 1 descarga con error (tope de 2 que impone el SAT).
    - **Solicitudes aceptadas que nunca terminan** se descartaban en silencio: ahora a los 3 días pasan a `Vencida` y su rango se vuelve a pedir.
    - **Mismos parámetros = límite del SAT (5002)**: un reintento del mismo hueco amplía el inicio un día por intento previo (`ContarSolicitudesDelRango`), con tope de 10, para que no sea «la misma solicitud». El guardado sigue siendo idempotente por UUID, así que el traslape no duplica nada.
    - **El freno por rechazos era definitivo** (3 seguidos → no se reintentaba hasta forzar a mano): ahora solo espacia los intentos a uno cada 6 h.
    - **Barrido semanal** (`BarridoAsync`): en fin de semana (o si pasaron 9 días) se vuelven a pedir los últimos 3 meses completos, Recibidos y Emitidos (6 solicitudes por semana), con el mismo ensanche para evitar repetidos. Es la red de seguridad contra una solicitud «Terminada» incompleta.
    - **Servicio que se queda detenido**: (1) el servicio estaba registrado con reinicio automático **pero sin el flag `failureflag`**, así que Windows solo lo reiniciaba si el proceso *se caía*, no si terminaba con error de forma limpia (p. ej. una excepción fuera de `EjecutarSeguro`); el instalador ahora ejecuta `sc failureflag … 1`. (2) Todo el cuerpo del ciclo del `Worker` va protegido (también la bitácora). (3) Latido de una línea por hora en la bitácora. (4) Vigilante: una pasada de más de 40 min termina el proceso con error y Windows lo reinicia. **Para el servicio ya instalado hay que reinstalar o ejecutar `sc failureflag "BrosLMV Descargas" 1`.**
    - **Sin preocuparse por el cupo (decisión del usuario 2026-10-01: «XML en línea + de CONTPAQi deja hacer pruebas y pruebas; debemos entregar algo confiable»)**: se pide **todo** hueco en la misma pasada (hasta 12 tramos por dirección, el más antiguo primero), el barrido semanal cubre **12 meses**, y Metadata se pide con cada tramo (ya no solo cada 7 días). Además, **verificación contra Metadata**: `BrosSatDb.ObtenerMesesConFaltantes` compara los CFDI vigentes que reporta el SAT con los XML descargados; si falta alguno, `AutoSolicitador.FaltantesAsync` vuelve a pedir ese mes completo (cada 6 h como máximo por mes, con el rango ensanchado). Y `GuardarMetadata` pasa a `Cancelado` (con historial, `Fuente='Metadata'`) un CFDI ya descargado que figuraba Vigente; nunca al revés, porque Metadata es una foto.
    - **«Pedí todo 2026 y solo generó enero»** (empresa nueva con `AnioInicioDescargas=2026`, 2026-10-01). Tres causas: (1) el alta pedía **un solo tramo (un mes)** por pasada; (2) el avance usaba `MAX(FechaFinal)`: el pedido «retroactivo» de la última semana quedaba `Terminada` y hacía creer que todo estaba cubierto hasta el 30 de septiembre, así que febrero–agosto **no se pedían nunca** (mismo bug de las lagunas); (3) en Recibidos, enero fue rechazado con **5002** (el SAT ya había recibido esos parámetros, p. ej. de otro sistema con el mismo RFC) y el freno por 3 rechazos seguidos detenía **toda** la dirección. Arreglo: se piden todos los meses pendientes en la misma pasada (hasta 36); un tramo rechazado ya no corta el bucle (se omite y se sigue con el siguiente); ante un **5002** se repite de inmediato con el inicio un día antes (hasta 5 veces); el freno por rechazos seguidos se quitó (un rango rechazado se vuelve a intentar a las 6 h, o a la hora si fue 5002); y no se hace barrido en la misma pasada que acaba de pedir huecos. Comprobado con la empresa real: Emitidos pasó de «solo enero» a enero–septiembre pedidos en una pasada.
    - **La bitácora ya no puede tumbar el proceso**: una pasada lanzada por un usuario falló con *Access denied* al escribir el log creado por el servicio (cuenta SYSTEM) y la excepción mataba el proceso; en el servicio eso mismo lo habría detenido. `Bitacora.Anotar` prueba la ruta compartida, luego la carpeta `BrosLMV\Descargas\logs` del perfil del usuario, y si ninguna sirve descarta la línea.
21. **«Archivo no encontrado: \Procesado\<uuid>.xml» al abrir un XML en Comercial** (reportado 2026-10-01). Comercial no guarda el XML en su base: la fila de `docDocumentCFDiSAT` solo trae `XMLFileName` y la ventana *XML Recibidos/Emitidos* lo busca en `<orgBusinessEntityCFD.RutaXMLRecibidos|RutaXMLEmitidos>\Procesado\<nombre>.xml` (donde Comercial deja lo que importa él mismo). El importador directo escribía **solo la fila** y nunca el archivo, y además la empresa no tenía registro en `orgBusinessEntityCFD`, por eso la ruta salía vacía (`\Procesado\…`). Arreglo (`ComercialImportador.AsegurarArchivoProcesadoAsync`, también para filas ya existentes): lee la ruta de esa tabla; si está vacía usa la carpeta configurada en la empresa de Descargas y la **llena solo si estaba vacía** (nunca pisa una ruta del usuario); si la empresa no tiene registro, crea el mínimo con **solo las rutas**; y deja el XML en `Procesado` (no en la raíz: ahí Comercial lee lo pendiente por importar y se duplicaría la fila). `CondicionesDePago` se recorta a 100 caracteres (la columna mide 100; los CFDI de predial traen texto largo y fallaban). Con la empresa real: 12,408 XML colocados y 0 errores de importación. Para deshacer el registro creado: `DELETE FROM orgBusinessEntityCFD WHERE BusinessEntityID = 1` en esa base de Comercial.
22. **Archivos llamados literalmente «[UUID].xml»** (empresa dada de alta con la plantilla de nombre escrita con corchetes en lugar de `{UUID}`): los 12,411 XML quedaron como `[UUID].xml`, `[UUID]_0009caa1.xml`… `OrganizadorArchivos` ahora acepta `[UUID]` como `{UUID}` y `RepararNombresLiterales` renombra los existentes a `<uuid>.xml` (se renombraron los que el usuario podía modificar; los creados por el servicio con otra cuenta dieron *acceso denegado* y se quedan con su nombre, sin afectar a Comercial).
23. **Doble clic en una fila de Reportes cerraba toda la aplicación** (reportado 2026-10-01, en «Top proveedores»). Las tablas de `ReportesWindow` no eran de solo lectura y sus filas son tipos anónimos (propiedades sin `set`): el doble clic abre la celda en edición, el enlace bidireccional contra una propiedad de solo lectura lanza `InvalidOperationException` y, sin manejador global, WPF cierra el proceso. Arreglo: las 6 tablas de reportes con `IsReadOnly="True"`, y `App` registra `DispatcherUnhandledException` (anota en la bitácora, avisa y deja la ventana abierta) para que ningún error de interfaz vuelva a cerrar la aplicación. Causa deducida del código; no se reprodujo con la interfaz en pantalla.
24. **Metadata aceptada por el SAT y nunca terminada: hipótesis «falta `EstadoComprobante`»** (2026-10-01, **hipótesis descartada como causa confirmada**). Se supuso que, como la librería de referencia `phpcfdi/sat-ws-descarga-masiva` manda `EstadoComprobante="Todos"` cuando no filtra, omitirlo era el defecto. La lectura del código de esa librería es correcta (`DocumentStatus::undefined()` → `Todos`), pero **mandarlo no resolvió nada**: con el atributo, las solicitudes siguieron «Aceptada» sin terminar. Ver el bug 25 y la sección «Metadata: estado de la investigación».
25. **Metadata con 0 CFDI y falsos «404 Error no controlado»: saturación por ráfaga** (2026-10-01). Dato medido: al verificar en ráfaga (hasta 18 solicitudes cada 10 min en pocos segundos) el SAT contestó `CodEstatus="404" Mensaje="Error no controlado."` de forma intermitente (17 veces en la base de pruebas). Arreglo: `SolicitudWorker` espera 2 segundos entre verificaciones consecutivas y registra el 404 como saturación pasajera, no como estado inválido. **Corrección (2026-10-02):** una versión anterior de este punto afirmaba que «`Todos` no existe en el catálogo XSD del SAT» y que phpcfdi omite el atributo. **Ambas cosas son falsas**: el XSD público (`SolicitaDescargaService.svc?xsd=xsd0`) declara `EstadoComprobante` como `xs:string` sin lista de valores, y phpcfdi envía `Todos` cuando no se filtra. Por eso la causa «`Todos` congela el batch» **no está demostrada**; es una hipótesis más. Se conservan las pruebas unitarias de `SatFirmaXmlTests`, que fijan la forma de la petición (CFDI siempre `Vigente`; Metadata omite el atributo salvo que se pida `Todos` o un estado explícito).
26. **«Token inválido» (CodEstatus 300) a mitad de una pasada larga** (2026-10-02). El token de Autenticación dura ~5 minutos y los bucles largos (hasta 36 tramos, barrido de 12 meses, decenas de verificaciones y descargas) lo reutilizaban sin mirar la hora; en la base de pruebas hubo 3 rechazos 300. Arreglo: `Cola/TokenSat.cs` envuelve el token y lo renueva solo cuando lleva 4 minutos (`AutoSolicitador` y `SolicitudWorker` lo piden antes de cada llamada). 2 pruebas con reloj y autenticador simulados.

## Confiabilidad y control (versión 2.3.0)

> **Principio de diseño (decisión del usuario, 2026-10-01): es una herramienta local.** Se instala y queda ahí: no hay panel central, no hay telemetría, no hay actualización remota y ninguna de estas funciones envía información a un tercero; lo único que sale del equipo son las llamadas al SAT. Los avisos son locales (pantalla, bitácora, Registro de eventos de Windows).

| Función | Dónde | Qué hace |
|---|---|---|
| **Salud** | menú «Salud», `--salud` | Semáforo por empresa: latido del servicio y de sus pasadas, último XML, huecos de cobertura (Recibidos/Emitidos), solicitudes atoradas, paquetes perdidos, rechazos del SAT, CFDI que Metadata reporta y no tenemos, estatus sin verificar en 48 h, XML que ya no existen en disco, CFDI sin llegar a Comercial, cancelaciones con documento y emisores 69-B. El servicio la evalúa cada hora y anota los problemas en la bitácora y en el Registro de eventos de Windows (origen «BrosLMV Descargas»). Tabla `ServicioEstado`. |
| **Conciliación mensual** | Salud › Conciliación mensual, `--conciliacion` | Por mes y dirección: lo que el SAT reporta (Metadata) contra los XML descargados; `Faltan = 0` significa que ningún CFDI vigente del SAT quedó sin su XML. Exporta CSV. |
| **Cancelaciones → Comercial** | automático; Salud › Cancelaciones con documento | Cuando el SAT cancela un CFDI ya sincronizado, se marca `docDocumentCFDiSAT.Status='Cancelado'` + `FechaCancelacion` (como lo hace Comercial). **Nunca se tocan los documentos**: si el CFDI estaba vinculado a uno, queda en `CfdiCancelacionComercial` para revisión humana. |
| **Lista 69-B (EFOS)** | Salud | Se guarda `ValidacionEFOS` de la consulta de estatus; avisa si un emisor de un CFDI recibido no es 200/201. |
| **Vínculos con Comercial** | Salud › Vínculos con Comercial, `--vinculos` | Solo lectura. CFDI vigentes sin documento con hasta 5 candidatos (total ±0.02, fecha ±45 días, módulo que acepta XML según `engModuleParameter`, primero el mismo RFC) y documentos vinculados con total distinto al del CFDI. No vincula nada: el vínculo lo hace la persona en Comercial. |
| **Respaldo cifrado** | botón «Respaldo…», `--exportar-respaldo` / `--importar-respaldo` | Exporta empresas (FIEL .cer/.key, contraseña, carpetas, conexión a Comercial) a un archivo AES-256-GCM con clave PBKDF2-SHA256 (600,000 iteraciones). Sirve para un servidor nuevo, porque las contraseñas guardadas usan DPAPI de la máquina. La contraseña de respaldo se pide en la consola o viene de `BROSLMV_RESPALDO_CLAVE`, nunca por argumento. Sin contraseña no hay forma de abrirlo. |
| **Pruebas automáticas** | `descargas-pruebas`, `dotnet test` | 34 pruebas xUnit: huecos de fechas (incluido el caso real del día 17 fallido y el 19 bueno), partición en meses, parser de Metadata, plantillas de nombre, cobertura/estatus/conciliación/cancelaciones/vínculos/respaldo contra bases desechables en SQL Server (`BrosLMV_SAT_Pruebas_<guid>`, se borran al terminar). `build\generar_exes_descargas.ps1` las corre primero y no genera el instalador si fallan. Una prueba avisa si no hay SQL Server (`BROSLMV_PRUEBAS_OMITIR_SQL=1` para omitirlas). |

**Recomendaciones de seguridad que no se automatizan** (dependen del equipo): restringir con permisos de Windows la carpeta de la FIEL y `C:\ProgramData\BrosLMV\Descargas`; guardar el archivo de respaldo y su contraseña en lugares distintos; el servicio corre como `LocalSystem` (cambiarlo a una cuenta de servicio dedicada exige credenciales del cliente y no se hace desde el instalador).

## 7. Historial de la interfaz de escritorio

La primera versión de `descargas-ui` usaba WebView2 con un panel HTML embebido (`Assets/panel.html`) — el usuario la rechazó explícitamente ("la interfaz está horrible") y pidió rediseño completo en WPF nativo, con el mismo lenguaje visual que el instalador ya pulido del addon (sidebar navy con gradiente, tarjetas blancas redondeadas, azul de acento `#2D6FE0`). Se eliminó por completo la dependencia de `Microsoft.Web.WebView2` y los archivos `ConfigWindow`/`PasswordWindow`/`panel.html` viejos.

Flujo actual:
1. Primer arranque → `ConexionWindow` (solo pide la cadena de conexión SQL) → se guarda en `config.json` junto al exe.
2. `MainWindow` conecta, asegura la BD (crea si falta) y el esquema, y **abre mostrando el listado de empresas** (tarjetas de resumen + `GridEmpresas`), con un ítem "📋 Bitácora" en el sidebar (**2026-08-14**) que abre `BitacoraWindow`.
3. "+ Agregar empresa" / botón "Editar" → `EmpresaWindow` (Nombre, RFC, examinar `.cer`/`.key`, contraseña de la FIEL) — valida la FIEL de verdad antes de guardar, cifra la contraseña con DPAPI. **Desde 2026-08-14** también sirve para **editar** una empresa ya creada (constructor con una `EmpresaFila` existente — RFC bloqueado, contraseña en blanco = "no cambiar"), y agrega 3 campos configurables por empresa: **carpeta base** de los XML (selector con `Microsoft.Win32.OpenFolderDialog`), **estructura de carpetas** (Todo en una sola carpeta / Por año / Por año y mes / Por año, tipo y mes) y **plantilla de nombre de archivo** (placeholders `{UUID} {Folio} {Serie} {RFCEmisor} {RFCReceptor} {NombreEmisor} {Fecha} {Total} {TipoComprobante}`) — pedido explícito del usuario: *"no se ni en que carpeta ni me deja escoger"*.
4. Doble clic en una empresa → panel de detalle: `GridSolicitudes` (cola) + `GridCfdi` (histórico), botones "Nueva solicitud" (abre `SolicitarWindow`, hace Autenticación + SolicitaDescarga reales) y "Revisar pendientes ahora" (corre una pasada de `SolicitudWorker` — verifica y descarga lo que ya esté listo).

### 7.1 Organización de archivos y bitácora (2026-08-14)

`descargas/Cola/OrganizadorArchivos.cs` decide dónde y cómo se guarda cada XML, usando la config de la `Empresa` que lo descargó (nunca una convención fija — el usuario explícitamente quiere control total, algunos clientes organizan por mes, otros — el usuario mismo — prefieren todo plano en una sola carpeta para pasarlo directo a Comercial Pro mientras no estén integrados):
- **Carpeta**: `Plana` (todo junto) / `Anio` / `AnioMes` / `AnioTipoMes` (`{Año}\{Recibidos|Emitidos}\{MM-NombreMes}`), calculada con la `FechaEmision` real del CFDI (no la fecha de descarga).
- **Nombre de archivo**: plantilla con placeholders, saneada contra caracteres inválidos; si dos CFDI generan el mismo nombre (plantilla ambigua sin `{UUID}`), se agrega un sufijo automático — nunca sobrescribe el XML de otro CFDI.
- `SolicitudWorker` invierte el orden de siempre: ahora **parsea el XML en memoria primero** (para tener `UUID`/`FechaEmision`/etc.) y **decide la ruta final después**, en vez de extraer a una carpeta fija por paquete y parsear después.
- **Importante**: esto solo aplica a descargas *nuevas*. Los XML ya guardados con la estructura vieja (`xml\<idPaquete>\...`) se quedan donde están — `RutaArchivoXml` en la BD sigue apuntando ahí y sigue funcionando, no se migran solos.

`descargas/Cola/Bitacora.cs` — antes todo salía por `Console.WriteLine`, que se pierde cuando el proceso corre en segundo plano vía Tarea Programada (`/RU SYSTEM`, sin consola visible). Ahora `Bitacora.Escribir`/`EscribirError` imprimen a consola (igual que antes, para uso interactivo) **y** agregan una línea con timestamp a un archivo mensual en `%LOCALAPPDATA%\BrosLMV\Descargas\logs\broslmv-YYYY-MM.log` — ubicación **fija**, no relativa a desde dónde corre el proceso. Usado en las rutas desatendidas: `SolicitudWorker`, `AutoTodasAsync`, `AutoSolicitarTodasAsync`, `VerificarEstatusAsync`. Visor dentro de la app: `BitacoraWindow` (selector de mes, botón "Abrir carpeta").

### 7.2 Rediseño de la interfaz (2026-11-30)

El dueño pidió quitar lo innecesario y lo que «parece hecho por IA». Se reorganizó solo la interfaz; no cambió la lógica de descarga ni del SAT.

- **Menú**: Inicio · Comprobantes · Descargas del SAT · Cargar a CONTPAQi · Reportes y, aparte, Ajustes. Al pie: empresa activa, vigencia de la e.firma y versión.
  Fondo plano del tema claro, sin secciones en mayúsculas.
- **Inicio** (antes Panel): franja de completitud (lo que el SAT reporta como vigente contra lo descargado), nuevos hoy, cancelados del mes, por cargar a CONTPAQi,
  lo último que llegó y el estado de la descarga automática. «Cargar XML o ZIP» y «Nueva descarga» abren directo su diálogo.
- **Comprobantes** (antes CFDI): buscador, recibidos/emitidos, mes y «Filtros» plegado; las acciones (copiar XML, Excel, crear documento en Comercial) aparecen con selección.
- **Descargas del SAT**: un año con sus 12 meses (verde completo, ámbar con faltantes, gris sin datos) y el detalle del mes. Absorbe Cobertura por año y Conciliación mensual.
- **Cargar a CONTPAQi**: una tarjeta por sistema (Comercial, Contabilidad/ADD, Premium) con una acción principal. Absorbe el Mapa de CFDI, Vínculos y Cancelaciones, y muestra los rechazados por el ADD.
- **Reportes**: un selector de reporte en lugar de pestañas; el Expediente, el Informe ejecutivo y los Indicadores fiscales son reportes del mismo selector.
- **Ajustes**: Empresas, Descarga automática, Salud, Actividad y Avanzado (base de datos, respaldo, indicadores propios y Terceros y cuentas).
- **Asistente de empresa**: tres pasos (e.firma, desde cuándo, conectar con CONTPAQi). La contabilidad se configura solo ahí.
- Limpieza general: colores solo desde `Estilos\Tokens.xaml`, sin gradientes ni sombras decorativas, sin emojis, textos en mayúsculas normales y sin jerga.

## 8. Uso del CLI (`descargas/Program.cs`)

```
dotnet run -- --cer <ruta.cer> --key <ruta.key> --password <contraseña> [--rfc <RFC>] [--conn <cadena SQL>] [--salida <archivo.xml>] [--autenticar] [--solicitar | --idsolicitud <id> | --idpaquete <id> [--salida-zip <archivo.zip>] | --auto]
   o: dotnet run -- --reparsear --conn <cadena SQL>
   o: dotnet run -- --auto-todas --conn <cadena SQL>
   o: dotnet run -- --verificar-estatus --conn <cadena SQL>
   o: dotnet run -- --auto-solicitar-todas --conn <cadena SQL>
```

- Sin flags: arma y firma el sobre de Autenticación, lo guarda en disco, lo verifica **localmente** (sin red).
- `--autenticar`: además lo manda de verdad a `Autenticacion.svc` del SAT (no gasta cupo diario).
- `--autenticar --solicitar`: además hace `SolicitaDescarga` real (Recibidos de ayer, rango de prueba fijo) — **sí gasta cupo diario**.
- `--autenticar --idsolicitud <id>`: consulta el estatus de una solicitud ya hecha — no gasta cupo diario.
- `--autenticar --idpaquete <id> [--salida-zip <archivo>]`: descarga el ZIP de un paquete ya listo — máximo 2 descargas, vive 72h.
- `--conn <cadena>`: además de imprimir en consola, persiste todo en la BD propia (crea el esquema si falta).
- `--auto --conn <cadena>`: una pasada del motor de cola (`SolicitudWorker`) para UNA FIEL (la de `--cer`/`--key`/`--password`) — revisa lo pendiente de esa empresa, verifica estatus y descarga lo listo. No requiere `--rfc` como filtro explícito (usa `RfcSolicitante`), pero solo tiene sentido con una sola empresa en la BD — con 2+ empresas, usar `--auto-todas`.
- `--reparsear --conn <cadena>` (2026-08-12): relee del disco los XML ya descargados y los vuelve a parsear con la versión actual de `CfdiXmlParser` — rellena campos que se agregaron **después** de la descarga original (p. ej. `TipoCambio`, `Retenciones`, el `Total` real de los CFDI tipo Pago). No toca la red, no requiere FIEL.
- `--auto-todas --conn <cadena>` (2026-08-13): como `--auto` pero para **todas las empresas activas del catálogo** en una sola corrida — no toma `--cer`/`--key`/`--password`, lee cada FIEL de la tabla `Empresa` y descifra su contraseña con DPAPI (mismo mecanismo que la UI). Pensado para **una sola** Tarea Programada de Windows que cubra todas las empresas sin guardar ninguna contraseña en texto plano en la definición de la tarea. No gasta cupo diario (solo verifica/descarga, nunca crea solicitudes nuevas). Protegido con `sp_getapplock` contra corridas traslapadas.
- `--auto-solicitar-todas --conn <cadena>` (2026-08-14): la ÚNICA pieza que **crea** `SolicitaDescarga` de forma automática — **sí gasta cupo diario real** (2 solicitudes por empresa por corrida: CFDI + Metadata del siguiente tramo pendiente). Calcula el rango pendiente con `BrosSatDb.ObtenerUltimaFechaCubierta` y lo parte con `SolicitudChunker.PartirEnMeses` (`descargas/Cola/SolicitudChunker.cs`, compartida con `SolicitarWindow` de la UI). Pensado para **una** Tarea Programada aparte, 1 vez al día — separada de `--auto-todas` porque tiene una regla de frecuencia totalmente distinta (gasta cupo vs. no gasta). Protegido con su propio `sp_getapplock`.
- `--verificar-estatus --conn <cadena>` (2026-08-14): refresca `EstatusSat` (Vigente/Cancelado) de **todos** los CFDI ya descargados contra el servicio público `ConsultaCFDIService.svc` del SAT (el mismo que valida el QR de cualquier factura) — no requiere FIEL ni token, no gasta cupo diario, se puede correr tan seguido como se quiera.

**Bug corregido (2026-08-13)**: `SolicitudWorker`/`ObtenerSolicitudesPendientes` no filtraban por RFC — con 2+ empresas en la BD, una pasada del worker podía intentar firmar la solicitud de la empresa B con la FIEL de la empresa A (el SAT la rechaza, porque la firma XML-DSig va atada al certificado de una sola empresa). Corregido con un parámetro `rfcFiltro` obligatorio en la práctica para `--auto-todas` y para el botón "Revisar pendientes ahora" de la UI (ya lo pasa, acotado a la empresa abierta).

## 9. Roadmap — pedido explícito por el usuario, no iniciado

En orden de dependencia lógica (no necesariamente de prioridad, pendiente de confirmar con el usuario al retomar):

1. ~~**Historial de CFDI**: filtro por Vigente/Cancelado, filtro por tipo de comprobante, buscador, forma de "limpiar" el historial.~~ **Hecho** (2026-08-12): `MainWindow` — buscador de texto libre (RFC, nombre, UUID, folio, serie, total, subtotal, fecha `YYYY-MM-DD`), combos Estatus/Tipo, checkbox "Mostrar archivados", botón Archivar/Desarchivar (`BrosSatDb.ArchivarCfdi`, columna `Archivado`, reversible, no borra fila ni XML). Historial ahora también muestra forma de pago, método de pago, moneda, tipo de cambio y UUID completo (`TipoCambio` es columna nueva, `CfdiXmlParser` ya la parsea).
2. ~~**Cola de solicitudes**: pestañas por estatus.~~ **Hecho** (2026-08-12): 4 pestañas (Todas/Pendientes/Terminadas/Rechazadas-Error) como `RadioButton` con look de tab (`GroupName`, mutuamente excluyentes), filtrado en memoria sobre el `TOP 50` ya cargado — no hace falta ida y vuelta a SQL por pestaña dado el tamaño del dataset por empresa.
3. ~~**Detalle de un XML**: doble clic abre ventana con contenido completo.~~ **Hecho** (2026-08-12, ampliado 2026-08-14): `CfdiDetalleWindow` — todos los campos (incluye Subtotal/Descuento/Impuestos/Retenciones/Total/Moneda/TipoCambio/UsoCFDI), **partidas** (`GridConceptos` — `CfdiXmlParser` ahora parsea `Conceptos`, antes no se guardaban aunque la tabla `CfdiConcepto` ya existía), botón para abrir la carpeta del XML en el Explorador, y ya lee `CfdiVinculo` (solo lectura — dice "Sin vincular" mientras el punto 4 no exista, la tabla sigue sin nada que le escriba).
4. **Asociar a empresa de Comercial Pro**: la pieza grande que falta — decidir cómo un usuario ve "este proveedor no me ha facturado" o vincula un XML a un documento de Comercial. Es integración de verdad entre dos motores/bases distintas (`CfdiVinculo.DocumentID` es hoy una referencia lógica sin FK real), vale la pena planearla aparte antes de construir.
5. **Menú de reportes**: una vez sólidos los puntos 1-4, decidir qué reportes reales hacen falta (dependen de qué tan resuelto esté el vínculo del punto 4).
6. **Descarga programada automática** (pedido explícito 2026-08-12: *"que cada cierto tiempo, el menor posible sin tener problemas con el SAT, esté descargando cfdi y metadatos para actualizar"*). Separado en 3 piezas con reglas de frecuencia MUY distintas porque el SAT las trata distinto (ver sección 3):
   - ~~**Verificar + descargar lo ya solicitado**~~ **Hecho** (2026-08-13): `--auto-todas --conn <cadena>` (sección 8) — lee el catálogo `Empresa`, descifra cada FIEL con DPAPI, corre `SolicitudWorker` por empresa (acotado por RFC, ver el bug corregido en la sección 8). `VerificaSolicitud` **no gasta cupo diario** — seguro para correr frecuente (ej. cada 5-15 min).
   - ~~**Crear solicitudes nuevas**~~ **Hecho** (2026-08-14): `--auto-solicitar-todas --conn <cadena>` — la ÚNICA pieza que crea `SolicitaDescarga` de forma automática, **sí gasta cupo diario real**. Calcula qué tan atrasada está cada empresa con `BrosSatDb.ObtenerUltimaFechaCubierta` (un rango solo cuenta como cubierto si `Estatus='Terminada'` Y ningún paquete se quedó con error sin resolver — Rechazada/Error/Vencida/Terminada-con-error nunca cuentan, así que la siguiente corrida los vuelve a pedir solos, sin contador de reintentos aparte) y pide **solo el primer tramo pendiente** vía `SolicitudChunker.PartirEnMeses` (`descargas/Cola/SolicitudChunker.cs`, compartida con la UI) — acota el gasto a **2 solicitudes por empresa por corrida** (CFDI + Metadata juntos, decisión del usuario 2026-08-14) sin importar qué tan atrasada esté; si hay meses de hueco, se pone al día gradualmente en corridas sucesivas en vez de gastar todo el cupo de un jalón. Protegido con `sp_getapplock` (recurso `BrosLMV_AutoSolicitarTodas`) para que dos corridas no se traslapen si la Tarea Programada dispara antes de que termine la anterior — `--auto-todas` tiene su propio candado independiente (`BrosLMV_AutoTodas`), así que ambos modos pueden correr al mismo tiempo sin pisarse.
   - ~~**Actualizar metadatos de CFDI ya descargados** (refrescar `EstatusSat` Vigente→Cancelado).~~ **Hecho** (2026-08-14): `SatSoapClient.ConsultarEstatusCfdiAsync` — el mismo servicio **público** que valida el QR impreso en cualquier factura (`ConsultaCFDIService.svc`, host `consultaqr.facturaelectronica.sat.gob.mx`, **sin FIEL, sin token, sin cupo**), confirmado contra el WSDL en vivo (`?wsdl`, `?xsd=xsd0`, `?xsd=xsd2`) antes de codificar. Operación `Consulta` con un solo parámetro `expresionImpresa` (formato `?re=RFCEmisor&rr=RFCReceptor&tt=Total&id=UUID`), respuesta `Estado`/`EsCancelable`/`EstatusCancelacion`/`CodigoEstatus`/`ValidacionEFOS`. Botón "Verificar estatus" en `CfdiDetalleWindow` (uno a la vez) y `--verificar-estatus --conn <cadena>` en el CLI (masivo, para Tarea Programada). **Trampa real encontrada al probar**: el `tt` debe ser el `Total` **original** que el SAT timbró, no el que `CfdiRecibido.Total` guarda para mostrar en pantalla — para CFDI tipo Pago ese original siempre es `0` (el monto real está en el complemento, ver bug #15); usar el Total "corregido" ahí regresa `No Encontrado` falso. Corregido con `BrosSatDb.TotalParaVerificarEstatus`.
   - **Hallazgo real al probar `--auto-todas` en producción (2026-08-13)**: ver bug #16 en la sección 6 — un paquete de 1332 CFDIs agotó sus 2 descargas permitidas con contenido vacío (`CodEstatus=5008`). Reintentado después con un rango similar (7+ meses) y **sí funcionó** (1340 CFDIs descargados sin problema) — parece haber sido algo puntual del SAT en ese momento, no un límite duro de tamaño de paquete. Aun así, `SolicitudChunker` parte en meses por seguridad: es la práctica que usan también apps comerciales de descarga SAT (confirmado por el usuario, "ahí sí puedo descargar de todo el año").
   - **Descartado explícitamente** (2026-08-14): automatizar el límite de ~500-2000 descargas/día del **portal web del SAT** (login con FIEL/CIEC, descarga manual factura por factura desde su página) — es un mecanismo totalmente distinto (requeriría automatizar un navegador con las credenciales del usuario iniciando sesión en el sitio del SAT), contrario a la decisión de diseño ya tomada desde el inicio del proyecto de usar solo el API SOAP oficial, no scraping.

**Cadencia recomendada — 3 Tareas Programadas de Windows separadas** (paso manual del usuario — cambiar la configuración del Programador de Tareas no es algo que se automatice desde aquí):

| Tarea | Comando | Frecuencia | ¿Gasta cupo? |
|---|---|---|---|
| Verificar + descargar | `--auto-todas --conn <cadena>` | Cada 10-15 min | No |
| **Solicitar nuevos periodos** | `--auto-solicitar-todas --conn <cadena>` | 1 vez al día (ej. 6am) | **Sí** — 2 por empresa |
| Verificar estatus (Vigente/Cancelado) | `--verificar-estatus --conn <cadena>` | 1 vez al día (opcional) | No |

```
schtasks /Create /TN "BrosLMV Descargas SAT" /TR "\"C:\ruta\a\BrosLMV.Descargas.exe\" --auto-todas --conn \"Server=localhost\compac;Database=BrosLMV_SAT;Trusted_Connection=True;TrustServerCertificate=True;\"" /SC MINUTE /MO 10 /RU SYSTEM

schtasks /Create /TN "BrosLMV Solicitar SAT" /TR "\"C:\ruta\a\BrosLMV.Descargas.exe\" --auto-solicitar-todas --conn \"Server=localhost\compac;Database=BrosLMV_SAT;Trusted_Connection=True;TrustServerCertificate=True;\"" /SC DAILY /ST 06:00 /RU SYSTEM

schtasks /Create /TN "BrosLMV Verificar Estatus SAT" /TR "\"C:\ruta\a\BrosLMV.Descargas.exe\" --verificar-estatus --conn \"Server=localhost\compac;Database=BrosLMV_SAT;Trusted_Connection=True;TrustServerCertificate=True;\"" /SC DAILY /ST 07:00 /RU SYSTEM
```
Ajustar la ruta del `.exe` publicado (`dotnet publish`). `/RU SYSTEM` evita que dependa de una sesión de usuario abierta. La tarea de "Solicitar nuevos periodos" es la única que consume cupo diario real — si se necesita apagar temporalmente sin tocar las otras dos, basta con deshabilitar solo esa tarea desde el Programador de Tareas.

Gaps técnicos conocidos, no pedidos aún por el usuario pero reales:
- ~~CLI sin usar el catálogo `Empresa`/DPAPI~~ **Resuelto** (2026-08-13): `--auto-todas` (sección 8).
- No hay empaquetado/instalador separado para `BrosLMV.Descargas`/`BrosLMV.DescargasUI` (hoy se corren desde el repo/build local, no desde un instalador distribuible) — bloquea usar la Tarea Programada de forma limpia (`schtasks` de arriba asume una ruta de `.exe` publicado que todavía no existe).

## 10. Cómo seguir probando sin gastar cupo real

Patrón ya usado y que vale la pena repetir: harnesses desechables en `descargas/_prueba_dummy/<Nombre>/` que enlazan los `.cs` reales, corridos contra bases de SQL Server desechables (`sqlcmd ... CREATE DATABASE BrosLMV_..._Prueba*`), para validar hashing, esquema/constraints, ida-y-vuelta de DPAPI, y CRUD de empresas **antes** de tocar la UI real o gastar cupo del SAT. Los datos reales de prueba (FIEL, XML descargados, ZIPs) ya están excluidos en `.gitignore` (líneas 15-23): `_pruebas_fiel/`, `FIEL_2022/`, `*.cer`, `*.key`, `*.zip`, `sobre_firmado.xml`, `xml/`, y las carpetas con nombre de GUID que crea la descarga real.
