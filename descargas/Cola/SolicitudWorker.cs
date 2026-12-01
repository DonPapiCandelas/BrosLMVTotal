// BrosLMV - Botones personalizados para CONTPAQi Comercial PRO
// Copyright (C) 2026 Cristofer Candelas Garcia
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program.  If not, see <https://www.gnu.org/licenses/>.

// SolicitudWorker.cs -- una PASADA del motor de cola: revisa las solicitudes pendientes en la
// BD propia, pregunta su estatus al SAT (no gasta cupo diario), y descarga los paquetes que ya
// esten listos (esto SI tiene limite: 2 descargas por paquete, 72h de vida).
//
// Pensado para correr desde una Tarea Programada de Windows cada N minutos -- una pasada
// deliberadamente corta (autentica UNA vez al inicio, el token dura ~5 min, suficiente para
// procesar las solicitudes pendientes de una corrida tipica). NO crea solicitudes nuevas -- eso
// lo hace --auto-solicitar-todas (Program.cs), con su propia regla de frecuencia (SI gasta cupo).

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using BrosLMV.Descargas.Datos;
using BrosLMV.Descargas.Sat;
using Microsoft.Data.SqlClient;

namespace BrosLMV.Descargas.Cola
{
    internal static class SolicitudWorker
    {
        // rfcFiltro debe pasarse siempre que pueda haber mas de una empresa en la BD -- ver el
        // comentario en BrosSatDb.ObtenerSolicitudesPendientes: la firma va atada a la FIEL de
        // UNA empresa, y el SAT rechaza la llamada si se usa para el RFC de otra.
        //
        // carpetaXml/estructuraCarpetas/plantillaNombreArchivo vienen de Empresa (ver
        // OrganizadorArchivos.cs) -- pedido explicito del usuario 2026-08-14, antes estaba fijo a
        // una carpeta "xml" relativa sin poder elegir donde ni como se organizaban los archivos.
        //
        // comercialCarpetaXmlRecibidos/Emitidos: pedido explicito del usuario 2026-08-18 -- copia
        // PLANA (sin subcarpetas) del XML hacia la carpeta que Comercial Pro usa para su propio
        // boton nativo "Importar" (Opciones > CFDI). NULL/vacio = no copiar (paso opcional, ver
        // material interno, Opcion A). Nunca se toca la subcarpeta
        // "Procesado" de Comercial -- eso es "importar" de verdad, un paso posterior y distinto.
        public static async Task EjecutarPasadaAsync(SqlConnection conn, X509Certificate2 cert, RSA llave,
            string carpetaXml, string estructuraCarpetas, string plantillaNombreArchivo, string rfcFiltro = null,
            string comercialCarpetaXmlRecibidos = null, string comercialCarpetaXmlEmitidos = null,
            string comercialConexionSql = null)
        {
            var pendientes = BrosSatDb.ObtenerSolicitudesPendientes(conn, rfcFiltro);
            if (pendientes.Count == 0)
            {
                Bitacora.Escribir("Nada pendiente.");
                return;
            }
            Bitacora.Escribir(pendientes.Count + " solicitud(es) pendiente(s).");

            var auth = await SatSoapClient.AutenticarAsync(cert, llave);
            if (!auth.Exito)
            {
                Bitacora.EscribirError("ERROR de Autenticacion, se aborta la pasada: " + auth.Error);
                return;
            }
            var tok = TokenSat.Para(cert, llave, auth.Token); // el token dura ~5 min: se renueva solo pasados 4

            for (int i = 0; i < pendientes.Count; i++)
            {
                var s = pendientes[i];
                try
                {
                    if (i > 0)
                    {
                        // Pausa anti-throttling para no saturar el WAF de CloudA del SAT ni causar errores 404 por ráfaga
                        await Task.Delay(2000).ConfigureAwait(false);
                    }
                    await ProcesarUnaAsync(conn, cert, llave, tok, s, carpetaXml, estructuraCarpetas, plantillaNombreArchivo,
                        comercialCarpetaXmlRecibidos, comercialCarpetaXmlEmitidos, comercialConexionSql);
                }
                catch (Exception ex)
                {
                    // Una solicitud con problemas no debe tumbar la pasada completa -- se
                    // reintenta sola en la siguiente corrida programada.
                    Bitacora.EscribirError("ERROR procesando " + s.IdSolicitud + ": " + ex.Message);
                }
            }
        }

        private static async Task ProcesarUnaAsync(SqlConnection conn, X509Certificate2 cert, RSA llave, TokenSat tok,
            SolicitudPendiente s, string carpetaXml, string estructuraCarpetas, string plantillaNombreArchivo,
            string comercialCarpetaXmlRecibidos, string comercialCarpetaXmlEmitidos, string comercialConexionSql)
        {
            if (s.Estatus == "Aceptada" || s.Estatus == "EnProceso")
            {
                var verif = await SatSoapClient.VerificarSolicitudAsync(cert, llave, await tok.ObtenerAsync(), s.IdSolicitud, s.RfcSolicitante);
                if (!verif.Exito)
                {
                    Bitacora.EscribirError("  " + s.IdSolicitud + ": ERROR VerificaSolicitud: " + verif.Error);
                    return;
                }

                string[] nombresEstado = { "", "Aceptada", "EnProceso", "Terminada", "Error", "Rechazada", "Vencida" };
                if (!(int.TryParse(verif.EstadoSolicitud, out var n) && n >= 1 && n <= 6))
                {
                    // El SAT contesto sin un EstadoSolicitud valido (p. ej. 0). Antes ese valor se
                    // guardaba tal cual como Estatus "0": la solicitud salia de la lista de pendientes
                    // y NUNCA se volvia a verificar, aunque el SAT la terminara minutos despues (asi se
                    // perdieron las 20 de Metadata y 6 de CFDI de este equipo). Ahora se conserva el
                    // estatus, se anota lo que dijo el SAT y se reintenta en la siguiente pasada.
                    BrosSatDb.RegistrarVerificacionSinEstado(conn, s.IdSolicitud, verif.CodEstatus, verif.Mensaje);
                    if (verif.CodEstatus == "404")
                    {
                        Bitacora.Escribir("  " + s.IdSolicitud + ": SAT ocupado o intermitente (CodEstatus='404' Mensaje='" + verif.Mensaje + "') -- se mantiene en cola para reintento.");
                    }
                    else
                    {
                        Bitacora.Escribir("  " + s.IdSolicitud + ": el SAT no dio un estado valido (EstadoSolicitud='" + verif.EstadoSolicitud +
                            "' CodEstatus='" + verif.CodEstatus + "' CodigoEstadoSolicitud='" + verif.CodigoEstadoSolicitud + "' Mensaje='" + verif.Mensaje + "') -- se vuelve a verificar en la siguiente pasada.");
                    }
                    return;
                }
                string estadoTexto = nombresEstado[n];
                int? numeroCfdis = int.TryParse(verif.NumeroCFDIs, out var nc) ? nc : (int?)null;
                BrosSatDb.ActualizarEstatusSolicitud(conn, s.IdSolicitud, estadoTexto, numeroCfdis);
                Bitacora.Escribir("  " + s.IdSolicitud + ": " + estadoTexto + " (" + numeroCfdis + " CFDI)");

                if (verif.IdsPaquetes.Count > 0)
                    BrosSatDb.RegistrarPaquetesDetectados(conn, s.IdSolicitud, verif.IdsPaquetes);
            }


            var pendientesDescarga = BrosSatDb.ObtenerPaquetesSinDescargar(conn, s.IdSolicitud);
            foreach (var idPaquete in pendientesDescarga)
            {
                bool esMetadata = string.Equals(s.TipoSolicitud, "Metadata", StringComparison.OrdinalIgnoreCase);
                string rutaZipLocal = RutaPaqueteLocal(carpetaXml, idPaquete);
                var (procPendiente, procIntentos, vecesDescargado) = BrosSatDb.ObtenerProcesoPaquete(conn, s.IdSolicitud, idPaquete);

                // Reproceso: el SAT ya entrego este paquete (gasto una de sus 2 descargas) pero algun XML no se pudo guardar por un
                // fallo NUESTRO. Se vuelve a procesar el ZIP que quedo guardado en disco, SIN pedirselo otra vez al SAT.
                byte[] bytes = null;
                bool reproceso = false;
                if (procPendiente)
                {
                    try { if (File.Exists(rutaZipLocal)) { bytes = File.ReadAllBytes(rutaZipLocal); reproceso = true; } }
                    catch (Exception ex) { Bitacora.EscribirError("  " + idPaquete + ": no se pudo leer el ZIP guardado (" + ex.Message + ")."); }
                    if (!reproceso)
                    {
                        // El ZIP guardado se perdio: solo queda pedirlo al SAT mientras le queden descargas.
                        BrosSatDb.MarcarPaqueteParaRedescarga(conn, s.IdSolicitud, idPaquete, "El ZIP guardado se perdio; se vuelve a pedir al SAT.");
                        if (vecesDescargado >= 2)
                        {
                            Bitacora.EscribirError("  " + idPaquete + ": el ZIP guardado se perdio y el SAT ya no permite otra descarga; el rango se vuelve a solicitar.");
                            continue;
                        }
                    }
                }

                if (!reproceso)
                {
                    var desc = await SatSoapClient.DescargarAsync(cert, llave, await tok.ObtenerAsync(), idPaquete, s.RfcSolicitante);
                    if (!desc.Exito)
                    {
                        Bitacora.EscribirError("  " + idPaquete + ": ERROR Descarga: " + desc.Error);
                        // Solo se registra el intento (VecesDescargado++) si el SAT de verdad
                        // respondio -- eso es lo que hasta ahora se ha confirmado que cuenta contra
                        // el limite de 2 descargas del paquete (ver CodEstatus=5008 en la sec. 6 de
                        // DOCUMENTACION.md). Un error de red/HTTP antes de eso no deberia "gastar" un
                        // intento en la UI, y menos dejar la solicitud viendose "Terminada" sin avisar
                        // que la descarga en si fallo.
                        if (desc.RespuestaSatRecibida)
                            BrosSatDb.RegistrarPaquete(conn, s.IdSolicitud, idPaquete, error: desc.Error);
                        continue; // se reintenta en la siguiente pasada mientras queden intentos -- OJO con el limite de 2 descargas
                    }
                    bytes = desc.PaqueteZip;
                }

                // Copia del paquete en disco ANTES de procesarlo: si algo falla despues, se reprocesa de aqui y no se pierde nada.
                bool copiaLocal = reproceso;
                if (!reproceso)
                {
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(rutaZipLocal));
                        File.WriteAllBytes(rutaZipLocal, bytes);
                        copiaLocal = true;
                    }
                    catch (Exception ex) { Bitacora.EscribirError("  " + idPaquete + ": no se pudo guardar una copia del paquete en disco (" + ex.Message + ")."); }
                }
                if (reproceso) Bitacora.Escribir("  " + idPaquete + ": reprocesando el ZIP guardado (intento " + (procIntentos + 1) + "), sin volver a pedirlo al SAT.");

                var res = await ProcesarPaqueteAsync(conn, bytes, idPaquete, s, esMetadata, carpetaXml, estructuraCarpetas, plantillaNombreArchivo,
                    comercialCarpetaXmlRecibidos, comercialCarpetaXmlEmitidos, comercialConexionSql, reproceso);

                if (res.ErrorZip != null)
                {
                    // El SAT ya sirvio los bytes (Exito=true) -- si no abren como ZIP, de todos
                    // modos hay que registrar el intento porque del lado del SAT ya se conto
                    // como una de las 2 descargas permitidas del paquete. Se guardan los bytes
                    // crudos para poder inspeccionar que llego realmente, en vez de perder la
                    // evidencia y solo reintentar a ciegas la siguiente pasada.
                    string carpetaError = Path.Combine(string.IsNullOrWhiteSpace(carpetaXml) ? "xml" : carpetaXml, "_errores");
                    string rutaCruda = Path.Combine(carpetaError, idPaquete.Replace(":", "_") + "_crudo_no_es_zip.bin");
                    try { Directory.CreateDirectory(carpetaError); File.WriteAllBytes(rutaCruda, bytes); } catch { }
                    Bitacora.EscribirError("  " + idPaquete + ": el SAT respondio Exito pero el contenido no abre como ZIP (" + res.ErrorZip + "). Bytes crudos guardados en " + rutaCruda + " para revisar.");
                    if (reproceso) BrosSatDb.MarcarPaqueteParaRedescarga(conn, s.IdSolicitud, idPaquete, "El contenido no abre como ZIP (" + res.ErrorZip + ").");
                    else BrosSatDb.RegistrarPaquete(conn, s.IdSolicitud, idPaquete, error: "El contenido no abre como ZIP (" + res.ErrorZip + ").");
                    continue;
                }

                if (res.Fallos.Count == 0)
                {
                    if (reproceso) BrosSatDb.MarcarProcesoPaquete(conn, s.IdSolicitud, idPaquete, pendiente: false, error: null, sumarIntento: false);
                    else BrosSatDb.RegistrarPaquete(conn, s.IdSolicitud, idPaquete, error: null);
                    if (copiaLocal) { try { File.Delete(rutaZipLocal); } catch { } }
                    Bitacora.Escribir("  " + idPaquete + ": " + (reproceso ? "reprocesado" : "descargado") + ", " + res.Nuevos + " CFDI nuevos guardados.");
                    if (reproceso) Bitacora.Escribir("  " + idPaquete + ": quedaron guardados todos los XML que habian fallado.");
                    AnotarFaltantesRecuperados(conn, s, res);
                    continue;
                }

                // Hubo XML que NO se pudieron guardar: nunca se da el paquete por bueno.
                string detalle = res.Fallos.Count + " XML sin guardar: " + string.Join("; ", res.Fallos.Take(5)) + (res.Fallos.Count > 5 ? "; ..." : "");
                Bitacora.EscribirError("  " + idPaquete + ": " + detalle);
                foreach (var f in res.Fallos) Bitacora.EscribirError("    Fallo: " + f);
                if (copiaLocal)
                {
                    // El SAT ya entrego el paquete: la descarga se cuenta (una sola vez) y NO se marca como error de descarga,
                    // para no gastar su segundo intento; se reprocesa el ZIP guardado en la siguiente pasada.
                    if (!reproceso) BrosSatDb.RegistrarPaquete(conn, s.IdSolicitud, idPaquete, error: null);
                    bool abandonar = reproceso && procIntentos + 1 >= MaxIntentosProceso;
                    BrosSatDb.MarcarProcesoPaquete(conn, s.IdSolicitud, idPaquete, pendiente: !abandonar, error: detalle, sumarIntento: true);
                    if (abandonar)
                        Bitacora.EscribirError("  " + idPaquete + ": " + MaxIntentosProceso + " intentos sin poder guardar todo; se deja de reprocesar, el rango se vuelve a solicitar. El ZIP queda en " + rutaZipLocal + ".");
                }
                else
                {
                    // Sin copia en disco no se puede reprocesar: se marca como error de descarga para que se pida otra vez al SAT mientras le quede una descarga.
                    BrosSatDb.RegistrarPaquete(conn, s.IdSolicitud, idPaquete, error: detalle);
                }
                AnotarFaltantesRecuperados(conn, s, res);
            }
        }

        // Cuantas veces se reintenta procesar un paquete cuyos XML no se pudieron guardar antes de darlo por perdido (y volver a pedir el rango).
        private const int MaxIntentosProceso = 6;

        // Carpeta donde se guarda el ZIP tal como lo entrego el SAT mientras se procesa (se borra al terminar bien).
        internal static string RutaPaqueteLocal(string carpetaXml, string idPaquete) =>
            Path.Combine(string.IsNullOrWhiteSpace(carpetaXml) ? "xml" : carpetaXml, "_paquetes", idPaquete.Replace(":", "_") + ".zip");

        internal sealed class ResultadoProcesoPaquete
        {
            public int Nuevos;
            public string ErrorZip;                         // el contenido no abre como ZIP (falla del SAT, no nuestra)
            public List<string> Fallos = new List<string>(); // XML/registros que no se pudieron guardar (falla nuestra): "archivo (UUID): motivo"
            public List<Guid> UuidsNuevos = new List<Guid>();
        }

        // Cuando una solicitud de "Faltantes" (CFDI vigentes que el SAT reporta en Metadata y no teniamos) trae XML nuevos se anota
        // cuales llegaron, para poder comprobar que el hueco se cerro.
        private static void AnotarFaltantesRecuperados(SqlConnection conn, SolicitudPendiente s, ResultadoProcesoPaquete res)
        {
            if (!string.Equals(s.Origen, "Faltantes", StringComparison.OrdinalIgnoreCase) || res.UuidsNuevos.Count == 0) return;
            try
            {
                int enMetadata = BrosSatDb.ContarUuidsEnMetadataVigente(conn, res.UuidsNuevos);
                Bitacora.Escribir("    Faltantes recuperados: llegaron " + res.UuidsNuevos.Count + " CFDI que no teniamos (" + enMetadata + " figuraban como vigentes en Metadata): " +
                    string.Join(", ", res.UuidsNuevos.Take(10).Select(u => u.ToString().ToUpperInvariant())) + (res.UuidsNuevos.Count > 10 ? ", ..." : "") + ".");
            }
            catch (Exception ex) { Bitacora.EscribirError("    No se pudo anotar los faltantes recuperados: " + ex.Message); }
        }

        // Procesa un ZIP del SAT (guardar XML en disco y en la base, o incorporar Metadata). Cada XML / registro va en su propio
        // try: un fallo se anota en Fallos (con archivo y UUID) y NO detiene a los demas ni se confunde con un ZIP danado.
        // reproceso=true: el paquete ya se habia procesado en parte; los pasos de base se repiten completos (son idempotentes).
        internal static async Task<ResultadoProcesoPaquete> ProcesarPaqueteAsync(SqlConnection conn, byte[] bytes, string idPaquete, SolicitudPendiente s,
            bool esMetadata, string carpetaXml, string estructuraCarpetas, string plantillaNombreArchivo,
            string comercialCarpetaXmlRecibidos, string comercialCarpetaXmlEmitidos, string comercialConexionSql, bool reproceso)
        {
            var res = new ResultadoProcesoPaquete();
            ZipArchive zip;
            try { zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read); }
            catch (Exception exZip) { res.ErrorZip = exZip.Message; return res; }

            using (zip)
            {
                if (esMetadata)
                {
                    // Metadata llega como TXT delimitado por ~ (no como XML). Además de
                    // conservar el archivo original, incorporamos sus registros al
                    // catálogo propio: ahí vive el estado cancelado que los XML vigentes no
                    // pueden reportar.
                    string carpetaMetadata = Path.Combine(string.IsNullOrWhiteSpace(carpetaXml) ? "xml" : carpetaXml, "_metadata", idPaquete.Replace(":", "_"));
                    foreach (var entrada in zip.Entries)
                    {
                        if (string.IsNullOrEmpty(entrada.Name)) continue;
                        string textoMetadata;
                        string rutaTxt = Path.Combine(carpetaMetadata, entrada.Name);
                        try
                        {
                            Directory.CreateDirectory(carpetaMetadata);
                            entrada.ExtractToFile(rutaTxt, overwrite: true);
                            using (var lector = new StreamReader(rutaTxt)) textoMetadata = lector.ReadToEnd();
                        }
                        catch (Exception ex) { res.Fallos.Add(entrada.Name + ": " + ex.Message); continue; }

                        int registros = 0, fallidos = 0;
                        foreach (var metadata in CfdiMetadataParser.Parsear(textoMetadata))
                        {
                            // Un error de SQL en UN registro no tira el paquete ni se reporta como "no abre como ZIP".
                            try { BrosSatDb.GuardarMetadata(conn, metadata, s.Tipo, s.IdSolicitud); registros++; }
                            catch (Exception ex)
                            {
                                fallidos++;
                                if (res.Fallos.Count < 50) res.Fallos.Add(entrada.Name + " (" + metadata.UUID + "): " + ex.Message);
                            }
                        }
                        res.Nuevos += registros;
                        Bitacora.Escribir("    Metadata guardada: " + rutaTxt);
                        Bitacora.Escribir("    " + registros + " registro(s) de metadata incorporados" + (fallidos > 0 ? ", " + fallidos + " con error." : "."));
                    }
                    return res;
                }

                foreach (var entrada in zip.Entries)
                {
                    if (!entrada.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) continue;
                    string uuidTxt = null;
                    try
                    {
                        string contenidoXml;
                        using (var streamEntrada = entrada.Open())
                        using (var lector = new StreamReader(streamEntrada))
                            contenidoXml = lector.ReadToEnd();

                        // Parsear PRIMERO -- la ruta final depende de datos del propio
                        // CFDI (UUID/Fecha/Folio/etc, ver OrganizadorArchivos), no del
                        // nombre que trae el ZIP del SAT.
                        var parseado = CfdiXmlParser.Parsear(contenidoXml);
                        uuidTxt = parseado.UUID.ToString().ToUpperInvariant();

                        // Si la base ya conoce este UUID y su archivo existe, no se escribe nada (antes cada traslape de rangos dejaba
                        // un duplicado con sufijo). Si el archivo no esta, se rehace y se corrige la ruta.
                        var (existiaEnBase, rutaConocida) = BrosSatDb.ObtenerRutaXml(conn, parseado.UUID);
                        bool archivoYaOk = existiaEnBase && !string.IsNullOrEmpty(rutaConocida) && File.Exists(rutaConocida);
                        string rutaXml;
                        if (archivoYaOk) rutaXml = rutaConocida;
                        else
                        {
                            string carpetaDestino = OrganizadorArchivos.ResolverCarpeta(carpetaXml, estructuraCarpetas, s.Tipo, parseado.FechaEmision);
                            Directory.CreateDirectory(carpetaDestino);
                            rutaXml = OrganizadorArchivos.ResolverRutaArchivo(carpetaDestino, plantillaNombreArchivo, parseado, contenidoXml);
                            File.WriteAllText(rutaXml, contenidoXml);
                        }

                        bool copiadoComercial = false;
                        if (!string.IsNullOrWhiteSpace(comercialConexionSql))
                        {
                            // Automatiza el equivalente al boton nativo "Importar" de Comercial
                            // -- pedido explicito del usuario 2026-08-18: "configurar que se
                            // carguen los emitidos, porque esos los tuve que cargar
                            // manualmente". Escribe directo en docDocumentCFDiSAT/
                            // docDocumentItemCFDiSAT (solo staging, NO crea documentos ni
                            // polizas -- ver ComercialImportador.cs). Deliberadamente NO se
                            // copia tambien el archivo a XMLRecibidos/XMLEmitidos en este
                            // caso: si el usuario despues le da "Importar" a mano sobre ese
                            // mismo archivo, Comercial podria insertar una fila duplicada (no
                            // hay UNIQUE constraint real sobre UUID en su tabla) -- mejor no
                            // dejar nada ahi que invite a reimportar lo que ya se importo solo.
                            // Un problema con Comercial (conexion ilegible, servidor caido) NUNCA debe tumbar el guardado del CFDI: se
                            // anota como "no se importo" y sigue; el XML ya quedo en disco y en la base de Descargas.
                            ResultadoImportComercial resultadoImport; string errorImport;
                            try
                            {
                                (resultadoImport, errorImport) = await ComercialImportador.ImportarAsync(
                                    DpapiHelper.DescifrarConexionSql(comercialConexionSql), contenidoXml, s.RfcSolicitante,
                                    comercialCarpetaXmlRecibidos, comercialCarpetaXmlEmitidos);
                            }
                            catch (Exception exCom) { resultadoImport = ResultadoImportComercial.Error; errorImport = exCom.Message; }
                            if (resultadoImport == ResultadoImportComercial.Error)
                                Bitacora.EscribirError("    No se pudo importar " + parseado.UUID + " a la base de Comercial: " + errorImport);
                            else
                                copiadoComercial = true; // Insertado o YaExistia -- en ambos casos ya esta en Comercial.
                        }
                        else
                        {
                            string carpetaComercial = s.Tipo == "Emitidos" ? comercialCarpetaXmlEmitidos : comercialCarpetaXmlRecibidos;
                            if (!string.IsNullOrWhiteSpace(carpetaComercial))
                            {
                                try
                                {
                                    Directory.CreateDirectory(carpetaComercial);
                                    string rutaComercial = Path.Combine(carpetaComercial, parseado.UUID + ".xml");
                                    File.WriteAllText(rutaComercial, contenidoXml);
                                    copiadoComercial = true;
                                }
                                catch (Exception exComercial)
                                {
                                    // No debe tumbar el guardado propio del CFDI -- la copia hacia
                                    // Comercial es un paso adicional opcional, no la fuente de verdad.
                                    Bitacora.EscribirError("    No se pudo copiar " + parseado.UUID + " a la carpeta de Comercial (" + carpetaComercial + "): " + exComercial.Message);
                                }
                            }
                        }

                        int cfdiId = BrosSatDb.GuardarCfdiRecibido(conn, parseado, Path.GetFullPath(rutaXml), out bool esNuevo);
                        if (!esNuevo && existiaEnBase && !archivoYaOk) BrosSatDb.ActualizarRutaXml(conn, parseado.UUID, Path.GetFullPath(rutaXml));
                        // Si un intento anterior se cayo a medias (la fila ya existia pero faltaban conceptos/relaciones/pagos), en un
                        // reproceso se completan: los tres pasos son idempotentes.
                        if (esNuevo || reproceso)
                        {
                            BrosSatDb.GuardarRelaciones(conn, parseado);
                            BrosSatDb.GuardarConceptos(conn, cfdiId, parseado.Conceptos);
                            BrosSatDb.GuardarPagosDocumentos(conn, cfdiId, parseado.PagosDocumentos);
                        }
                        if (esNuevo) { res.Nuevos++; res.UuidsNuevos.Add(parseado.UUID); }
                        // Pedido explicito del usuario 2026-08-18: estatus visible de
                        // "sincronizado a Comercial / sin sincronizar" por CFDI.
                        if (copiadoComercial) BrosSatDb.MarcarSincronizadoComercial(conn, parseado.UUID);
                    }
                    catch (Exception exParse)
                    {
                        // Antes solo se escribia en la bitacora y el paquete se daba por bueno: ese XML se perdia para siempre.
                        // Ahora queda registrado (archivo y UUID) y el paquete se reprocesa.
                        res.Fallos.Add(entrada.Name + (uuidTxt != null ? " (" + uuidTxt + ")" : "") + ": " + exParse.Message);
                    }
                }
            }
            return res;
        }
    }
}
