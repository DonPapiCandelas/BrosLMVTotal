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

// SatSoapClient.cs -- Fase 1, primer paso: SOLO Autenticacion.
//
// Deliberadamente no incluye todavia SolicitaDescarga/VerificaSolicitud/Descarga -- primero
// hay que confirmar que la Autenticacion (la unica llamada firmada con la FIEL) funciona
// contra el SAT real antes de construir el resto sobre esa base. Autenticacion.svc no consume
// del limite diario de "solicitudes de descarga" (ese limite aplica a SolicitaDescarga), asi
// que es un primer paso mas barato para validar que la firma es aceptada.

using System;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;
using System.Xml;

namespace BrosLMV.Descargas.Sat
{
    internal sealed class SatAutenticacionResultado
    {
        public bool Exito;
        public string Token;
        public string Error;
        public string RespuestaCruda;
    }

    internal sealed class SatSolicitaDescargaResultado
    {
        public bool Exito;
        public string IdSolicitud;
        public string CodEstatus;
        public string Mensaje;
        public string Error;
        public string RespuestaCruda;
    }

    // Cliente HTTP COMPARTIDO (un solo HttpClient para todo el proceso: no agota sockets y reutiliza conexiones) con
    // TIMEOUT EXPLICITO por peticion. Antes cada llamada creaba su HttpClient con el timeout por defecto (100 s),
    // y una descarga grande podia cortarse o una llamada colgada tardar demasiado. Un timeout se informa como
    // "Error de red" (TimeoutException atrapada por quien llama): sin CodEstatus, se reintenta y NO cuenta como rechazo.
    // Mantiene la forma de uso de HttpClient (DefaultRequestHeaders / PostAsync) para no tocar el resto del cliente SOAP.
    internal sealed class SoapHttp : IDisposable
    {
        // Infinite en el cliente: el limite lo pone cada peticion con su propio CancellationTokenSource.
        private static HttpClient _compartido = new HttpClient { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
        // Solo pruebas: cliente con un manejador falso.
        internal static HttpClient Compartido { get => _compartido; set => _compartido = value; }

        private readonly TimeSpan _timeout;
        private readonly System.Collections.Generic.List<(string, string)> _cabeceras = new System.Collections.Generic.List<(string, string)>();

        public SoapHttp(TimeSpan timeout) { _timeout = timeout; }

        public SoapHttp DefaultRequestHeaders => this;

        public bool TryAddWithoutValidation(string nombre, string valor) { _cabeceras.Add((nombre, valor)); return true; }

        public async Task<HttpResponseMessage> PostAsync(string url, HttpContent contenido)
        {
            using (var peticion = new HttpRequestMessage(HttpMethod.Post, url) { Content = contenido })
            using (var cts = new System.Threading.CancellationTokenSource(_timeout))
            {
                foreach (var (nombre, valor) in _cabeceras) peticion.Headers.TryAddWithoutValidation(nombre, valor);
                try
                {
                    // ResponseContentRead (por defecto): el cuerpo completo tambien queda dentro del limite de tiempo.
                    return await _compartido.SendAsync(peticion, cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cts.IsCancellationRequested)
                {
                    throw new TimeoutException("tiempo de espera agotado (" + (int)_timeout.TotalSeconds + " s) sin respuesta del SAT");
                }
            }
        }

        public void Dispose() { }
    }
    internal static class SatSoapClient
    {
        // Autenticar/solicitar/verificar/consultar: respuestas chicas. Descargar paquete: ZIP que puede pesar decenas de MB.
        internal static TimeSpan TimeoutPeticion = TimeSpan.FromMinutes(2);
        internal static TimeSpan TimeoutDescarga = TimeSpan.FromMinutes(10);

        private const string UrlAutenticacion = "https://cfdidescargamasivasolicitud.clouda.sat.gob.mx/Autenticacion/Autenticacion.svc";
        private const string SoapActionAutentica = "http://DescargaMasivaTerceros.gob.mx/IAutenticacion/Autentica";

        // Corregido dos veces con pruebas reales: (1) el nombre correcto del servicio es
        // "SolicitaDescarga" (no "SolicitudDescarga"), sin carpeta de por medio; (2) la
        // operacion YA NO se llama "SolicitaDescarga" a secas -- se dividio en
        // SolicitaDescargaEmitidos/SolicitaDescargaRecibidos/SolicitaDescargaFolio (confirmado
        // bajando el WSDL/XSD real del servicio, ?wsdl y ?xsd=xsd0, no por otra prueba a ciegas).
        // Emitidos se agrego 2026-08-18 (antes solo estaba Recibidos implementado) -- confirmado
        // real contra el SAT: pedir Emitidos con el elemento/SOAPAction de Recibidos regresa
        // CodEstatus=301 "La solicitud de descarga de facturas recibidas requiere el RfcReceptor".
        private const string UrlSolicitaDescarga = "https://cfdidescargamasivasolicitud.clouda.sat.gob.mx/SolicitaDescargaService.svc";
        private const string SoapActionSolicitaDescargaRecibidos = "http://DescargaMasivaTerceros.sat.gob.mx/ISolicitaDescargaService/SolicitaDescargaRecibidos";
        private const string ElementoSolicitaDescargaRecibidos = "SolicitaDescargaRecibidos";
        private const string SoapActionSolicitaDescargaEmitidos = "http://DescargaMasivaTerceros.sat.gob.mx/ISolicitaDescargaService/SolicitaDescargaEmitidos";
        private const string ElementoSolicitaDescargaEmitidos = "SolicitaDescargaEmitidos";
        private const string NsDescarga = "http://DescargaMasivaTerceros.sat.gob.mx";
        private const string NsSoap = "http://schemas.xmlsoap.org/soap/envelope/";

        // Para las siguientes fases (VerificaSolicitud, Descarga) -- anotados ahora que ya se
        // verificaron contra documentacion externa, para no tener que volver a buscarlos.
        // OJO: Descarga vive en un host DISTINTO (cfdidescargamasiva, sin "solicitud").
        private const string UrlVerificaSolicitud = "https://cfdidescargamasivasolicitud.clouda.sat.gob.mx/VerificaSolicitudDescargaService.svc";
        private const string SoapActionVerificaSolicitud = "http://DescargaMasivaTerceros.sat.gob.mx/IVerificaSolicitudDescargaService/VerificaSolicitudDescarga";
        private const string UrlDescarga = "https://cfdidescargamasiva.clouda.sat.gob.mx/DescargaMasivaService.svc";
        private const string SoapActionDescarga = "http://DescargaMasivaTerceros.sat.gob.mx/IDescargaMasivaTercerosService/Descargar";

        public static async Task<SatAutenticacionResultado> AutenticarAsync(X509Certificate2 cert, RSA llavePrivada)
        {
            var sobre = SatFirmaXml.FirmarAutentica(cert, llavePrivada);
            string xmlSobre = sobre.OuterXml;

            using (var http = new SoapHttp(TimeoutPeticion))
            {
                var contenido = new StringContent(xmlSobre, Encoding.UTF8, "text/xml");
                contenido.Headers.Remove("Content-Type");
                contenido.Headers.TryAddWithoutValidation("Content-Type", "text/xml; charset=\"utf-8\"");
                http.DefaultRequestHeaders.TryAddWithoutValidation("SOAPAction", SoapActionAutentica);

                HttpResponseMessage resp;
                try
                {
                    resp = await http.PostAsync(UrlAutenticacion, contenido).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    return new SatAutenticacionResultado { Exito = false, Error = "Error de red: " + ex.Message };
                }

                string cuerpoResp = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);

                if (!resp.IsSuccessStatusCode)
                {
                    return new SatAutenticacionResultado
                    {
                        Exito = false,
                        Error = "HTTP " + (int)resp.StatusCode + " " + resp.StatusCode + " -- el SAT rechazo la solicitud (revisar Content-Id/mensaje SOAP Fault abajo).",
                        RespuestaCruda = cuerpoResp
                    };
                }

                string token = ExtraerToken(cuerpoResp);
                if (string.IsNullOrEmpty(token))
                {
                    return new SatAutenticacionResultado
                    {
                        Exito = false,
                        Error = "HTTP 200 pero no se encontro token en la respuesta -- revisar RespuestaCruda.",
                        RespuestaCruda = cuerpoResp
                    };
                }

                return new SatAutenticacionResultado { Exito = true, Token = token, RespuestaCruda = cuerpoResp };
            }
        }

        // La respuesta trae <AutenticaResult>TOKEN</AutenticaResult> dentro del Body -- se
        // busca por nombre local para no depender del prefijo de namespace que use el SAT.
        private static string ExtraerToken(string xmlRespuesta)
        {
            try
            {
                var doc = new XmlDocument();
                doc.LoadXml(xmlRespuesta);
                var nodo = doc.GetElementsByTagName("AutenticaResult");
                if (nodo.Count > 0) return nodo[0].InnerText;
                return null;
            }
            catch
            {
                return null;
            }
        }

        // ESTA llamada SI consume del limite diario de solicitudes del SAT. A diferencia de lo
        // que se penso originalmente, SI lleva firma XML-DSig propia (ver SatFirmaXml.
        // FirmarSolicitud) -- ademas del token de Autenticacion, que va por header HTTP
        // Authorization ("WRAP access_token=..."). Confirmado contra el manual oficial del SAT.
        //
        // rfcEmisor: para descargar EMITIDOS (documentos que TU generaste).
        // rfcReceptor: para descargar RECIBIDOS (documentos que te generaron proveedores).
        // Se debe indicar exactamente uno de los dos.
        public static async Task<SatSolicitaDescargaResultado> SolicitarDescargaAsync(
            X509Certificate2 cert, RSA llavePrivada, string token,
            string rfcSolicitante, string rfcEmisor, string rfcReceptor,
            DateTime desde, DateTime hasta, string tipoSolicitud = "CFDI",
            string estadoComprobante = null, bool estadoTodos = false)
        {
            if (string.IsNullOrEmpty(rfcEmisor) == string.IsNullOrEmpty(rfcReceptor))
                throw new ArgumentException("Indica exactamente uno: rfcEmisor (EMITIDOS) o rfcReceptor (RECIBIDOS), no ambos ni ninguno.");

            bool esEmitidos = !string.IsNullOrEmpty(rfcEmisor);
            string elementoOperacion = esEmitidos ? ElementoSolicitaDescargaEmitidos : ElementoSolicitaDescargaRecibidos;
            string soapAction = esEmitidos ? SoapActionSolicitaDescargaEmitidos : SoapActionSolicitaDescargaRecibidos;
            string nombreNodoResultado = esEmitidos ? "SolicitaDescargaEmitidosResult" : "SolicitaDescargaRecibidosResult";

            var doc = new XmlDocument();
            var envelope = doc.CreateElement("s", "Envelope", NsSoap);
            doc.AppendChild(envelope);
            envelope.AppendChild(doc.CreateElement("s", "Header", NsSoap));

            var body = doc.CreateElement("s", "Body", NsSoap);
            envelope.AppendChild(body);
            var solicitaDescarga = doc.CreateElement(null, elementoOperacion, NsDescarga);
            body.AppendChild(solicitaDescarga);

            var solicitudFirmada = SatFirmaXml.FirmarSolicitud(
                doc, cert, llavePrivada, rfcSolicitante, rfcEmisor, rfcReceptor, desde, hasta, tipoSolicitud, estadoComprobante, estadoTodos);
            solicitaDescarga.AppendChild(solicitudFirmada);

            using (var http = new SoapHttp(TimeoutPeticion))
            {
                var contenido = new StringContent(doc.OuterXml, Encoding.UTF8, "text/xml");
                contenido.Headers.Remove("Content-Type");
                contenido.Headers.TryAddWithoutValidation("Content-Type", "text/xml; charset=\"utf-8\"");
                http.DefaultRequestHeaders.TryAddWithoutValidation("SOAPAction", "\"" + soapAction + "\"");
                http.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", "WRAP access_token=\"" + token + "\"");

                HttpResponseMessage resp;
                try
                {
                    resp = await http.PostAsync(UrlSolicitaDescarga, contenido).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    return new SatSolicitaDescargaResultado { Exito = false, Error = "Error de red: " + ex.Message };
                }

                string cuerpoResp = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);

                if (!resp.IsSuccessStatusCode)
                {
                    return new SatSolicitaDescargaResultado
                    {
                        Exito = false,
                        Error = "HTTP " + (int)resp.StatusCode + " " + resp.StatusCode,
                        RespuestaCruda = cuerpoResp
                    };
                }

                try
                {
                    var respDoc = new XmlDocument();
                    respDoc.LoadXml(cuerpoResp);
                    var nodo = respDoc.GetElementsByTagName(nombreNodoResultado);
                    if (nodo.Count == 0)
                        return new SatSolicitaDescargaResultado { Exito = false, Error = "HTTP 200 sin " + nombreNodoResultado + " -- revisar RespuestaCruda.", RespuestaCruda = cuerpoResp };

                    var el = (XmlElement)nodo[0];
                    string codEstatus = el.GetAttribute("CodEstatus");
                    string idSolicitud = el.GetAttribute("IdSolicitud");
                    string mensaje = el.GetAttribute("Mensaje");

                    // CodEstatus "5000" = aceptada. Cualquier otro codigo es rechazo/error del SAT.
                    bool ok = codEstatus == "5000" && !string.IsNullOrEmpty(idSolicitud);
                    return new SatSolicitaDescargaResultado
                    {
                        Exito = ok,
                        IdSolicitud = idSolicitud,
                        CodEstatus = codEstatus,
                        Mensaje = mensaje,
                        Error = ok ? null : ("CodEstatus=" + codEstatus + " Mensaje=" + mensaje),
                        RespuestaCruda = cuerpoResp
                    };
                }
                catch (Exception ex)
                {
                    return new SatSolicitaDescargaResultado { Exito = false, Error = "No se pudo parsear la respuesta: " + ex.Message, RespuestaCruda = cuerpoResp };
                }
            }
        }

        // Solo consulta estatus -- no gasta cupo diario (ese limite es sobre SolicitaDescarga,
        // no sobre cuantas veces preguntas si ya esta lista). Se puede llamar tan seguido como
        // se quiera, aunque no tiene caso hacerlo mas de cada varios minutos: el SAT tarda de
        // minutos a horas en terminar de procesar una solicitud.
        public static async Task<SatVerificaSolicitudResultado> VerificarSolicitudAsync(
            X509Certificate2 cert, RSA llavePrivada, string token, string idSolicitud, string rfcSolicitante)
        {
            var doc = new XmlDocument();
            var envelope = doc.CreateElement("s", "Envelope", NsSoap);
            doc.AppendChild(envelope);
            envelope.AppendChild(doc.CreateElement("s", "Header", NsSoap));

            var body = doc.CreateElement("s", "Body", NsSoap);
            envelope.AppendChild(body);
            var verifica = doc.CreateElement(null, "VerificaSolicitudDescarga", NsDescarga);
            body.AppendChild(verifica);

            var solicitudFirmada = SatFirmaXml.FirmarVerificaSolicitud(doc, cert, llavePrivada, idSolicitud, rfcSolicitante);
            verifica.AppendChild(solicitudFirmada);

            using (var http = new SoapHttp(TimeoutPeticion))
            {
                var contenido = new StringContent(doc.OuterXml, Encoding.UTF8, "text/xml");
                contenido.Headers.Remove("Content-Type");
                contenido.Headers.TryAddWithoutValidation("Content-Type", "text/xml; charset=\"utf-8\"");
                http.DefaultRequestHeaders.TryAddWithoutValidation("SOAPAction", "\"" + SoapActionVerificaSolicitud + "\"");
                http.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", "WRAP access_token=\"" + token + "\"");

                HttpResponseMessage resp;
                try
                {
                    resp = await http.PostAsync(UrlVerificaSolicitud, contenido).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    return new SatVerificaSolicitudResultado { Exito = false, Error = "Error de red: " + ex.Message };
                }

                string cuerpoResp = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);

                if (!resp.IsSuccessStatusCode)
                {
                    return new SatVerificaSolicitudResultado
                    {
                        Exito = false,
                        Error = "HTTP " + (int)resp.StatusCode + " " + resp.StatusCode,
                        RespuestaCruda = cuerpoResp
                    };
                }

                try
                {
                    var respDoc = new XmlDocument();
                    respDoc.LoadXml(cuerpoResp);
                    // Se busca por nombre local y los atributos se leen sin distinguir mayusculas,
                    // igual que la libreria de referencia phpcfdi/sat-ws-descarga-masiva: el SAT ha
                    // cambiado el prefijo/capitalizacion de sus respuestas sin avisar.
                    XmlElement el = null;
                    foreach (XmlElement candidato in respDoc.GetElementsByTagName("*"))
                        if (candidato.LocalName == "VerificaSolicitudDescargaResult") { el = candidato; break; }
                    if (el == null)
                        return new SatVerificaSolicitudResultado { Exito = false, Error = "HTTP 200 sin VerificaSolicitudDescargaResult -- revisar RespuestaCruda.", RespuestaCruda = cuerpoResp };

                    string Atributo(string nombre)
                    {
                        foreach (XmlAttribute a in el.Attributes)
                            if (string.Equals(a.LocalName, nombre, StringComparison.OrdinalIgnoreCase)) return a.Value;
                        return "";
                    }

                    var idsPaquetes = new System.Collections.Generic.List<string>();
                    foreach (XmlNode hijo in el.ChildNodes)
                        if (hijo is XmlElement he && he.LocalName == "IdsPaquetes")
                            idsPaquetes.Add(he.InnerText);

                    return new SatVerificaSolicitudResultado
                    {
                        Exito = true,
                        CodEstatus = Atributo("CodEstatus"),
                        EstadoSolicitud = Atributo("EstadoSolicitud"),
                        CodigoEstadoSolicitud = Atributo("CodigoEstadoSolicitud"),
                        NumeroCFDIs = Atributo("NumeroCFDIs"),
                        Mensaje = Atributo("Mensaje"),
                        IdsPaquetes = idsPaquetes,
                        RespuestaCruda = cuerpoResp
                    };
                }
                catch (Exception ex)
                {
                    return new SatVerificaSolicitudResultado { Exito = false, Error = "No se pudo parsear la respuesta: " + ex.Message, RespuestaCruda = cuerpoResp };
                }
            }
        }

        // OJO: un paquete solo se puede descargar 2 veces en total (CodEstatus 5008 si se agota),
        // y solo vive 72 horas desde que VerificaSolicitud lo reporto listo (CodEstatus 5007 si
        // ya vencio) -- confirmado contra el manual oficial. No llamar esto "por si las dudas".
        public static async Task<SatDescargaResultado> DescargarAsync(
            X509Certificate2 cert, RSA llavePrivada, string token, string idPaquete, string rfcSolicitante)
        {
            var doc = new XmlDocument();
            var envelope = doc.CreateElement("s", "Envelope", NsSoap);
            doc.AppendChild(envelope);
            envelope.AppendChild(doc.CreateElement("s", "Header", NsSoap));

            var body = doc.CreateElement("s", "Body", NsSoap);
            envelope.AppendChild(body);
            var peticionEntrada = doc.CreateElement(null, "PeticionDescargaMasivaTercerosEntrada", NsDescarga);
            body.AppendChild(peticionEntrada);

            var peticionFirmada = SatFirmaXml.FirmarPeticionDescarga(doc, cert, llavePrivada, idPaquete, rfcSolicitante);
            peticionEntrada.AppendChild(peticionFirmada);

            using (var http = new SoapHttp(TimeoutDescarga))
            {
                var contenido = new StringContent(doc.OuterXml, Encoding.UTF8, "text/xml");
                contenido.Headers.Remove("Content-Type");
                contenido.Headers.TryAddWithoutValidation("Content-Type", "text/xml; charset=\"utf-8\"");
                http.DefaultRequestHeaders.TryAddWithoutValidation("SOAPAction", "\"" + SoapActionDescarga + "\"");
                http.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", "WRAP access_token=\"" + token + "\"");

                HttpResponseMessage resp;
                try
                {
                    resp = await http.PostAsync(UrlDescarga, contenido).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    return new SatDescargaResultado { Exito = false, Error = "Error de red: " + ex.Message };
                }

                string cuerpoResp = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);

                if (!resp.IsSuccessStatusCode)
                {
                    return new SatDescargaResultado
                    {
                        Exito = false,
                        Error = "HTTP " + (int)resp.StatusCode + " " + resp.StatusCode,
                        RespuestaCruda = cuerpoResp
                    };
                }

                try
                {
                    var respDoc = new XmlDocument();
                    respDoc.LoadXml(cuerpoResp);

                    // El estatus real (CodEstatus/Mensaje) viene en el HEADER del SOAP de
                    // respuesta ("<h:respuesta CodEstatus=... Mensaje=.../>", CON prefijo), no
                    // en el Body -- distinto a SolicitaDescarga/VerificaSolicitud. Confirmado
                    // en vivo: GetElementsByTagName("respuesta") no matcheaba "h:respuesta"
                    // (empareja por nombre calificado completo, no por LocalName) -- corregido
                    // buscando por LocalName, que sí ignora el prefijo.
                    string codEstatus = null, mensaje = null;
                    foreach (XmlElement elResp in respDoc.GetElementsByTagName("*"))
                    {
                        if (elResp.LocalName != "respuesta") continue;
                        codEstatus = elResp.GetAttribute("CodEstatus");
                        mensaje = elResp.GetAttribute("Mensaje");
                        break;
                    }

                    // Si se llego hasta aqui, el SAT SI respondio con un SOAP valido (con o sin
                    // <Paquete>) -- eso implica, hasta donde se ha podido confirmar en vivo
                    // (CodEstatus=5008 "Maximo de descargas permitidas"), que el intento SI cuenta
                    // contra el limite de 2 descargas del paquete, exitoso o no. Distinto de un
                    // error de red/HTTP antes de esto, donde no hay certeza de que el SAT haya
                    // siquiera procesado la peticion -- ahi es mas seguro reintentar sin penalidad.
                    bool respuestaSatRecibida = true;

                    var nodoPaquete = respDoc.GetElementsByTagName("Paquete");
                    if (nodoPaquete.Count == 0)
                    {
                        return new SatDescargaResultado
                        {
                            Exito = false,
                            RespuestaSatRecibida = respuestaSatRecibida,
                            CodEstatus = codEstatus,
                            Mensaje = mensaje,
                            Error = "Sin <Paquete> en la respuesta. CodEstatus=" + codEstatus + " Mensaje=" + mensaje,
                            RespuestaCruda = cuerpoResp
                        };
                    }

                    byte[] zip = Convert.FromBase64String(nodoPaquete[0].InnerText);

                    // Visto en vivo con un paquete real de 1332 CFDIs: el SAT devolvio un nodo
                    // <Paquete> presente pero VACIO (0 bytes decodificados) en las 2 descargas
                    // permitidas -- antes de este fix, eso se marcaba Exito=true (habia nodo
                    // <Paquete>) y tronaba mas adelante al intentar abrirlo como ZIP ("Central
                    // Directory corrupt"), perdiendo el CodEstatus/Mensaje real que explicaba por
                    // que. 0 bytes nunca es un ZIP valido -- se trata como error real, no exito.
                    if (zip.Length == 0)
                    {
                        return new SatDescargaResultado
                        {
                            Exito = false,
                            RespuestaSatRecibida = respuestaSatRecibida,
                            CodEstatus = codEstatus,
                            Mensaje = mensaje,
                            Error = "El SAT devolvio un <Paquete> vacio (0 bytes). CodEstatus=" + codEstatus + " Mensaje=" + mensaje,
                            RespuestaCruda = cuerpoResp
                        };
                    }

                    return new SatDescargaResultado
                    {
                        Exito = true,
                        RespuestaSatRecibida = respuestaSatRecibida,
                        CodEstatus = codEstatus,
                        Mensaje = mensaje,
                        PaqueteZip = zip,
                        RespuestaCruda = cuerpoResp
                    };
                }
                catch (Exception ex)
                {
                    return new SatDescargaResultado { Exito = false, Error = "No se pudo parsear la respuesta: " + ex.Message, RespuestaCruda = cuerpoResp };
                }
            }
        }

        // ConsultaCFDIService.svc -- servicio PUBLICO del SAT (el mismo que valida el QR impreso
        // en cualquier factura), en un host distinto a los 4 de descarga masiva y sin relacion
        // con ellos: NO requiere FIEL/WS-Security ni token de Autenticacion, y NO gasta cupo --
        // se puede llamar tantas veces como se quiera para refrescar Vigente/Cancelado de CFDI ya
        // descargados. Confirmado contra el WSDL en vivo (?wsdl, ?xsd=xsd0, ?xsd=xsd2) antes de
        // codificar, mismo patron que los otros 4 endpoints: la operacion "Consulta" toma un solo
        // string "expresionImpresa" con el formato documentado del QR
        // ("?re=RFCEmisor&rr=RFCReceptor&tt=Total&id=UUID", Total a 6 decimales), y regresa un
        // "Acuse" con Estado/EsCancelable/EstatusCancelacion/CodigoEstatus/ValidacionEFOS (todos
        // string, sin enumeracion documentada en el propio XSD -- los valores reales de "Estado"
        // conocidos publicamente son "Vigente"/"Cancelado"/"No Encontrado").
        private const string UrlConsultaEstatus = "https://consultaqr.facturaelectronica.sat.gob.mx/ConsultaCFDIService.svc";
        private const string SoapActionConsultaEstatus = "http://tempuri.org/IConsultaCFDIService/Consulta";
        private const string NsTempuri = "http://tempuri.org/";

        public static async Task<SatConsultaEstatusResultado> ConsultarEstatusCfdiAsync(
            string uuid, string rfcEmisor, string rfcReceptor, decimal total)
        {
            string expresion = "?re=" + rfcEmisor + "&rr=" + rfcReceptor +
                "&tt=" + total.ToString("0.000000", System.Globalization.CultureInfo.InvariantCulture) + "&id=" + uuid;

            var doc = new XmlDocument();
            var envelope = doc.CreateElement("s", "Envelope", NsSoap);
            doc.AppendChild(envelope);
            envelope.AppendChild(doc.CreateElement("s", "Header", NsSoap));
            var body = doc.CreateElement("s", "Body", NsSoap);
            envelope.AppendChild(body);
            var consulta = doc.CreateElement(null, "Consulta", NsTempuri);
            body.AppendChild(consulta);
            var expresionEl = doc.CreateElement(null, "expresionImpresa", NsTempuri);
            expresionEl.InnerText = expresion;
            consulta.AppendChild(expresionEl);

            using (var http = new SoapHttp(TimeoutPeticion))
            {
                var contenido = new StringContent(doc.OuterXml, Encoding.UTF8, "text/xml");
                contenido.Headers.Remove("Content-Type");
                contenido.Headers.TryAddWithoutValidation("Content-Type", "text/xml; charset=\"utf-8\"");
                http.DefaultRequestHeaders.TryAddWithoutValidation("SOAPAction", "\"" + SoapActionConsultaEstatus + "\"");

                HttpResponseMessage resp;
                try
                {
                    resp = await http.PostAsync(UrlConsultaEstatus, contenido).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    return new SatConsultaEstatusResultado { Exito = false, Error = "Error de red: " + ex.Message };
                }

                string cuerpoResp = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                {
                    return new SatConsultaEstatusResultado
                    {
                        Exito = false,
                        Error = "HTTP " + (int)resp.StatusCode + " " + resp.StatusCode,
                        RespuestaCruda = cuerpoResp
                    };
                }

                try
                {
                    var respDoc = new XmlDocument();
                    respDoc.LoadXml(cuerpoResp);

                    string Leer(string nombreLocal)
                    {
                        foreach (XmlElement el in respDoc.GetElementsByTagName("*"))
                            if (el.LocalName == nombreLocal) return el.InnerText;
                        return null;
                    }

                    string estado = Leer("Estado");
                    if (string.IsNullOrEmpty(estado))
                    {
                        return new SatConsultaEstatusResultado
                        {
                            Exito = false,
                            Error = "Sin <Estado> en la respuesta.",
                            RespuestaCruda = cuerpoResp
                        };
                    }

                    return new SatConsultaEstatusResultado
                    {
                        Exito = true,
                        Estado = estado,
                        EsCancelable = Leer("EsCancelable"),
                        EstatusCancelacion = Leer("EstatusCancelacion"),
                        CodigoEstatus = Leer("CodigoEstatus"),
                        ValidacionEFOS = Leer("ValidacionEFOS"),
                        RespuestaCruda = cuerpoResp
                    };
                }
                catch (Exception ex)
                {
                    return new SatConsultaEstatusResultado { Exito = false, Error = "No se pudo parsear la respuesta: " + ex.Message, RespuestaCruda = cuerpoResp };
                }
            }
        }
    }

    internal sealed class SatDescargaResultado
    {
        public bool Exito;
        // true si se alcanzo a parsear una respuesta SOAP real del SAT (con CodEstatus), exitosa
        // o no -- hasta donde se ha confirmado en vivo, eso implica que el intento SI cuenta
        // contra el limite de 2 descargas del paquete. false en fallas de red/HTTP antes de eso,
        // donde es mas seguro asumir que no se gasto un intento real.
        public bool RespuestaSatRecibida;
        public string CodEstatus;
        public string Mensaje;
        public byte[] PaqueteZip;
        public string Error;
        public string RespuestaCruda;
    }

    internal sealed class SatConsultaEstatusResultado
    {
        public bool Exito;
        public string Estado; // "Vigente" / "Cancelado" / "No Encontrado" (valores publicos conocidos, sin enum en el XSD)
        public string EsCancelable;
        public string EstatusCancelacion;
        public string CodigoEstatus;
        public string ValidacionEFOS;
        public string Error;
        public string RespuestaCruda;
    }

    internal sealed class SatVerificaSolicitudResultado
    {
        public bool Exito;
        // EstadoSolicitud (documentado por el SAT): 1=Aceptada, 2=EnProceso, 3=Terminada, 4=Error, 5=Rechazada, 6=Vencida
        public string EstadoSolicitud;
        public string CodigoEstadoSolicitud;
        public string CodEstatus;
        public string NumeroCFDIs;
        public string Mensaje;
        public System.Collections.Generic.List<string> IdsPaquetes = new System.Collections.Generic.List<string>();
        public string Error;
        public string RespuestaCruda;
    }
}
