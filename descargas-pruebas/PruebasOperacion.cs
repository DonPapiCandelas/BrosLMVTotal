using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using BrosLMV.Descargas.Cola;
using BrosLMV.Descargas.Datos;
using BrosLMV.Descargas.Sat;
using Xunit;

namespace BrosLMV.Descargas.Pruebas
{
    // Estas pruebas cambian estado estatico (rutas de config y de bitacora, cliente HTTP): se corren una a la vez y siempre
    // sobre carpetas temporales. Nunca tocan C:\ProgramData real ni el SAT.
    [CollectionDefinition("Estaticos", DisableParallelization = true)]
    public class EstaticosCollection { }

    internal sealed class CarpetaTemporal : IDisposable
    {
        public string Ruta { get; } = Path.Combine(Path.GetTempPath(), "BrosLMV_prueba_" + Guid.NewGuid().ToString("N"));
        public CarpetaTemporal() { Directory.CreateDirectory(Ruta); }
        public void Dispose() { try { Directory.Delete(Ruta, true); } catch { } }
    }

    [Collection("Estaticos")]
    public class ConfigCifradaTests : IDisposable
    {
        private readonly CarpetaTemporal _tmp = new CarpetaTemporal();
        private const string Cadena = "Server=localhost;Database=BrosSat;User Id=sa;Password=ClaveMuySecreta#1;TrustServerCertificate=True;";

        public ConfigCifradaTests()
        {
            ConfigServicio.RutaPersonalizada = Path.Combine(_tmp.Ruta, "servicio.json");
            ConfigServicio.AplicarAcl = false; // para poder leer de vuelta sin ser administrador (la ACL se prueba aparte)
        }

        public void Dispose()
        {
            ConfigServicio.RutaPersonalizada = null;
            ConfigServicio.AplicarAcl = true;
            _tmp.Dispose();
        }

        [Fact]
        public void Guardar_NoDejaLaContrasenaEnClaro_YCargarLaRecupera()
        {
            new ConfigServicio { CadenaConexion = Cadena, IntervaloSolicitarMinutos = 45 }.Guardar();
            string texto = File.ReadAllText(ConfigServicio.RutaArchivo);
            Assert.DoesNotContain("ClaveMuySecreta", texto);
            Assert.DoesNotContain("Password", texto);
            Assert.Contains("CadenaConexionProtegida", texto);

            var c = ConfigServicio.Cargar();
            Assert.Equal(Cadena, c.CadenaConexion);
            Assert.Equal(45, c.IntervaloSolicitarMinutos);
        }

        [Fact]
        public void FormatoViejoEnClaro_SeUsa_YSeReescribeCifrado()
        {
            File.WriteAllText(ConfigServicio.RutaArchivo,
                "{\n  \"CadenaConexion\": \"" + Cadena.Replace("\\", "\\\\") + "\",\n  \"IntervaloSolicitarMinutos\": 60\n}");

            var c = ConfigServicio.Cargar();
            Assert.Equal(Cadena, c.CadenaConexion);
            Assert.Equal(60, c.IntervaloSolicitarMinutos);

            // Migracion automatica: el archivo ya no trae la contrasena en claro...
            string despues = File.ReadAllText(ConfigServicio.RutaArchivo);
            Assert.DoesNotContain("ClaveMuySecreta", despues);
            Assert.Contains("CadenaConexionProtegida", despues);
            // ...y sigue leyendose igual.
            Assert.Equal(Cadena, ConfigServicio.Cargar().CadenaConexion);
        }

        [Fact]
        public void ValorProtegidoDanado_NoSeDevuelveComoCadena_FallaConMensajeClaro()
        {
            File.WriteAllText(ConfigServicio.RutaArchivo, "{\"CadenaConexionProtegida\": \"dpapi1:AAAABBBBCCCC\"}");
            Assert.Null(ConfigServicio.Cargar());
            Assert.Contains("descifrar", ConfigServicio.UltimoError, StringComparison.OrdinalIgnoreCase);
            var ex = Assert.Throws<InvalidOperationException>(() => ProteccionConfig.Desproteger("dpapi1:AAAABBBBCCCC"));
            Assert.Contains("descifrar", ex.Message);
            Assert.Throws<InvalidOperationException>(() => ProteccionConfig.Desproteger("Server=x;Password=y;")); // texto plano: no es el formato
        }

        [Fact]
        public void DpapiHelper_ConexionComercialIlegible_FallaConErrorClaro()
        {
            // Base64 valido pero no cifrado en este equipo: error claro, nunca se devuelve como cadena.
            var ex = Assert.Throws<InvalidOperationException>(() => DpapiHelper.DescifrarConexionSql(Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 })));
            Assert.Contains("descifrar", ex.Message);
            // Texto plano de instalaciones viejas que parece cadena de conexion: se sigue aceptando.
            Assert.Equal("Server=x;Database=y;", DpapiHelper.DescifrarConexionSql("Server=x;Database=y;"));
            // Ni Base64 ni cadena de conexion: error claro.
            Assert.Throws<InvalidOperationException>(() => DpapiHelper.DescifrarConexionSql("basura sin formato"));
            string ok = Convert.ToBase64String(DpapiHelper.Cifrar("Server=x;Database=y;"));
            Assert.Equal("Server=x;Database=y;", DpapiHelper.DescifrarConexionSql(ok));
        }

        [Fact]
        public void Acl_SoloSystemYAdministradores_SinHerencia()
        {
            ConfigServicio.AplicarAcl = true;
            new ConfigServicio { CadenaConexion = Cadena }.Guardar();

            var seguridad = new FileInfo(ConfigServicio.RutaArchivo).GetAccessControl();
            Assert.True(seguridad.AreAccessRulesProtected, "debe quitar la herencia de la carpeta");
            var sids = seguridad.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
                .Where(r => r.AccessControlType == AccessControlType.Allow).Select(r => r.IdentityReference.Value).ToList();
            Assert.Contains(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null).Value, sids);
            Assert.Contains(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null).Value, sids);
            Assert.DoesNotContain(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null).Value, sids);
            Assert.DoesNotContain(new SecurityIdentifier(WellKnownSidType.WorldSid, null).Value, sids);
            Assert.DoesNotContain(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null).Value, sids);
            Assert.Equal(2, sids.Count);
        }

        [Fact]
        public void EnmascararSecretos_QuitaPasswordYPwd()
        {
            string r = ProteccionConfig.EnmascararSecretos("Data Source=x;User ID=sa;Password=abc;def;Pwd=zzz; Database=y");
            Assert.DoesNotContain("abc", r);
            Assert.DoesNotContain("zzz", r);
            Assert.Contains("Password=********", r);
            Assert.Contains("Database=y", r);
            Assert.Equal("password=********", ProteccionConfig.EnmascararSecretos("password=\"con;punto y coma\""));
        }
    }

    [Collection("Estaticos")]
    public class BitacoraNivelesTests : IDisposable
    {
        private readonly CarpetaTemporal _principal = new CarpetaTemporal();
        private readonly CarpetaTemporal _respaldo = new CarpetaTemporal();
        private readonly long _limiteOriginal = Bitacora.LimiteBytes;

        public BitacoraNivelesTests()
        {
            Bitacora.CarpetaPrincipalPruebas = _principal.Ruta;
            Bitacora.CarpetaRespaldoPruebas = _respaldo.Ruta;
            Bitacora.ReiniciarLimpieza();
        }

        public void Dispose()
        {
            Bitacora.CarpetaPrincipalPruebas = null;
            Bitacora.CarpetaRespaldoPruebas = null;
            Bitacora.LimiteBytes = _limiteOriginal;
            Bitacora.ReiniciarLimpieza();
            _principal.Dispose(); _respaldo.Dispose();
        }

        private string Archivo() => Path.Combine(_principal.Ruta, "broslmv-" + DateTime.Now.ToString("yyyy-MM") + ".log");

        [Fact]
        public void CadaLineaLlevaSuNivel()
        {
            Bitacora.Escribir("todo bien");
            Bitacora.Aviso("ojo con esto");
            Bitacora.EscribirError("se rompio");
            var lineas = File.ReadAllLines(Archivo());
            Assert.Contains("[INFO]", lineas[0]);
            Assert.Contains("[AVISO]", lineas[1]);
            Assert.Contains("[ERROR]", lineas[2]);
            Assert.Equal(NivelBitacora.Info, Bitacora.NivelDeLinea(lineas[0]));
            Assert.Equal(NivelBitacora.Aviso, Bitacora.NivelDeLinea(lineas[1]));
            Assert.Equal(NivelBitacora.Error, Bitacora.NivelDeLinea(lineas[2]));
        }

        [Fact]
        public void NivelDeLinea_ReconoceElFormatoViejo()
        {
            Assert.Equal(NivelBitacora.Error, Bitacora.NivelDeLinea("2026-10-01 10:00:00  ERROR: Salud: AVISO [x] y: z"));
            Assert.Equal(NivelBitacora.Aviso, Bitacora.NivelDeLinea("2026-10-01 10:00:00  AVISO: algo"));
            Assert.Equal(NivelBitacora.Info, Bitacora.NivelDeLinea("2026-10-01 10:00:00  Latido: servicio activo."));
        }

        [Fact]
        public void NuncaQuedaUnaContrasenaEnLaBitacora()
        {
            Bitacora.EscribirError("fallo con Server=x;User Id=sa;Password=NoDebeSalir;Database=y");
            string texto = File.ReadAllText(Archivo());
            Assert.DoesNotContain("NoDebeSalir", texto);
            Assert.Contains("Password=********", texto);
        }

        [Fact]
        public void Rotacion_SiElArchivoPasaDelLimite_SeAbreUnoNuevo()
        {
            Bitacora.LimiteBytes = 300;
            for (int i = 0; i < 30; i++) Bitacora.Escribir("linea numero " + i + " con relleno para ocupar espacio en el archivo");
            string mes = "broslmv-" + DateTime.Now.ToString("yyyy-MM");
            Assert.True(File.Exists(Path.Combine(_principal.Ruta, mes + ".log")));
            Assert.True(File.Exists(Path.Combine(_principal.Ruta, mes + "-2.log")));
            Assert.True(File.Exists(Path.Combine(_principal.Ruta, mes + "-3.log")));
            // Ninguna linea se pierde.
            int total = Directory.GetFiles(_principal.Ruta, "broslmv-*.log").Sum(f => File.ReadAllLines(f).Length);
            Assert.Equal(30, total);
        }

        [Fact]
        public void Retencion_BorraLasDeMasDe12Meses_ConservaLasRecientes()
        {
            var ahora = new DateTime(2026, 11, 30);
            foreach (var nombre in new[] { "broslmv-2025-10.log", "broslmv-2025-10-2.log", "broslmv-2025-11.log", "broslmv-2026-11.log", "otra-cosa.log" })
                File.WriteAllText(Path.Combine(_principal.Ruta, nombre), "x");
            int borrados = Bitacora.BorrarAntiguas(_principal.Ruta, ahora);
            Assert.Equal(2, borrados); // 2025-10 y su -2 (hace 13 meses); 2025-11 es exactamente 12 meses y se conserva
            Assert.False(File.Exists(Path.Combine(_principal.Ruta, "broslmv-2025-10.log")));
            Assert.True(File.Exists(Path.Combine(_principal.Ruta, "broslmv-2025-11.log")));
            Assert.True(File.Exists(Path.Combine(_principal.Ruta, "broslmv-2026-11.log")));
            Assert.True(File.Exists(Path.Combine(_principal.Ruta, "otra-cosa.log")));
        }

        [Fact]
        public void SiLaRutaPrincipalFalla_SeUsaLaDeRespaldo()
        {
            // Una "carpeta" que en realidad es un archivo: no se puede escribir ahi.
            string rota = Path.Combine(_principal.Ruta, "no-es-carpeta");
            File.WriteAllText(rota, "x");
            Bitacora.CarpetaPrincipalPruebas = rota;
            Bitacora.Escribir("llego al respaldo");
            Assert.Contains("llego al respaldo", File.ReadAllText(Path.Combine(_respaldo.Ruta, "broslmv-" + DateTime.Now.ToString("yyyy-MM") + ".log")));
        }

        [Fact]
        public void UltimasLineas_FiltraPorNivel_YRespetaElTope()
        {
            for (int i = 0; i < 10; i++) { Bitacora.Escribir("info " + i); Bitacora.Aviso("aviso " + i); }
            Bitacora.EscribirError("error final");
            var soloProblemas = Bitacora.UltimasLineas(200, NivelBitacora.Aviso);
            Assert.Equal(11, soloProblemas.Count);
            Assert.DoesNotContain(soloProblemas, l => l.Contains("info "));
            Assert.Contains("error final", soloProblemas.Last());
            Assert.Equal(3, Bitacora.UltimasLineas(3, NivelBitacora.Aviso).Count);
        }
    }

    public class SaludRegistroTests
    {
        private static (string Empresa, string Nivel, string Tema, string Detalle) H(string nivel, string tema, string detalle) => ("Empresa Uno", nivel, tema, detalle);

        [Fact]
        public void HallazgoNuevo_SeAnotaUnaVez_YNoSeRepiteCadaHora()
        {
            var r = new SaludRegistro();
            var lista = new[] { H("AVISO", "Cobertura Recibidos", "5 dia(s) sin cubrir"), H("CRITICO", "e.firma", "Vence en 3 dia(s)") };
            var primera = r.Procesar(lista);
            Assert.Equal(2, primera.Count);
            Assert.All(primera, c => Assert.Equal(TipoCambioSalud.Nuevo, c.Tipo));
            for (int hora = 0; hora < 24; hora++) Assert.Empty(r.Procesar(lista)); // el mismo hallazgo todo el dia: cero renglones
        }

        [Fact]
        public void SoloLosCriticosNuevos_VanAlRegistroDeEventos()
        {
            var r = new SaludRegistro();
            var cambios = r.Procesar(new[] { H("AVISO", "Cobertura", "5 dia(s)"), H("CRITICO", "e.firma", "Vencio") });
            Assert.False(cambios.Single(c => c.Nivel == "AVISO").EsParaRegistroDeEventos);
            Assert.True(cambios.Single(c => c.Nivel == "CRITICO").EsParaRegistroDeEventos);
            Assert.False(cambios.Single(c => c.Nivel == "AVISO").EsError);
        }

        [Fact]
        public void CambioPequenoDeConteo_NoHaceRuido_PeroUnoRelevanteSi()
        {
            var r = new SaludRegistro();
            r.Procesar(new[] { H("AVISO", "Comercial", "100 CFDI descargados todavia no estan en Comercial.") });
            Assert.Empty(r.Procesar(new[] { H("AVISO", "Comercial", "104 CFDI descargados todavia no estan en Comercial.") }));
            Assert.Empty(r.Procesar(new[] { H("AVISO", "Comercial", "140 CFDI descargados todavia no estan en Comercial.") })); // +36 de 104: < 52
            var grande = r.Procesar(new[] { H("AVISO", "Comercial", "400 CFDI descargados todavia no estan en Comercial.") });
            Assert.Single(grande);
            Assert.Equal(TipoCambioSalud.Cambio, grande[0].Tipo);
        }

        [Fact]
        public void CambioDeNivelOTexto_SeAnota_YElEscaloACriticoVaAlRegistroDeEventos()
        {
            var r = new SaludRegistro();
            r.Procesar(new[] { H("AVISO", "Servicio", "Sin latido desde hace 10 min.") });
            var sube = r.Procesar(new[] { H("CRITICO", "Servicio", "Sin latido desde hace 40 min.") });
            Assert.Single(sube);
            Assert.True(sube[0].EsParaRegistroDeEventos);
            var otroTexto = r.Procesar(new[] { H("CRITICO", "Servicio", "El servicio esta detenido.") });
            Assert.Single(otroTexto);
            Assert.False(otroTexto[0].EsParaRegistroDeEventos); // ya era critico: no se vuelve a mandar al visor de eventos
        }

        [Fact]
        public void HallazgoQueDesaparece_SeAnotaComoResuelto_UnaSolaVez()
        {
            var r = new SaludRegistro();
            r.Procesar(new[] { H("AVISO", "Cobertura Recibidos", "5 dia(s)"), H("AVISO", "Paquetes", "1 paquete(s)") });
            var res = r.Procesar(new[] { H("AVISO", "Paquetes", "1 paquete(s)") });
            Assert.Single(res);
            Assert.Equal(TipoCambioSalud.Resuelto, res[0].Tipo);
            Assert.StartsWith("Resuelto: ", res[0].Texto);
            Assert.Contains("Cobertura Recibidos", res[0].Texto);
            Assert.False(res[0].EsParaRegistroDeEventos);
            Assert.Empty(r.Procesar(new[] { H("AVISO", "Paquetes", "1 paquete(s)") }));
        }
    }

    public class DiagnosticoTests
    {
        [Fact]
        public void EnmascararRfc_DejaSoloLosUltimos3()
        {
            Assert.Equal("*********AB1", Diagnostico.EnmascararRfc("ABC010101AB1"));
            Assert.Equal("**********000", Diagnostico.EnmascararRfc("XAXX010101000"));
        }

        [Fact]
        public void Armar_IncluyeLoNecesario_YNuncaContrasenasNiRfcCompletos()
        {
            var d = new DatosDiagnostico
            {
                VersionApp = "3.5.0",
                VersionServicio = "3.5.0",
                EstadoServicio = "Running",
                RecuperacionServicio = "START_TYPE : 2 AUTO_START (DELAYED)\nRESET_PERIOD (in seconds) : 3600",
                UltimoLatidoUtc = DateTime.UtcNow.AddMinutes(-2),
            };
            d.Empresas.Add(("Empresa de Prueba SA", "ABC010101AB1"));
            d.Hallazgos.Add("[Aviso] Empresa de Prueba SA - Servicio: conexion Server=x;User Id=sa;Password=SecretoDelHallazgo;");
            d.LineasBitacora.Add("2026-11-30 10:00:00  [ERROR] fallo ABC010101AB1 con Password=OtroSecreto;Database=z");
            string t = Diagnostico.Armar(d);
            Assert.Contains("3.5.0", t);
            Assert.Contains("Running", t);
            Assert.Contains("DELAYED", t);
            Assert.Contains("Ultimo latido:", t);
            Assert.Contains("*********AB1", t);
            Assert.DoesNotContain("ABC010101AB1", t);
            Assert.DoesNotContain("SecretoDelHallazgo", t);
            Assert.DoesNotContain("OtroSecreto", t);
        }

        [Fact]
        public void Armar_SoloLasUltimas200LineasDeBitacora()
        {
            var d = new DatosDiagnostico();
            for (int i = 0; i < 350; i++) d.LineasBitacora.Add("2026-11-30 10:00:00  [AVISO] linea " + i);
            string t = Diagnostico.Armar(d);
            Assert.DoesNotContain("linea 149 ", t + " ");
            Assert.Contains("linea 150", t);
            Assert.Contains("linea 349", t);
            Assert.Contains("ultimas 200 lineas", t);
        }
    }

    public class VigilanteTests
    {
        [Fact]
        public void Evaluar_ClasificaServicioYLatido()
        {
            Assert.Equal(Vigilante.Problema.ServicioNoInstalado, Vigilante.Evaluar(null, null));
            Assert.Equal(Vigilante.Problema.ServicioDetenido, Vigilante.Evaluar("Stopped", TimeSpan.FromMinutes(1)));
            Assert.Equal(Vigilante.Problema.SinLatido, Vigilante.Evaluar("Running", TimeSpan.FromMinutes(91)));
            Assert.Equal(Vigilante.Problema.SinLatido, Vigilante.Evaluar("Running", null));
            Assert.Equal(Vigilante.Problema.Ninguno, Vigilante.Evaluar("Running", TimeSpan.FromMinutes(89)));
        }

        [Fact]
        public void DebeAnotar_NoRepiteElMismoProblemaAntesDe6Horas()
        {
            var ahora = DateTime.UtcNow;
            Assert.False(Vigilante.DebeAnotar(Vigilante.Problema.Ninguno, Vigilante.Problema.Ninguno, null, ahora));
            Assert.True(Vigilante.DebeAnotar(Vigilante.Problema.ServicioDetenido, Vigilante.Problema.Ninguno, null, ahora));
            Assert.False(Vigilante.DebeAnotar(Vigilante.Problema.ServicioDetenido, Vigilante.Problema.ServicioDetenido, ahora.AddMinutes(-15), ahora));
            Assert.True(Vigilante.DebeAnotar(Vigilante.Problema.ServicioDetenido, Vigilante.Problema.ServicioDetenido, ahora.AddHours(-7), ahora));
            Assert.True(Vigilante.DebeAnotar(Vigilante.Problema.SinLatido, Vigilante.Problema.ServicioDetenido, ahora.AddMinutes(-15), ahora));
        }
    }

    // Manejador que nunca contesta: simula un SAT colgado.
    internal sealed class ManejadorColgado : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return null;
        }
    }

    [Collection("Estaticos")]
    public class TimeoutSatTests : IDisposable
    {
        private readonly HttpClient _original = SoapHttp.Compartido;
        private readonly TimeSpan _timeoutOriginal = SatSoapClient.TimeoutPeticion;

        public TimeoutSatTests()
        {
            SoapHttp.Compartido = new HttpClient(new ManejadorColgado()) { Timeout = Timeout.InfiniteTimeSpan };
            SatSoapClient.TimeoutPeticion = TimeSpan.FromMilliseconds(300);
        }

        public void Dispose()
        {
            SoapHttp.Compartido = _original;
            SatSoapClient.TimeoutPeticion = _timeoutOriginal;
        }

        [Fact]
        public async Task SoapHttp_UnTimeout_LanzaTimeoutException()
        {
            using (var http = new SoapHttp(TimeSpan.FromMilliseconds(200)))
            {
                var ex = await Assert.ThrowsAsync<TimeoutException>(() => http.PostAsync("http://sat.invalido/x", new StringContent("<a/>")));
                Assert.Contains("tiempo de espera", ex.Message);
            }
        }

        [Fact]
        public async Task ConsultaEstatus_ConTimeout_EsErrorDeRed()
        {
            var r = await SatSoapClient.ConsultarEstatusCfdiAsync("00000000-0000-0000-0000-000000000000", "AAA010101AAA", "BBB010101BBB", 1m);
            Assert.False(r.Exito);
            Assert.StartsWith("Error de red", r.Error);
            Assert.Contains("tiempo de espera", r.Error);
        }

        [Fact]
        public async Task SolicitaDescarga_ConTimeout_NoTrae_CodEstatus_NiCuentaComoRechazoPorRepetido()
        {
            using (var rsa = RSA.Create(2048))
            {
                var req = new CertificateRequest("CN=TEST", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                using (var cert = req.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(1)))
                {
                    var r = await SatSoapClient.SolicitarDescargaAsync(cert, rsa, "token", "AAA010101AAA", null, "AAA010101AAA",
                        new DateTime(2026, 11, 1), new DateTime(2026, 11, 30, 23, 59, 59), "CFDI");
                    Assert.False(r.Exito);
                    Assert.Null(r.CodEstatus);   // sin CodEstatus: ObtenerRachaDeRechazos no lo cuenta como rechazo del SAT
                    Assert.StartsWith("Error de red", r.Error);
                    Assert.False(DesfaseSolicitud.EsRechazoPorRepetido(r.CodEstatus, r.Mensaje)); // y se reintenta, no se "ensancha"
                }
            }
        }
    }
}
