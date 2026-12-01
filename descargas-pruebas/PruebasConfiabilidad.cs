using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using BrosLMV.Descargas.Cola;
using BrosLMV.Descargas.Datos;
using Xunit;

namespace BrosLMV.Descargas.Pruebas
{
    // Regla numero uno: que nunca falte un XML. Desfase de solicitudes, freno, guardado sin perdidas y ADD. Todo dato es ficticio.

    public class DesfaseSolicitudTests
    {
        private static readonly DateTime Ahora = new DateTime(2026, 11, 30, 18, 0, 0);
        private static readonly DateTime Desde = new DateTime(2026, 11, 1);
        private static readonly DateTime Hasta = new DateTime(2026, 11, 30, 23, 59, 59);

        [Fact]
        public void RangoNuncaUsado_SeRegresaIgual()
        {
            var v = DesfaseSolicitud.ElegirVariante(Desde, Hasta, Ahora, new List<(DateTime, DateTime)>());
            Assert.Equal((Desde, Hasta), v);
        }

        [Fact]
        public void RangoYaUsado_PrimeroMueveElInicioUnSegundo_SinAchicar()
        {
            var v = DesfaseSolicitud.ElegirVariante(Desde, Hasta, Ahora, new[] { (Desde, Hasta) });
            Assert.Equal(Desde.AddSeconds(-1), v.Desde);
            Assert.Equal(Hasta, v.Hasta); // el fin ya es 23:59:59 de hoy: no hay a donde crecer
        }

        [Fact]
        public void FinMasTempranoQueAhora_CreceSegundoAsegundo_EnElOrdenPrometido()
        {
            var d = new DateTime(2026, 11, 10);
            var h = new DateTime(2026, 11, 10, 10, 0, 0);
            var usadas = new List<(DateTime, DateTime)> { (d, h) };
            var esperadas = new[]
            {
                (d.AddSeconds(-1), h), (d.AddSeconds(-1), h.AddSeconds(1)),
                (d.AddSeconds(-2), h.AddSeconds(1)), (d.AddSeconds(-2), h.AddSeconds(2)),
                (d.AddSeconds(-3), h.AddSeconds(2)),
            };
            foreach (var esperada in esperadas)
            {
                var v = DesfaseSolicitud.ElegirVariante(d, h, Ahora, usadas);
                Assert.Equal(esperada, v);
                usadas.Add(v);
            }
        }

        [Fact]
        public void MuchasVariantes_SiempreContienenAlOriginal_NuncaSeRepiten_NuncaPasanDeAhoraNiDelDia()
        {
            // Casos: mes cerrado, hoy, fin a media manana, fin ya pasado de la hora actual.
            var casos = new[]
            {
                (new DateTime(2026, 9, 1), new DateTime(2026, 9, 30, 23, 59, 59)),
                (new DateTime(2026, 11, 30), new DateTime(2026, 11, 30, 23, 59, 59)),
                (new DateTime(2026, 11, 20), new DateTime(2026, 11, 20, 10, 30, 0)),
                (new DateTime(2026, 11, 30), new DateTime(2026, 11, 30, 20, 0, 0)), // fin en el futuro respecto de Ahora
                (new DateTime(2026, 1, 1), new DateTime(2026, 11, 30)),              // fecha sin hora
            };
            foreach (var (d, h) in casos)
            {
                var usadas = new List<(DateTime, DateTime)>();
                var vistas = new HashSet<(DateTime, DateTime)>();
                for (int i = 0; i < 200; i++)
                {
                    var v = DesfaseSolicitud.ElegirVariante(d, h, Ahora, usadas);
                    Assert.True(vistas.Add(v), "variante repetida: " + v);
                    Assert.True(v.Desde <= d, "el inicio no puede avanzar");
                    Assert.True(v.Hasta >= h, "el fin no puede achicarse");
                    Assert.True(v.Hasta <= (h > Ahora ? h : (Ahora < h.Date.AddDays(1).AddSeconds(-1) ? Ahora : h.Date.AddDays(1).AddSeconds(-1))) || v.Hasta == h,
                        "el fin no puede pasar de ahora ni del dia: " + v.Hasta);
                    Assert.True(v.Hasta.Date <= h.Date, "el fin no puede caer en el dia siguiente");
                    usadas.Add(v);
                }
            }
        }

        [Fact]
        public void FinIgualAHoy_SoloSeMueveElInicio()
        {
            var h = new DateTime(2026, 11, 30, 23, 59, 59);
            var usadas = new List<(DateTime, DateTime)> { (Desde, h) };
            for (int i = 0; i < 20; i++)
            {
                var v = DesfaseSolicitud.ElegirVariante(Desde, h, Ahora, usadas);
                Assert.Equal(h, v.Hasta);
                usadas.Add(v);
            }
        }

        [Fact]
        public void FraccionesDeSegundo_SeIgnoran_AlComparar()
        {
            var conFraccion = Desde.AddTicks(1234);
            var v = DesfaseSolicitud.ElegirVariante(Desde, Hasta, Ahora, new[] { (conFraccion, Hasta) });
            Assert.NotEqual((Desde, Hasta), v);
        }

        [Theory]
        [InlineData("5002", "", true)]
        [InlineData("", "Se han agotado las solicitudes de por vida", true)]
        [InlineData("5003", "Se han agotado las solicitudes de por vida con los mismos parametros", true)]
        [InlineData("301", "XML mal formado", false)]
        [InlineData("", "", false)]
        public void EsRechazoPorRepetido_ReconoceLosCasosDelSat(string cod, string msg, bool esperado)
            => Assert.Equal(esperado, DesfaseSolicitud.EsRechazoPorRepetido(cod, msg));

        [Fact]
        public void DiasCompletos_UnaVarianteNoTapaElDiaAnterior()
        {
            // inicio un segundo antes de la medianoche del dia 10: el dia 9 NO queda cubierto, el 10 si
            var r = Huecos.DiasCompletos(new DateTime(2026, 11, 10).AddSeconds(-1), new DateTime(2026, 11, 10, 23, 59, 59));
            Assert.Equal((new DateTime(2026, 11, 10), new DateTime(2026, 11, 10)), r.Value);
            // rango normal
            var normal = Huecos.DiasCompletos(new DateTime(2026, 11, 1), new DateTime(2026, 11, 30, 23, 59, 59));
            Assert.Equal((new DateTime(2026, 11, 1), new DateTime(2026, 11, 30)), normal.Value);
            // un rango de menos de un dia completo no cubre ninguno
            Assert.Null(Huecos.DiasCompletos(new DateTime(2026, 11, 10, 8, 0, 0), new DateTime(2026, 11, 10, 20, 0, 0)));
        }

        [Fact]
        public void Freno_SoloActivoConLaRachaCompletaYDentroDeLaPausa()
        {
            var ultimo = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);
            Assert.False(FrenoRechazos.Evaluar(FrenoRechazos.Umbral - 1, ultimo, ultimo.AddMinutes(1)).Activo);
            var (activo, hasta) = FrenoRechazos.Evaluar(FrenoRechazos.Umbral, ultimo, ultimo.AddMinutes(1));
            Assert.True(activo);
            Assert.Equal(ultimo.AddHours(FrenoRechazos.HorasPausa), hasta);
            // pasada la pausa vuelve a intentar (nunca bloquea para siempre)
            Assert.False(FrenoRechazos.Evaluar(50, ultimo, ultimo.AddHours(FrenoRechazos.HorasPausa).AddMinutes(1)).Activo);
        }
    }

    public class ConfiabilidadBdTests : IClassFixture<BaseDesechable>, IDisposable
    {
        private readonly BaseDesechable _bd;
        private readonly string _tmp = Path.Combine(Path.GetTempPath(), "confiabilidad_" + Guid.NewGuid().ToString("N"));
        public ConfiabilidadBdTests(BaseDesechable bd) { _bd = bd; Directory.CreateDirectory(_tmp); }
        public void Dispose() { try { Directory.Delete(_tmp, true); } catch { } }

        private const string RfcEmpresa = "AAA010101AAA";

        private static string Cfdi(Guid uuid, string emisor, string receptor, string serie = "F") =>
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
            "<cfdi:Comprobante xmlns:cfdi=\"http://www.sat.gob.mx/cfd/4\" xmlns:tfd=\"http://www.sat.gob.mx/TimbreFiscalDigital\" Version=\"4.0\" Serie=\"" + serie + "\" Folio=\"7\" " +
            "Fecha=\"2026-03-15T10:00:00\" FormaPago=\"03\" MetodoPago=\"PUE\" SubTotal=\"100.00\" Moneda=\"MXN\" Total=\"116.00\" TipoDeComprobante=\"I\">" +
            "<cfdi:Emisor Rfc=\"" + emisor + "\" Nombre=\"Emisor Ficticio\" RegimenFiscal=\"601\"/>" +
            "<cfdi:Receptor Rfc=\"" + receptor + "\" Nombre=\"Receptor Ficticio\" UsoCFDI=\"G03\"/>" +
            "<cfdi:Conceptos><cfdi:Concepto ClaveProdServ=\"01010101\" Cantidad=\"1\" ClaveUnidad=\"H87\" Descripcion=\"Servicio\" ValorUnitario=\"100.00\" Importe=\"100.00\" ObjetoImp=\"02\"/></cfdi:Conceptos>" +
            "<cfdi:Complemento><tfd:TimbreFiscalDigital Version=\"1.1\" UUID=\"" + uuid.ToString().ToUpperInvariant() + "\" FechaTimbrado=\"2026-03-15T10:00:05\" RfcProvCertif=\"SPR010101AAA\"/></cfdi:Complemento>" +
            "</cfdi:Comprobante>";

        private static byte[] Zip(params (string nombre, string contenido)[] entradas)
        {
            using (var ms = new MemoryStream())
            {
                using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
                    foreach (var (n, c) in entradas)
                        using (var w = new StreamWriter(z.CreateEntry(n).Open())) w.Write(c);
                return ms.ToArray();
            }
        }

        private static SolicitudPendiente Sol(string id, string tipoSolicitud = "CFDI", string origen = "Automatica") =>
            new SolicitudPendiente { IdSolicitud = id, RfcSolicitante = RfcEmpresa, Tipo = "Recibidos", TipoSolicitud = tipoSolicitud, Estatus = "Terminada", Origen = origen };

        // ---- Variantes usadas / desfase contra la base ----

        [Fact]
        public void VariantesUsadas_IncluyenAceptadasYRechazadas_YElDesfaseLasEvita()
        {
            if (!_bd.Disponible) return;
            var d = new DateTime(2025, 5, 1); var h = new DateTime(2025, 5, 31, 23, 59, 59);
            BrosSatDb.RegistrarSolicitud(_bd.Conn, "v-1", BaseDesechable.Rfc, "Recibidos", d, h, "Automatica");
            BrosSatDb.RegistrarIntentoFallido(_bd.Conn, BaseDesechable.Rfc, "Recibidos", d.AddSeconds(-1), h, "Automatica", "CFDI", "5002", "Se han agotado las solicitudes de por vida");
            // un intento que nunca llego al SAT (sin CodEstatus) NO cuenta como variante usada
            BrosSatDb.RegistrarIntentoFallido(_bd.Conn, BaseDesechable.Rfc, "Recibidos", d.AddSeconds(-2), h, "Automatica", "CFDI", null, "Error de red");

            var usadas = BrosSatDb.ObtenerVariantesUsadas(_bd.Conn, BaseDesechable.Rfc, "CFDI", "Recibidos", d, h);
            Assert.Contains((d, h), usadas);
            Assert.Contains((d.AddSeconds(-1), h), usadas);
            Assert.DoesNotContain((d.AddSeconds(-2), h), usadas);

            var v = DesfaseSolicitud.ElegirVariante(d, h, new DateTime(2026, 11, 30), usadas);
            Assert.Equal((d.AddSeconds(-2), h), v);
        }

        [Fact]
        public void VarianteConInicioEnElDiaAnterior_NoTapaElDiaAnteriorEnLaCobertura()
        {
            if (!_bd.Disponible) return;
            var d = new DateTime(2025, 6, 10); var h = new DateTime(2025, 6, 10, 23, 59, 59);
            BrosSatDb.RegistrarSolicitud(_bd.Conn, "cob-1", BaseDesechable.Rfc, "Emitidos", d.AddSeconds(-1), h, "Automatica");
            BrosSatDb.ActualizarEstatusSolicitud(_bd.Conn, "cob-1", "Terminada", 1);
            var cubiertos = BrosSatDb.ObtenerRangosCubiertos(_bd.Conn, BaseDesechable.Rfc, "CFDI", "Emitidos");
            var hueco = Huecos.PrimerHueco(cubiertos, new DateTime(2025, 6, 9), new DateTime(2025, 6, 10));
            Assert.Equal(new DateTime(2025, 6, 9), hueco.Value.Desde); // el dia 9 sigue sin cubrir
            Assert.Equal(new DateTime(2025, 6, 9), hueco.Value.Hasta);
        }

        // ---- Freno ----

        [Fact]
        public void Freno_RachaDeRechazosDelSat_SeCortaConUnaSolicitudAceptada_YIgnoraErroresDeRed()
        {
            if (!_bd.Disponible) return;
            const string rfc = "FRE010101FRE";
            for (int i = 0; i < FrenoRechazos.Umbral; i++)
                BrosSatDb.RegistrarIntentoFallido(_bd.Conn, rfc, "Recibidos", new DateTime(2025, 1, 1).AddSeconds(-i), new DateTime(2025, 1, 31, 23, 59, 59), "Automatica", "CFDI", "5002", "x");
            BrosSatDb.RegistrarIntentoFallido(_bd.Conn, rfc, "Recibidos", new DateTime(2025, 2, 1), new DateTime(2025, 2, 28), "Automatica", "CFDI", null, "Error de red"); // no cuenta ni corta

            var (n, ultimo) = BrosSatDb.ObtenerRachaDeRechazos(_bd.Conn, rfc, "Recibidos", "CFDI");
            Assert.Equal(FrenoRechazos.Umbral, n);
            Assert.True(FrenoRechazos.Evaluar(n, ultimo, DateTime.UtcNow).Activo);
            // otro tipo de solicitud / direccion no se frena
            Assert.Equal(0, BrosSatDb.ObtenerRachaDeRechazos(_bd.Conn, rfc, "Emitidos", "CFDI").Consecutivos);
            Assert.Equal(0, BrosSatDb.ObtenerRachaDeRechazos(_bd.Conn, rfc, "Recibidos", "Metadata").Consecutivos);

            // el aviso se escribe una sola vez por pausa
            Assert.True(FrenoRechazos.Activo(_bd.Conn, rfc, "Recibidos", "CFDI", "Prueba"));
            string marca = BrosSatDb.LeerEstadoTexto(_bd.Conn, "Freno|" + rfc + "|R|C");
            Assert.NotNull(marca);
            Assert.True(FrenoRechazos.Activo(_bd.Conn, rfc, "Recibidos", "CFDI", "Prueba"));
            Assert.Equal(marca, BrosSatDb.LeerEstadoTexto(_bd.Conn, "Freno|" + rfc + "|R|C"));

            // una solicitud aceptada corta la racha
            BrosSatDb.RegistrarSolicitud(_bd.Conn, "fre-ok", rfc, "Recibidos", new DateTime(2025, 3, 1), new DateTime(2025, 3, 31, 23, 59, 59), "Automatica");
            Assert.Equal(0, BrosSatDb.ObtenerRachaDeRechazos(_bd.Conn, rfc, "Recibidos", "CFDI").Consecutivos);
            Assert.False(FrenoRechazos.Activo(_bd.Conn, rfc, "Recibidos", "CFDI", "Prueba"));
        }

        // ---- A/B: ningun CFDI perdido ----

        [Fact]
        public async Task XmlQueFallaAlGuardar_NoSeDaPorBueno_YSeRecuperaAlReprocesarElMismoZip()
        {
            if (!_bd.Disponible) return;
            string carpeta = Path.Combine(_tmp, "xml_a");
            var bueno = Guid.NewGuid(); var roto = Guid.NewGuid(); var ilegible = Guid.NewGuid();
            // 'roto': la Serie no cabe en la columna (error de SQL DESPUES de escribir el archivo); 'ilegible': XML mal formado
            string serieLarga = new string('S', 60);
            var zip = Zip(("bueno.xml", Cfdi(bueno, "BBB010101BBB", RfcEmpresa)), ("roto.xml", Cfdi(roto, "BBB010101BBB", RfcEmpresa, serieLarga)), ("ilegible.xml", "<esto no es un cfdi"));

            var s = Sol("sol-a");
            var res = await SolicitudWorker.ProcesarPaqueteAsync(_bd.Conn, zip, "paq-a", s, false, carpeta, "Plana", "{UUID}", null, null, null, false);

            Assert.Null(res.ErrorZip);
            Assert.Equal(1, res.Nuevos);
            Assert.Equal(2, res.Fallos.Count);
            Assert.Contains(res.Fallos, f => f.Contains("roto.xml") && f.Contains(roto.ToString().ToUpperInvariant())); // dice cual archivo y UUID
            Assert.Contains(res.Fallos, f => f.Contains("ilegible.xml"));
            Assert.Equal(1, _bd.Escalar<int>("SELECT COUNT(*) FROM CfdiRecibido WHERE UUID='" + bueno + "'"));
            Assert.Equal(0, _bd.Escalar<int>("SELECT COUNT(*) FROM CfdiRecibido WHERE UUID='" + roto + "'"));
            Assert.True(File.Exists(Path.Combine(carpeta, roto.ToString() + ".xml"))); // quedo en disco: lo recoge el barrido de huerfanos

            // El estado del paquete lo deja pendiente, SIN gastar el segundo intento de descarga del SAT
            BrosSatDb.RegistrarSolicitud(_bd.Conn, "sol-a", RfcEmpresa, "Recibidos", new DateTime(2025, 7, 1), new DateTime(2025, 7, 31, 23, 59, 59), "Automatica");
            BrosSatDb.ActualizarEstatusSolicitud(_bd.Conn, "sol-a", "Terminada", 3);
            BrosSatDb.RegistrarPaquetesDetectados(_bd.Conn, "sol-a", new[] { "paq-a" });
            BrosSatDb.RegistrarPaquete(_bd.Conn, "sol-a", "paq-a", error: null);               // el SAT ya conto su descarga
            BrosSatDb.MarcarProcesoPaquete(_bd.Conn, "sol-a", "paq-a", pendiente: true, error: "2 XML sin guardar", sumarIntento: true);
            Assert.Contains("paq-a", BrosSatDb.ObtenerPaquetesSinDescargar(_bd.Conn, "sol-a"));
            Assert.Contains(BrosSatDb.ObtenerSolicitudesPendientes(_bd.Conn, RfcEmpresa), p => p.IdSolicitud == "sol-a");
            var (pend, intentos, veces) = BrosSatDb.ObtenerProcesoPaquete(_bd.Conn, "sol-a", "paq-a");
            Assert.True(pend); Assert.Equal(1, intentos); Assert.Equal(1, veces);
            // sigue contando como cubierto (el ZIP esta guardado y se reprocesa)
            Assert.Contains(BrosSatDb.ObtenerRangosCubiertos(_bd.Conn, RfcEmpresa, "CFDI", "Recibidos"), r => r.Desde == new DateTime(2025, 7, 1));

            // Se corrige el problema (columna amplia) y se reprocesa el MISMO zip: ya no falla el que estaba roto
            _bd.Ejecutar("ALTER TABLE CfdiRecibido ALTER COLUMN Serie NVARCHAR(100) NULL");
            var zip2 = Zip(("bueno.xml", Cfdi(bueno, "BBB010101BBB", RfcEmpresa)), ("roto.xml", Cfdi(roto, "BBB010101BBB", RfcEmpresa, serieLarga)));
            var res2 = await SolicitudWorker.ProcesarPaqueteAsync(_bd.Conn, zip2, "paq-a", s, false, carpeta, "Plana", "{UUID}", null, null, null, true);
            Assert.Empty(res2.Fallos);
            Assert.Equal(1, res2.Nuevos); // solo el que faltaba
            Assert.Equal(1, _bd.Escalar<int>("SELECT COUNT(*) FROM CfdiRecibido WHERE UUID='" + roto + "'"));
            Assert.Equal(1, Directory.GetFiles(carpeta, roto.ToString() + "*.xml").Length); // sin duplicados con sufijo
            Assert.Equal(1, _bd.Escalar<int>("SELECT COUNT(*) FROM CfdiConcepto c JOIN CfdiRecibido r ON r.CfdiID=c.CfdiID WHERE r.UUID='" + roto + "'"));

            BrosSatDb.MarcarProcesoPaquete(_bd.Conn, "sol-a", "paq-a", pendiente: false, error: null, sumarIntento: false);
            Assert.DoesNotContain("paq-a", BrosSatDb.ObtenerPaquetesSinDescargar(_bd.Conn, "sol-a"));
        }

        [Fact]
        public void PaqueteAbandonadoTrasVariosIntentos_DejaDeContarComoCubierto_YSeVuelveAPedir()
        {
            if (!_bd.Disponible) return;
            BrosSatDb.RegistrarSolicitud(_bd.Conn, "sol-ab", "ABA010101ABA", "Recibidos", new DateTime(2025, 8, 1), new DateTime(2025, 8, 31, 23, 59, 59), "Automatica");
            BrosSatDb.ActualizarEstatusSolicitud(_bd.Conn, "sol-ab", "Terminada", 2);
            BrosSatDb.RegistrarPaquetesDetectados(_bd.Conn, "sol-ab", new[] { "paq-ab" });
            BrosSatDb.RegistrarPaquete(_bd.Conn, "sol-ab", "paq-ab", error: null);
            BrosSatDb.MarcarProcesoPaquete(_bd.Conn, "sol-ab", "paq-ab", pendiente: true, error: "1 XML sin guardar", sumarIntento: true);
            Assert.Single(BrosSatDb.ObtenerRangosCubiertos(_bd.Conn, "ABA010101ABA", "CFDI", "Recibidos"));
            BrosSatDb.MarcarProcesoPaquete(_bd.Conn, "sol-ab", "paq-ab", pendiente: false, error: "1 XML sin guardar", sumarIntento: true); // se dejo de reprocesar
            Assert.Empty(BrosSatDb.ObtenerRangosCubiertos(_bd.Conn, "ABA010101ABA", "CFDI", "Recibidos"));
        }

        [Fact]
        public void ZipPerdidoYSinDescargasRestantes_SeMarcaParaRedescargaSinGastarIntentos()
        {
            if (!_bd.Disponible) return;
            BrosSatDb.RegistrarSolicitud(_bd.Conn, "sol-zp", "ZZP010101ZZP", "Recibidos", new DateTime(2025, 9, 1), new DateTime(2025, 9, 30, 23, 59, 59), "Automatica");
            BrosSatDb.RegistrarPaquetesDetectados(_bd.Conn, "sol-zp", new[] { "paq-zp" });
            BrosSatDb.RegistrarPaquete(_bd.Conn, "sol-zp", "paq-zp", error: null);
            BrosSatDb.MarcarProcesoPaquete(_bd.Conn, "sol-zp", "paq-zp", pendiente: true, error: "x", sumarIntento: true);
            BrosSatDb.MarcarPaqueteParaRedescarga(_bd.Conn, "sol-zp", "paq-zp", "El ZIP guardado se perdio");
            var (pend, _, veces) = BrosSatDb.ObtenerProcesoPaquete(_bd.Conn, "sol-zp", "paq-zp");
            Assert.False(pend);
            Assert.Equal(1, veces); // no se sumo ninguna descarga
            Assert.Contains("paq-zp", BrosSatDb.ObtenerPaquetesSinDescargar(_bd.Conn, "sol-zp")); // VecesDescargado < 2 con error: se vuelve a pedir
        }

        [Fact]
        public async Task Metadata_ErrorEnUnRegistro_NoTiraElPaquete_NiSeReportaComoZipInvalido()
        {
            if (!_bd.Disponible) return;
            string carpeta = Path.Combine(_tmp, "xml_m");
            string u1 = Guid.NewGuid().ToString().ToUpperInvariant(), u2 = Guid.NewGuid().ToString().ToUpperInvariant();
            // Segunda linea con un RFC enorme: no cabe en la columna y el INSERT falla solo para ese registro
            string cab = "Uuid~RfcEmisor~NombreEmisor~RfcReceptor~NombreReceptor~RfcPac~FechaEmision~FechaCertificacionSat~Monto~EfectoComprobante~Estatus~FechaCancelacion";
            string l1 = u1 + "~AAA010101AAA~Emisor~" + RfcEmpresa + "~Receptor~SPR010101AAA~2026-03-15T10:00:00~2026-03-15T10:00:05~116.00~I~1~";
            string l2 = u2 + "~" + new string('X', 400) + "~Emisor~" + RfcEmpresa + "~Receptor~SPR010101AAA~2026-03-15T10:00:00~2026-03-15T10:00:05~116.00~I~1~";
            BrosSatDb.RegistrarSolicitud(_bd.Conn, "sol-m", RfcEmpresa, "Recibidos", new DateTime(2026, 3, 1), new DateTime(2026, 3, 31, 23, 59, 59), "Automatica", "Metadata");
            var res = await SolicitudWorker.ProcesarPaqueteAsync(_bd.Conn, Zip(("meta.txt", cab + "\n" + l1 + "\n" + l2)), "paq-m", Sol("sol-m", "Metadata"), true, carpeta, "Plana", "{UUID}", null, null, null, false);
            Assert.Null(res.ErrorZip);
            Assert.Equal(1, res.Nuevos);
            Assert.Single(res.Fallos);
            Assert.Equal(1, _bd.Escalar<int>("SELECT COUNT(*) FROM CfdiMetadata WHERE UUID='" + u1 + "'"));
        }

        [Fact]
        public void BarridoDeHuerfanos_ImportaXmlQueEstanEnDiscoYNoEnLaBase_YNoDuplica()
        {
            if (!_bd.Disponible) return;
            string carpeta = Path.Combine(_tmp, "xml_h");
            Directory.CreateDirectory(Path.Combine(carpeta, "2026", "03"));
            Directory.CreateDirectory(Path.Combine(carpeta, "_paquetes"));
            var huerfano = Guid.NewGuid(); var ajeno = Guid.NewGuid(); var internoIgnorado = Guid.NewGuid();
            File.WriteAllText(Path.Combine(carpeta, "2026", "03", "factura.xml"), Cfdi(huerfano, "BBB010101BBB", "HUE010101HUE"));
            File.WriteAllText(Path.Combine(carpeta, "2026", "03", "otro.xml"), Cfdi(ajeno, "BBB010101BBB", "CCC010101CCC"));
            File.WriteAllText(Path.Combine(carpeta, "_paquetes", "x.xml"), Cfdi(internoIgnorado, "BBB010101BBB", "HUE010101HUE"));
            var empresa = new EmpresaFila { RFC = "HUE010101HUE", Nombre = "Prueba", Activa = true, CarpetaXml = carpeta, EstructuraCarpetas = "AnioMes", PlantillaNombreArchivo = "{UUID}" };

            Assert.Equal(1, RecuperadorHuerfanos.Barrer(_bd.Conn, empresa, ignorarPeriodicidad: true));
            Assert.Equal(1, _bd.Escalar<int>("SELECT COUNT(*) FROM CfdiRecibido WHERE UUID='" + huerfano + "'"));
            Assert.Equal(0, _bd.Escalar<int>("SELECT COUNT(*) FROM CfdiRecibido WHERE UUID='" + ajeno + "'"));          // de otra empresa: no se toca
            Assert.Equal(0, _bd.Escalar<int>("SELECT COUNT(*) FROM CfdiRecibido WHERE UUID='" + internoIgnorado + "'")); // carpeta interna: se ignora
            Assert.Equal(0, RecuperadorHuerfanos.Barrer(_bd.Conn, empresa, ignorarPeriodicidad: true));                  // segunda vez: nada que hacer
            Assert.Equal(0, RecuperadorHuerfanos.Barrer(_bd.Conn, empresa));                                              // y respeta la hora de espera
        }

        [Fact]
        public void RutaDeArchivo_ConElMismoContenido_ReutilizaElArchivoEnVezDeDuplicar()
        {
            string carpeta = Path.Combine(_tmp, "xml_r");
            Directory.CreateDirectory(carpeta);
            var c = new CfdiParseado { UUID = Guid.NewGuid(), FechaEmision = new DateTime(2026, 1, 1) };
            string r1 = OrganizadorArchivos.ResolverRutaArchivo(carpeta, "{UUID}", c, "<a/>");
            File.WriteAllText(r1, "<a/>");
            Assert.Equal(r1, OrganizadorArchivos.ResolverRutaArchivo(carpeta, "{UUID}", c, "<a/>"));
            Assert.NotEqual(r1, OrganizadorArchivos.ResolverRutaArchivo(carpeta, "{UUID}", c, "<b/>")); // contenido distinto: sufijo, nunca pisa a otro
        }

        // ---- G: ADD ----

        [Fact]
        public void Add_RechazadosSeRecuerdan_YElSelloCambiaConXmlNuevos()
        {
            if (!_bd.Disponible) return;
            string dsl = "dsl-prueba";
            var u = Guid.NewGuid();
            var fecha = new DateTime(2026, 5, 5, 10, 0, 0);
            BrosSatDb.RegistrarAddRechazada(_bd.Conn, dsl, u, fecha, 1234);
            BrosSatDb.RegistrarAddRechazada(_bd.Conn, dsl, u, fecha, 1234);
            var d = BrosSatDb.ObtenerAddRechazadas(_bd.Conn, dsl);
            Assert.Equal(1, d.Count);
            Assert.Equal(fecha, d[u].ArchivoFecha);
            Assert.Equal(1234, d[u].ArchivoTamano);
            Assert.Equal(2, _bd.Escalar<int>("SELECT Intentos FROM AddCargaRechazada WHERE UUID='" + u + "'"));
            Assert.Empty(BrosSatDb.ObtenerAddRechazadas(_bd.Conn, "otra-empresa-add"));
            BrosSatDb.QuitarAddRechazadas(_bd.Conn, dsl, new[] { u });
            Assert.Empty(BrosSatDb.ObtenerAddRechazadas(_bd.Conn, dsl));

            string rfc = "SEL010101SEL";
            string antes = BrosSatDb.ObtenerSelloCfdi(_bd.Conn, rfc);
            var cf = new CfdiParseado { UUID = Guid.NewGuid(), RFCEmisor = rfc, RFCReceptor = "AAA010101AAA", FechaEmision = new DateTime(2026, 1, 1), Total = 1m, TipoComprobante = "I" };
            BrosSatDb.GuardarCfdiRecibido(_bd.Conn, cf, @"C:\falso\x.xml", out _);
            Assert.NotEqual(antes, BrosSatDb.ObtenerSelloCfdi(_bd.Conn, rfc));
        }
    }
}
