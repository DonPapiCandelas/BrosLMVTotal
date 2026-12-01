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

// AutoSolicitador.cs -- pide el siguiente tramo pendiente (CFDI+Metadata, Recibidos+Emitidos)
// de UNA empresa. Extraido de Program.cs (AutoSolicitarTodasAsync) para poder reusarlo desde
// dos lugares sin duplicar la logica real de llamada al SAT: la Tarea Programada diaria (CLI,
// todas las empresas) y el alta de una empresa nueva desde la UI (pedido explicito del usuario
// 2026-08-19: "al instalar lo primero que haga sea realizar una descarga" -- dispara el primer
// tramo de inmediato en vez de esperar hasta la proxima corrida programada).
//
// SI gasta cupo diario real del SAT -- quien llame a esto debe saberlo.

using System;
using System.Linq;
using System.Threading.Tasks;
using BrosLMV.Descargas.Datos;
using BrosLMV.Descargas.Sat;
using Microsoft.Data.SqlClient;

namespace BrosLMV.Descargas.Cola
{
    internal static class AutoSolicitador
    {
        // El freno anti-rechazos (bug real 2026-09-07: 205 rechazos acumulados porque el ciclo automatico reintentaba sin
        // limite) vive en FrenoRechazos y lo consulta SolicitarConDesfaseAsync antes de cada peticion al SAT.

        // Si nunca se ha pedido nada de este RFC/direccion, arranca desde
        // empresa.AnioInicioDescargas (elegido por el usuario al dar de alta la empresa) o, si
        // no se eligio (empresas creadas antes de este campo), 90 dias atras como antes.
        public static async Task<int> SolicitarSiguienteTramoAsync(SqlConnection conn, EmpresaFila empresa)
        {
            // Incluye el dia de HOY, pero no antes de las 15:00 hora local (pedido explicito del
            // usuario 2026-08-19, ajustado el mismo dia tras confirmar en produccion real que el
            // SAT rechaza sistematicamente las solicitudes del dia en curso si se piden temprano
            // -- 4 ciclos seguidos de 06:00 a 12:00 salieron "Rechazada", gastando 8 solicitudes
            // de cupo diario en puros rechazos antes de que una se aceptara por la tarde). No es
            // una hora confirmada como "la correcta" del lado del SAT, es un umbral razonable
            // para reducir el desperdicio sin perder la ventaja de tener el dia actualizado antes
            // de que termine.
            var hasta = DateTime.Now.Hour >= 15 ? DateTime.Today : DateTime.Today.AddDays(-1);
            int errores = 0;

            // Recibidos (compras, RfcReceptor=empresa) y Emitidos (ventas, RfcEmisor=empresa) se
            // piden por separado -- cada uno con su propio avance de fecha cubierta (ver el
            // comentario en BrosSatDb.ObtenerUltimaFechaCubierta sobre por que hace falta filtrar
            // por Tipo ademas de TipoSolicitud).
            foreach (var tipoRecEmi in new[] { "Recibidos", "Emitidos" })
            {
                try
                {
                    // Se pide el PRIMER HUECO del mapa de dias cubiertos, no "lo que sigue despues de la
                    // ultima fecha": si el dia 17 fallo y el 19 salio bien, el 17 sigue sin cubrir y se
                    // vuelve a pedir (antes se quedaba perdido para siempre). Una solicitud que el SAT
                    // acepto pero nunca termino en 3 dias deja de esperarse y su rango se reabre.
                    int vencidas = BrosSatDb.VencerSolicitudesAtoradas(conn, empresa.RFC, 3);
                    if (vencidas > 0) Bitacora.Escribir("  [" + tipoRecEmi + "] " + vencidas + " solicitud(es) sin resultado tras 3 dias -> Vencida, su rango se vuelve a pedir.");

                    DateTime inicioHistorico = empresa.AnioInicioDescargas.HasValue
                        ? new DateTime(empresa.AnioInicioDescargas.Value, 1, 1)
                        : DateTime.Today.AddDays(-90);
                    // Un hueco que el SAT rechazo hace menos de 6 h se deja para despues y se sigue con el
                    // SIGUIENTE (antes un rechazo -p. ej. 5002 en enero- detenia toda la direccion y los demas
                    // meses nunca se pedian).
                    var rangosCubiertos = BrosSatDb.ObtenerRangosCubiertos(conn, empresa.RFC, "CFDI", tipoRecEmi);
                    rangosCubiertos.AddRange(BrosSatDb.ObtenerRangosRechazadosRecientes(conn, empresa.RFC, "CFDI", tipoRecEmi, 6));
                    var hueco = Huecos.PrimerHueco(rangosCubiertos, inicioHistorico, hasta);
                    DateTime desde = hueco?.Desde ?? hasta.AddDays(1);
                    var cubierta = hueco.HasValue ? (DateTime?)null : hasta;

                    bool hayTramoPendiente = hueco.HasValue;

                    // Reintento retroactivo -- pedido explicito del usuario 2026-08-19: "es
                    // posible timbrar una factura poniendo una fecha de 72 horas atras", asi que
                    // un CFDI que se timbra tarde dentro de esa ventana NUNCA se vuelve a pedir
                    // solo una vez que "cubierta" ya avanzo mas alla de su Fecha de emision. Cada
                    // ~24h se vuelve a pedir la ultima semana COMPLETA, sin importar que ya este
                    // marcada como cubierta -- es seguro repetir el rango porque el guardado es
                    // idempotente por UUID (ver BrosSatDb.ObtenerFechaUltimaSolicitudRetroactiva).
                    var ultimaRetroactiva = BrosSatDb.ObtenerFechaUltimaSolicitudRetroactiva(conn, empresa.RFC, tipoRecEmi);
                    bool pedirRetroactivo = !ultimaRetroactiva.HasValue || (DateTime.UtcNow - ultimaRetroactiva.Value).TotalHours >= 20;

                    // Metadata ya no se pide por huecos mensuales: va por su propio ciclo horario (MetadatosAsync).
                    bool metadatosToca = MetadatosToca(conn, empresa, tipoRecEmi);
                    if (!hayTramoPendiente && !pedirRetroactivo && !metadatosToca && !BarridoToca(conn, empresa, tipoRecEmi))
                    {
                        Bitacora.Escribir("  [" + tipoRecEmi + "] Ya al dia (cubierto hasta " + (cubierta?.ToString("yyyy-MM-dd") ?? "-") + "), nada que solicitar.");
                        continue;
                    }

                    string passwordEmpresa = DpapiHelper.Descifrar(empresa.PasswordCifrada);
                    var cert = SatFirmaXml.CargarFiel(empresa.RutaCer, empresa.RutaKey, passwordEmpresa, out var llave);
                    using (llave)
                    {
                        var auth = await SatSoapClient.AutenticarAsync(cert, llave);
                        if (!auth.Exito) throw new Exception("Autenticacion: " + auth.Error);
                        var tok = TokenSat.Para(cert, llave, auth.Token); // se renueva solo pasados 4 min

                        string rfcEmisor = tipoRecEmi == "Emitidos" ? empresa.RFC : null;
                        string rfcReceptor = tipoRecEmi == "Recibidos" ? empresa.RFC : null;

                        // Sin tope de "un tramo por pasada": se piden TODOS los huecos (hasta MaxTramosPorPasada = 36 meses)
                        // en la misma pasada, el mas antiguo primero. El cupo del SAT no es una preocupacion
                        // aqui: lo que importa es que no quede ningun CFDI sin descargar.
                        int tramosPedidos = 0;
                        for (int vuelta = 0; hayTramoPendiente && vuelta < MaxTramosPorPasada; vuelta++)
                        {
                            var tramo = SolicitudChunker.PartirEnMeses(desde, hueco.Value.Hasta).First();
                            // Metadata (unico canal del SAT que informa cancelados) ya NO se pide por tramo mensual
                            // junto al CFDI: asi fallaron las 86 solicitudes (ninguna Terminada). Ahora va por su
                            // propio ciclo al estilo SmartXML, que si descargaba metadatos (ver MetadatosAsync).
                            bool pedirMetadata = false;

                            Bitacora.Escribir("  [" + tipoRecEmi + "] Pendiente desde " + desde.ToString("yyyy-MM-dd") + " -- pidiendo tramo " + tramo.Desde.ToString("yyyy-MM-dd") + " a " + tramo.Hasta.ToString("yyyy-MM-dd") +
                                (pedirMetadata ? " (CFDI + Metadata)..." : " (solo CFDI -- su Metadata ya esta pedida)..."));

                            // 5002 / "agotadas de por vida" = el SAT ya recibio ESTOS mismos parametros (aunque los haya mandado
                            // otro sistema con el mismo RFC). La funcion de desfase ensancha el rango por segundos (nunca lo achica)
                            // y recuerda las variantes usadas: jamas se repite una; la solicitud queda registrada con las fechas
                            // reales enviadas.
                            var resCfdi = await SolicitarConDesfaseAsync(conn, empresa, tipoRecEmi, cert, llave, tok, rfcEmisor, rfcReceptor,
                                tramo.Desde, tramo.Hasta, "CFDI", "Automatica");
                            if (resCfdi.Frenado)
                            {
                                Bitacora.Escribir("  [" + tipoRecEmi + "] En pausa por el freno de rechazos del SAT (CFDI); se retoma solo.");
                                break;
                            }
                            var solicCfdi = resCfdi.Sat;
                            tramo = (resCfdi.Desde, resCfdi.Hasta);
                            if (!solicCfdi.Exito)
                            {
                                errores++;
                                Bitacora.EscribirError("  [" + tipoRecEmi + "] SAT rechazo " + tramo.Desde.ToString("yyyy-MM-dd HH:mm:ss") + " a " + tramo.Hasta.ToString("yyyy-MM-dd HH:mm:ss") + ": " + solicCfdi.Error + " -- se reintenta mas tarde con parametros distintos y se sigue con el siguiente tramo.");
                                rangosCubiertos = BrosSatDb.ObtenerRangosCubiertos(conn, empresa.RFC, "CFDI", tipoRecEmi);
                                rangosCubiertos.AddRange(BrosSatDb.ObtenerRangosRechazadosRecientes(conn, empresa.RFC, "CFDI", tipoRecEmi, 6));
                                hueco = Huecos.PrimerHueco(rangosCubiertos, inicioHistorico, hasta);
                                desde = hueco?.Desde ?? hasta.AddDays(1);
                                hayTramoPendiente = hueco.HasValue;
                                continue;
                            }
                            // (la solicitud ya quedo registrada por SolicitarConDesfaseAsync)
                            Bitacora.Escribir("  [" + tipoRecEmi + "] Solicitado.");
                            tramosPedidos++;

                            // La solicitud recien registrada ya cuenta como cubierta (Aceptada): se busca el
                            // siguiente hueco para pedirlo en esta misma pasada.
                            rangosCubiertos = BrosSatDb.ObtenerRangosCubiertos(conn, empresa.RFC, "CFDI", tipoRecEmi);
                            rangosCubiertos.AddRange(BrosSatDb.ObtenerRangosRechazadosRecientes(conn, empresa.RFC, "CFDI", tipoRecEmi, 6));
                            hueco = Huecos.PrimerHueco(rangosCubiertos, inicioHistorico, hasta);
                            desde = hueco?.Desde ?? hasta.AddDays(1);
                            hayTramoPendiente = hueco.HasValue;
                        }

                        // Metadata al estilo SmartXML: ciclo horario con dos rangos que terminan hoy.
                        await MetadatosAsync(conn, empresa, tipoRecEmi, cert, llave, tok, rfcEmisor, rfcReceptor);

                        if (pedirRetroactivo)
                        {
                            var desdeRetro = hasta.AddDays(-6);
                            // El fin va hasta el ULTIMO segundo del dia (antes era la fecha sin hora = 00:00:00, que dejaba fuera
                            // los CFDI de ese ultimo dia aunque la solicitud contara como que lo cubria).
                            var hastaRetro = hasta.Date.AddDays(1).AddSeconds(-1);
                            Bitacora.Escribir("  [" + tipoRecEmi + "] Retroactivo: repidiendo " + desdeRetro.ToString("yyyy-MM-dd") + " a " + hasta.ToString("yyyy-MM-dd") + " (por si hay XML timbrado tarde, hasta 72h despues de su Fecha)...");
                            var resRetro = await SolicitarConDesfaseAsync(conn, empresa, tipoRecEmi, cert, llave, tok, rfcEmisor, rfcReceptor,
                                desdeRetro, hastaRetro, "CFDI", "Retroactivo");
                            if (resRetro.Frenado) Bitacora.Escribir("  [" + tipoRecEmi + "] Retroactivo en pausa por el freno de rechazos del SAT.");
                            else if (!resRetro.Sat.Exito)
                            {
                                errores++;
                                Bitacora.EscribirError("  [" + tipoRecEmi + "] Retroactivo rechazado por el SAT: " + resRetro.Sat.Error + " -- se reintenta en la siguiente pasada con parametros distintos.");
                            }
                            else Bitacora.Escribir("  [" + tipoRecEmi + "] Retroactivo solicitado.");
                        }

                        // Barrido de verificacion: una vez por semana (en fin de semana, o si nunca se ha
                        // hecho) se vuelven a pedir los ultimos MesesBarrido meses COMPLETOS, para asegurar
                        // que no falte ningun XML aunque una solicitud anterior haya salido "Terminada"
                        // incompleta. Es seguro repetirlo (guardado idempotente por UUID).
                        // (no en la misma pasada que acaba de pedir huecos: seria repetir los mismos meses al instante)
                        if (tramosPedidos == 0) await BarridoAsync(conn, empresa, tipoRecEmi, cert, llave, tok, rfcEmisor, rfcReceptor, hasta);

                        // Verificacion contra Metadata: si el SAT informo (Metadata) CFDI vigentes que NO tenemos
                        // como XML, el mes completo se vuelve a pedir ya mismo (no espera al barrido semanal).
                        await FaltantesAsync(conn, empresa, tipoRecEmi, cert, llave, tok, rfcEmisor, rfcReceptor, hasta);
                    }
                }
                catch (Exception ex)
                {
                    errores++;
                    Bitacora.EscribirError("  [" + tipoRecEmi + "] ERROR: " + ex.Message);
                }
            }

            return errores;
        }

        // ---- Solicitud con desfase y freno -----------------------------------------------------------
        // TODA solicitud automatica a SolicitaDescarga pasa por aqui:
        //  1. Si hay freno activo (muchos rechazos seguidos) no se pide nada (ver FrenoRechazos).
        //  2. Los parametros se eligen con DesfaseSolicitud: el rango original si nunca se uso; si ya se uso (aceptado o
        //     rechazado), la primera variante ensanchada por segundos que no se haya usado. Nunca se achica el rango.
        //  3. Si el SAT rechaza por repetido (5002 / agotadas de por vida) se anota el intento y se reintenta de inmediato con la
        //     siguiente variante, hasta MaxVariantes veces. Una variante rechazada queda en SolicitudDescarga y ya no se repite.
        //  4. Lo aceptado y lo rechazado se registra con las fechas REALES enviadas (de eso salen "variantes usadas" y la cobertura).
        private const int MaxVariantes = 6;

        internal sealed class ResultadoSolicitud
        {
            public SatSolicitaDescargaResultado Sat;   // null si quedo frenado
            public DateTime Desde, Hasta;              // parametros de la ultima peticion hecha
            public bool Frenado;
        }

        internal static async Task<ResultadoSolicitud> SolicitarConDesfaseAsync(SqlConnection conn, EmpresaFila empresa, string tipoRecEmi,
            System.Security.Cryptography.X509Certificates.X509Certificate2 cert, System.Security.Cryptography.RSA llave, TokenSat tok,
            string rfcEmisor, string rfcReceptor, DateTime desde, DateTime hasta, string tipoSolicitud, string origen, bool estadoTodos = false)
        {
            var usadas = BrosSatDb.ObtenerVariantesUsadas(conn, empresa.RFC, tipoSolicitud, tipoRecEmi, desde, hasta);
            var original = DesfaseSolicitud.Normalizar(desde, hasta);
            for (int intento = 0; ; intento++)
            {
                if (FrenoRechazos.Activo(conn, empresa.RFC, tipoRecEmi, tipoSolicitud, empresa.Nombre))
                    return new ResultadoSolicitud { Frenado = true, Desde = desde, Hasta = hasta };

                var (d, h) = DesfaseSolicitud.ElegirVariante(desde, hasta, DateTime.Now, usadas);
                if (d != original.Desde || h != original.Hasta)
                    Bitacora.Escribir("  [" + tipoRecEmi + "] " + tipoSolicitud + ": ese rango ya se pidio; se usa una variante con desfase " + d.ToString("yyyy-MM-dd HH:mm:ss") + " a " + h.ToString("yyyy-MM-dd HH:mm:ss") + ".");

                var sat = await SatSoapClient.SolicitarDescargaAsync(cert, llave, await tok.ObtenerAsync(), rfcSolicitante: empresa.RFC,
                    rfcEmisor: rfcEmisor, rfcReceptor: rfcReceptor, desde: d, hasta: h, tipoSolicitud: tipoSolicitud, estadoTodos: estadoTodos);
                if (sat.Exito)
                {
                    BrosSatDb.RegistrarSolicitud(conn, sat.IdSolicitud, empresa.RFC, tipoRecEmi, d, h, origen, tipoSolicitud);
                    return new ResultadoSolicitud { Sat = sat, Desde = d, Hasta = h };
                }

                BrosSatDb.RegistrarIntentoFallido(conn, empresa.RFC, tipoRecEmi, d, h, origen, tipoSolicitud, sat.CodEstatus, sat.Mensaje);
                if (!DesfaseSolicitud.EsRechazoPorRepetido(sat.CodEstatus, sat.Mensaje) || intento + 1 >= MaxVariantes)
                    return new ResultadoSolicitud { Sat = sat, Desde = d, Hasta = h };

                Bitacora.Escribir("  [" + tipoRecEmi + "] " + tipoSolicitud + ": el SAT rechazo por parametros repetidos (CodEstatus=" + sat.CodEstatus + "); se reintenta con otra variante...");
                usadas.Add((d, h));
            }
        }

        // ---- Metadata al estilo SmartXML -------------------------------------------------------------
        // SmartXML (sistema previo, mismo dueno) SI descargaba metadatos todos los dias: cada hora, por
        // empresa y direccion, pedia DOS rangos que terminan HOY 23:59:59 -- [1-ene del anio -> hoy] y
        // [hoy-3 dias -> hoy] -- y nunca un mes cerrado del pasado. Recibidos con EstadoComprobante="Todos";
        // Emitidos sin ese atributo. Las 86 solicitudes mensuales que hacia Descargas nunca llegaron a
        // "Terminada". Esta forma (dos rangos hasta hoy) SI funciona: confirmada en produccion con clientes
        // (2026-11-30). No cambiarla sin volver a medir contra el SAT.
        private const int MinutosEntreCiclosMetadata = 55;
        private const int HorasLimiteMetadataAtorada = 6;
        private const int MaxMetadataPendientes = 8;

        // Cada hora, y no entre 00:00 y 00:59: las solicitudes de medianoche fallaron el 77 % de las veces en SmartXML.
        private static bool MetadatosToca(SqlConnection conn, EmpresaFila empresa, string tipoRecEmi)
        {
            if (DateTime.Now.Hour == 0) return false;
            var ultimo = BrosSatDb.ObtenerFechaUltimaSolicitudDe(conn, empresa.RFC, tipoRecEmi, "Metadata", "SmartXML");
            return !ultimo.HasValue || (DateTime.UtcNow - ultimo.Value).TotalMinutes >= MinutosEntreCiclosMetadata;
        }

        private static async Task MetadatosAsync(SqlConnection conn, EmpresaFila empresa, string tipoRecEmi,
            System.Security.Cryptography.X509Certificates.X509Certificate2 cert, System.Security.Cryptography.RSA llave,
            TokenSat tok, string rfcEmisor, string rfcReceptor)
        {
            if (!MetadatosToca(conn, empresa, tipoRecEmi)) return;

            int vencidas = BrosSatDb.VencerMetadataAtorada(conn, empresa.RFC, tipoRecEmi, HorasLimiteMetadataAtorada);
            if (vencidas > 0) Bitacora.Escribir("  [" + tipoRecEmi + "] Metadata: " + vencidas + " solicitud(es) sin avanzar tras " + HorasLimiteMetadataAtorada + " h -> Vencida, se vuelve a pedir.");

            // Tope de seguridad: si el SAT no esta terminando nada, no se acumulan solicitudes sin fin.
            int pendientes = BrosSatDb.ContarMetadataPendientes(conn, empresa.RFC, tipoRecEmi);
            if (pendientes >= MaxMetadataPendientes)
            {
                Bitacora.EscribirError("  [" + tipoRecEmi + "] Metadata: " + pendientes + " solicitudes sin terminar; no se piden mas hasta que el SAT las resuelva o venzan.");
                return;
            }

            DateTime hoyFin = DateTime.Today.AddHours(23).AddMinutes(59).AddSeconds(59);
            var rangos = new[]
            {
                (Nombre: "anio", Desde: new DateTime(DateTime.Today.Year, 1, 1)),
                (Nombre: "3 dias", Desde: DateTime.Today.AddDays(-3)),
            };
            bool recibidos = tipoRecEmi == "Recibidos";
            foreach (var r in rangos)
            {
                // Los parametros de Metadata eran IGUALES todo el dia (fin fijo 23:59:59): el SAT rechazaba las repeticiones
                // ("agotadas de por vida"). Ahora cada ciclo usa una variante nueva (inicio unos segundos antes).
                var res = await SolicitarConDesfaseAsync(conn, empresa, tipoRecEmi, cert, llave, tok, rfcEmisor, rfcReceptor,
                    r.Desde, hoyFin, "Metadata", "SmartXML", estadoTodos: recibidos);
                if (res.Frenado)
                {
                    Bitacora.Escribir("  [" + tipoRecEmi + "] Metadata en pausa por el freno de rechazos del SAT; se retoma solo.");
                    return;
                }
                if (!res.Sat.Exito)
                {
                    Bitacora.EscribirError("  [" + tipoRecEmi + "] Metadata (" + r.Nombre + ") rechazada por el SAT: " + res.Sat.Error + " -- se reintenta en el siguiente ciclo horario con parametros distintos.");
                    continue; // el otro rango (anio / 3 dias) se intenta igual
                }
                Bitacora.Escribir("  [" + tipoRecEmi + "] Metadata (" + r.Nombre + ") solicitada " + res.Desde.ToString("yyyy-MM-dd HH:mm:ss") + " a " + res.Hasta.ToString("yyyy-MM-dd HH:mm:ss") + ".");
            }
        }

        // Cuantos meses hacia atras revisa el barrido semanal (mes actual incluido).
        private const int MesesBarrido = 12;
        private const int MaxTramosPorPasada = 36;

        // Meses con CFDI vigentes que el SAT reporta (Metadata) y que no tenemos descargados. Se pide de
        // nuevo el mes completo (a lo mas cada 6 h por mes) ampliando el inicio un dia por intento previo.
        private static async Task FaltantesAsync(SqlConnection conn, EmpresaFila empresa, string tipoRecEmi,
            System.Security.Cryptography.X509Certificates.X509Certificate2 cert, System.Security.Cryptography.RSA llave,
            TokenSat tok, string rfcEmisor, string rfcReceptor, DateTime hasta)
        {
            var meses = BrosSatDb.ObtenerMesesConFaltantes(conn, empresa.RFC, tipoRecEmi);
            foreach (var (anio, mes, faltan) in meses)
            {
                var primero = new DateTime(anio, mes, 1);
                var fin = primero.AddMonths(1).AddDays(-1).AddHours(23).AddMinutes(59).AddSeconds(59);
                if (fin > hasta.AddHours(23).AddMinutes(59).AddSeconds(59)) fin = hasta.AddHours(23).AddMinutes(59).AddSeconds(59);
                if (primero > fin) continue;

                var ultimo = BrosSatDb.ObtenerFechaUltimaSolicitudDe(conn, empresa.RFC, tipoRecEmi, "CFDI", "Faltantes");
                if (ultimo.HasValue && (DateTime.UtcNow - ultimo.Value).TotalHours < 6) { Bitacora.Escribir("  [" + tipoRecEmi + "] " + faltan + " CFDI faltan en " + anio + "-" + mes.ToString("00") + " (reintento reciente, se espera)."); return; }

                Bitacora.Escribir("  [" + tipoRecEmi + "] Faltan " + faltan + " CFDI vigentes de " + anio + "-" + mes.ToString("00") + " segun Metadata; se pide el mes completo " + primero.ToString("yyyy-MM-dd") + " a " + fin.ToString("yyyy-MM-dd") + " (con desfase si ya se pidio igual)...");
                // El rechazo ya no deja el mes sin pedir: SolicitarConDesfaseAsync reintenta de inmediato con parametros distintos.
                var res = await SolicitarConDesfaseAsync(conn, empresa, tipoRecEmi, cert, llave, tok, rfcEmisor, rfcReceptor, primero, fin, "CFDI", "Faltantes");
                if (res.Frenado) { Bitacora.Escribir("  [" + tipoRecEmi + "] Faltantes en pausa por el freno de rechazos del SAT."); return; }
                if (!res.Sat.Exito)
                {
                    Bitacora.EscribirError("  [" + tipoRecEmi + "] Faltantes rechazado por el SAT: " + res.Sat.Error);
                    return;
                }
                Bitacora.Escribir("  [" + tipoRecEmi + "] Faltantes solicitado " + res.Desde.ToString("yyyy-MM-dd HH:mm:ss") + " a " + res.Hasta.ToString("yyyy-MM-dd HH:mm:ss") + "; cuando lleguen los XML se anotara en la bitacora.");
                return; // un mes por pasada: el siguiente se revisa cuando termine este
            }
        }

        // Toca barrido si nunca se ha hecho, si ya pasaron 6 dias y es fin de semana, o si ya pasaron
        // 9 dias (para que un servidor que estuvo apagado el fin de semana no se salte la semana).
        private static bool BarridoToca(SqlConnection conn, EmpresaFila empresa, string tipoRecEmi)
        {
            var ultimo = BrosSatDb.ObtenerFechaUltimaSolicitudDe(conn, empresa.RFC, tipoRecEmi, "CFDI", "Barrido");
            if (!ultimo.HasValue) return true;
            double dias = (DateTime.UtcNow - ultimo.Value).TotalDays;
            bool finDeSemana = DateTime.Today.DayOfWeek == DayOfWeek.Saturday || DateTime.Today.DayOfWeek == DayOfWeek.Sunday;
            return (dias >= 6 && finDeSemana) || dias >= 9;
        }

        private static async Task BarridoAsync(SqlConnection conn, EmpresaFila empresa, string tipoRecEmi,
            System.Security.Cryptography.X509Certificates.X509Certificate2 cert, System.Security.Cryptography.RSA llave,
            TokenSat tok, string rfcEmisor, string rfcReceptor, DateTime hasta)
        {
            if (!BarridoToca(conn, empresa, tipoRecEmi)) return;

            for (int m = 0; m < MesesBarrido; m++)
            {
                var primero = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-m);
                var fin = primero.AddMonths(1).AddDays(-1).AddHours(23).AddMinutes(59).AddSeconds(59);
                if (fin > hasta.AddHours(23).AddMinutes(59).AddSeconds(59)) fin = hasta.AddHours(23).AddMinutes(59).AddSeconds(59);
                if (primero > fin) continue;

                // Cada barrido del mismo mes usa una variante distinta (desfase en segundos) para que el SAT no lo cuente
                // como la misma solicitud (5002); ver DesfaseSolicitud.
                Bitacora.Escribir("  [" + tipoRecEmi + "] Barrido: " + primero.ToString("yyyy-MM-dd") + " a " + fin.ToString("yyyy-MM-dd") + " (verificar que no falte ningun XML)...");
                var res = await SolicitarConDesfaseAsync(conn, empresa, tipoRecEmi, cert, llave, tok, rfcEmisor, rfcReceptor, primero, fin, "CFDI", "Barrido");
                if (res.Frenado) { Bitacora.Escribir("  [" + tipoRecEmi + "] Barrido en pausa por el freno de rechazos del SAT."); return; }
                if (!res.Sat.Exito)
                {
                    Bitacora.EscribirError("  [" + tipoRecEmi + "] Barrido rechazado por el SAT: " + res.Sat.Error);
                    return;
                }
            }
        }
    }

    // Calculo de huecos sobre un conjunto de rangos ya cubiertos.
    internal static class Huecos
    {
        // Dias de calendario que una solicitud [desde, hasta] cubre COMPLETOS, o null si ninguno.
        // - Un inicio con hora distinta de 00:00:00 solo cubre desde el dia SIGUIENTE (las variantes de desfase empiezan unos
        //   segundos antes, a las 23:59:5x del dia anterior: ese dia anterior NO queda cubierto por ellas).
        // - El fin cubre su propio dia (convencion de siempre: 23:59:59, o una fecha sin hora). DesfaseSolicitud nunca
        //   empuja el fin al dia siguiente, asi que una variante no puede tapar un dia que no pidio.
        public static (DateTime Desde, DateTime Hasta)? DiasCompletos(DateTime desde, DateTime hasta)
        {
            DateTime primero = desde.TimeOfDay == TimeSpan.Zero ? desde.Date : desde.Date.AddDays(1);
            DateTime ultimo = hasta.Date;
            if (primero > ultimo) return null;
            return (primero, ultimo);
        }

        // Primer tramo de dias SIN cubrir dentro de [desde, hasta] (fechas de calendario), o null si
        // todo el periodo esta cubierto. Un rango cubierto tapa desde el dia de su FechaInicial hasta
        // el dia de su FechaFinal, ambos incluidos.
        // Todos los tramos sin cubrir dentro de [desde, hasta], en orden.
        public static System.Collections.Generic.List<(DateTime Desde, DateTime Hasta)> Todos(System.Collections.Generic.List<(DateTime Desde, DateTime Hasta)> cubiertos, DateTime desde, DateTime hasta)
        {
            var lista = new System.Collections.Generic.List<(DateTime, DateTime)>();
            var extra = new System.Collections.Generic.List<(DateTime Desde, DateTime Hasta)>(cubiertos);
            DateTime d1 = hasta.Date;
            for (int i = 0; i < 2000; i++)
            {
                var h = PrimerHueco(extra, desde, hasta);
                if (!h.HasValue) break;
                lista.Add((h.Value.Desde, h.Value.Hasta));
                extra.Add((h.Value.Desde, h.Value.Hasta));
            }
            return lista;
        }

        public static (DateTime Desde, DateTime Hasta)? PrimerHueco(System.Collections.Generic.List<(DateTime Desde, DateTime Hasta)> cubiertos, DateTime desde, DateTime hasta)
        {
            DateTime d0 = desde.Date, d1 = hasta.Date;
            if (d0 > d1) return null;
            var ordenados = cubiertos.Select(r => (Desde: r.Desde.Date, Hasta: r.Hasta.Date)).OrderBy(r => r.Desde).ToList();
            DateTime cursor = d0;
            foreach (var r in ordenados)
            {
                if (r.Hasta < cursor) continue;
                if (r.Desde > cursor) return (cursor, (r.Desde.AddDays(-1) < d1 ? r.Desde.AddDays(-1) : d1));
                cursor = r.Hasta.AddDays(1);
                if (cursor > d1) return null;
            }
            return cursor <= d1 ? ((DateTime, DateTime)?)(cursor, d1) : null;
        }
    }
}
