using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BrosLMV.Descargas.Cola;
using BrosLMV.Descargas.Datos;
using Microsoft.Data.SqlClient;
using Xunit;

namespace BrosLMV.Descargas.Pruebas
{
    // Base de datos desechable (BrosLMV_SAT_Pruebas_<guid>) en localhost\compac: se crea al empezar la clase de
    // pruebas y se borra al terminar. Si no hay SQL Server alcanzable, las pruebas se omiten (pasan sin correr).
    public class BaseDesechable : IDisposable
    {
        public const string Rfc = "EDP020202BBB";
        private static readonly string Servidor = Environment.GetEnvironmentVariable("BROSLMV_PRUEBAS_SQL") ?? @"localhost\compac";
        public readonly string Nombre = "BrosLMV_SAT_Pruebas_" + Guid.NewGuid().ToString("N");
        public readonly bool Disponible;
        public SqlConnection Conn;

        public string Cadena(string bd) => "Server=" + Servidor + ";Database=" + bd + ";Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";

        public BaseDesechable()
        {
            try
            {
                using (var master = new SqlConnection(Cadena("master")))
                {
                    master.Open();
                    using (var cmd = new SqlCommand("CREATE DATABASE [" + Nombre + "]", master)) cmd.ExecuteNonQuery();
                }
                Conn = new SqlConnection(Cadena(Nombre));
                Conn.Open();
                EsquemaSql.Asegurar(Conn);
                Disponible = true;
            }
            catch { Disponible = false; }
        }

        // Crea otra base desechable (p. ej. una "Comercial" minima); se borra en Dispose.
        private readonly List<string> _otras = new List<string>();
        public string CrearOtraBase(string sufijo, string ddl)
        {
            string nombre = Nombre + "_" + sufijo;
            using (var master = new SqlConnection(Cadena("master")))
            {
                master.Open();
                using (var cmd = new SqlCommand("CREATE DATABASE [" + nombre + "]", master)) cmd.ExecuteNonQuery();
            }
            _otras.Add(nombre);
            using (var cn = new SqlConnection(Cadena(nombre)))
            {
                cn.Open();
                using (var cmd = new SqlCommand(ddl, cn)) cmd.ExecuteNonQuery();
            }
            return Cadena(nombre);
        }

        public void Ejecutar(string sql)
        {
            using (var cmd = new SqlCommand(sql, Conn)) cmd.ExecuteNonQuery();
        }

        public T Escalar<T>(string sql)
        {
            using (var cmd = new SqlCommand(sql, Conn)) return (T)Convert.ChangeType(cmd.ExecuteScalar(), typeof(T));
        }

        public void Dispose()
        {
            if (!Disponible) return;
            try
            {
                Conn.Dispose();
                SqlConnection.ClearAllPools();
                using (var master = new SqlConnection(Cadena("master")))
                {
                    master.Open();
                    foreach (var nombre in _otras.Concat(new[] { Nombre }))
                        using (var cmd = new SqlCommand("ALTER DATABASE [" + nombre + "] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [" + nombre + "]", master)) cmd.ExecuteNonQuery();
                }
            }
            catch { }
        }
    }

    public class DisponibilidadTests : IClassFixture<BaseDesechable>
    {
        private readonly BaseDesechable _bd;
        public DisponibilidadTests(BaseDesechable bd) { _bd = bd; }

        // Sin esta prueba, las demas de base de datos "pasarian" sin ejecutarse si SQL Server no responde.
        // Para correr sin SQL Server: definir BROSLMV_PRUEBAS_OMITIR_SQL=1.
        [Fact]
        public void SqlServer_EstaDisponible_ParaLasPruebasDeBaseDeDatos()
        {
            if (Environment.GetEnvironmentVariable("BROSLMV_PRUEBAS_OMITIR_SQL") == "1") return;
            Assert.True(_bd.Disponible, "No se pudo crear la base desechable en SQL Server. Define BROSLMV_PRUEBAS_SQL con el servidor o BROSLMV_PRUEBAS_OMITIR_SQL=1.");
        }
    }

    public class CoberturaTests : IClassFixture<BaseDesechable>
    {
        private readonly BaseDesechable _bd;
        public CoberturaTests(BaseDesechable bd) { _bd = bd; }

        private static DateTime D(int dia) => new DateTime(2026, 9, dia);

        [Fact]
        public void SolicitudBuenaPosterior_NoTapaElHuecoAnterior()
        {
            if (!_bd.Disponible) return;
            BrosSatDb.RegistrarSolicitud(_bd.Conn, "a-1", BaseDesechable.Rfc, "Recibidos", D(1), D(16).AddHours(23), "Automatica");
            BrosSatDb.ActualizarEstatusSolicitud(_bd.Conn, "a-1", "Terminada", 10);
            BrosSatDb.RegistrarSolicitud(_bd.Conn, "a-2", BaseDesechable.Rfc, "Recibidos", D(19), D(20), "Automatica");
            BrosSatDb.ActualizarEstatusSolicitud(_bd.Conn, "a-2", "Terminada", 3);

            var cubiertos = BrosSatDb.ObtenerRangosCubiertos(_bd.Conn, BaseDesechable.Rfc, "CFDI", "Recibidos");
            var hueco = Huecos.PrimerHueco(cubiertos, D(1), D(20));
            Assert.Equal(D(17), hueco.Value.Desde);
        }

        [Fact]
        public void SolicitudRechazadaONoTerminada_NoCuentaComoCubierta()
        {
            if (!_bd.Disponible) return;
            BrosSatDb.RegistrarIntentoFallido(_bd.Conn, BaseDesechable.Rfc, "Emitidos", D(1), D(5), "Automatica", "CFDI", "5002", "Se han agotado las solicitudes de por vida");
            var cubiertos = BrosSatDb.ObtenerRangosCubiertos(_bd.Conn, BaseDesechable.Rfc, "CFDI", "Emitidos");
            Assert.Empty(cubiertos);
            // ...pero un rechazo reciente SI se omite temporalmente para pasar al siguiente hueco
            Assert.Single(BrosSatDb.ObtenerRangosRechazadosRecientes(_bd.Conn, BaseDesechable.Rfc, "CFDI", "Emitidos", 6));
        }

        [Fact]
        public void SolicitudAtorada_PasaAVencidaYSeReabreElRango()
        {
            if (!_bd.Disponible) return;
            BrosSatDb.RegistrarSolicitud(_bd.Conn, "atorada-1", BaseDesechable.Rfc, "Recibidos", new DateTime(2026, 3, 1), new DateTime(2026, 3, 31), "Automatica");
            _bd.Ejecutar("UPDATE SolicitudDescarga SET FechaSolicitud = DATEADD(DAY,-5,SYSUTCDATETIME()) WHERE IdSolicitud='atorada-1'");
            int vencidas = BrosSatDb.VencerSolicitudesAtoradas(_bd.Conn, BaseDesechable.Rfc, 3);
            Assert.True(vencidas >= 1);
            Assert.Equal("Vencida", _bd.Escalar<string>("SELECT Estatus FROM SolicitudDescarga WHERE IdSolicitud='atorada-1'"));
        }

        [Fact]
        public void EstadoInvalidoDelSat_NoSacaLaSolicitudDeLosPendientes()
        {
            if (!_bd.Disponible) return;
            BrosSatDb.RegistrarSolicitud(_bd.Conn, "meta-1", BaseDesechable.Rfc, "Emitidos", new DateTime(2026, 4, 1), new DateTime(2026, 4, 30), "Automatica", "Metadata");
            // El SAT contesto sin EstadoSolicitud valido (bug 18): se anota y la solicitud sigue pendiente
            BrosSatDb.RegistrarVerificacionSinEstado(_bd.Conn, "meta-1", "5000", "texto del SAT");
            var pendientes = BrosSatDb.ObtenerSolicitudesPendientes(_bd.Conn, BaseDesechable.Rfc);
            Assert.Contains(pendientes, p => p.IdSolicitud == "meta-1");
            Assert.Equal("5000", _bd.Escalar<string>("SELECT UltimoCodEstatus FROM SolicitudDescarga WHERE IdSolicitud='meta-1'"));
        }

        [Fact]
        public void ReintentoDelMismoRango_SeCuenta()
        {
            if (!_bd.Disponible) return;
            BrosSatDb.RegistrarIntentoFallido(_bd.Conn, BaseDesechable.Rfc, "Recibidos", D(1), D(30), "Automatica", "CFDI", "5002", "x");
            BrosSatDb.RegistrarIntentoFallido(_bd.Conn, BaseDesechable.Rfc, "Recibidos", D(1), D(30), "Automatica", "CFDI", "5002", "x");
            Assert.Equal(2, BrosSatDb.ContarSolicitudesDelRango(_bd.Conn, BaseDesechable.Rfc, "CFDI", "Recibidos", D(1), D(30)));
        }
    }

    public class EstatusTests : IClassFixture<BaseDesechable>
    {
        private readonly BaseDesechable _bd;
        public EstatusTests(BaseDesechable bd) { _bd = bd; }

        private int NuevoCfdi(Guid uuid, string emisor, string receptor, DateTime fecha, string ruta = null)
        {
            var c = new CfdiParseado { UUID = uuid, RFCEmisor = emisor, RFCReceptor = receptor, FechaEmision = fecha, Total = 116m, TipoComprobante = "I", Serie = "A", Folio = "1" };
            return BrosSatDb.GuardarCfdiRecibido(_bd.Conn, c, ruta, out _);
        }

        [Fact]
        public void NoEncontrado_NoPisaUnEstatusBueno()
        {
            if (!_bd.Disponible) return;
            var uuid = Guid.NewGuid();
            int id = NuevoCfdi(uuid, "AAA010101AAA", BaseDesechable.Rfc, new DateTime(2026, 2, 1));
            BrosSatDb.ActualizarEstatusCfdi(_bd.Conn, id, "No Encontrado");
            Assert.Equal("Vigente", _bd.Escalar<string>("SELECT EstatusSat FROM CfdiRecibido WHERE CfdiID=" + id));
            Assert.Equal(0, _bd.Escalar<int>("SELECT COUNT(*) FROM CfdiEstatusHistorial WHERE CfdiID=" + id));
        }

        [Fact]
        public void Cancelacion_QuedaEnElHistorial()
        {
            if (!_bd.Disponible) return;
            int id = NuevoCfdi(Guid.NewGuid(), "AAA010101AAA", BaseDesechable.Rfc, new DateTime(2026, 2, 2));
            BrosSatDb.ActualizarEstatusCfdi(_bd.Conn, id, "Cancelado", "Cancelado sin aceptacion");
            Assert.Equal("Cancelado", _bd.Escalar<string>("SELECT EstatusSat FROM CfdiRecibido WHERE CfdiID=" + id));
            Assert.Equal(1, _bd.Escalar<int>("SELECT COUNT(*) FROM CfdiEstatusHistorial WHERE CfdiID=" + id + " AND EstatusNuevo='Cancelado'"));
        }

        [Fact]
        public void Metadata_CancelaUnCfdiYaDescargado_PeroNuncaAlReves()
        {
            if (!_bd.Disponible) return;
            var uuid = Guid.NewGuid();
            int id = NuevoCfdi(uuid, "AAA010101AAA", BaseDesechable.Rfc, new DateTime(2026, 2, 3));
            var m = new MetadataParseada { UUID = uuid, RFCEmisor = "AAA010101AAA", RFCReceptor = BaseDesechable.Rfc, FechaEmision = new DateTime(2026, 2, 3), Total = 116m, EstatusSat = "Cancelado", LineaCruda = "x" };
            BrosSatDb.GuardarMetadata(_bd.Conn, m, "Recibidos", "no-existe");
            Assert.Equal("Cancelado", _bd.Escalar<string>("SELECT EstatusSat FROM CfdiRecibido WHERE CfdiID=" + id));

            m.EstatusSat = "Vigente"; // una foto vieja no debe revivirlo
            BrosSatDb.GuardarMetadata(_bd.Conn, m, "Recibidos", "no-existe");
            Assert.Equal("Cancelado", _bd.Escalar<string>("SELECT EstatusSat FROM CfdiRecibido WHERE CfdiID=" + id));
        }

        [Fact]
        public void Cancelacion_ConDocumento_QuedaParaRevisar_YSaludAvisa()
        {
            if (!_bd.Disponible) return;
            var uuid = Guid.NewGuid();
            int id = NuevoCfdi(uuid, "AAA010101AAA", BaseDesechable.Rfc, new DateTime(2026, 2, 6));
            _bd.Ejecutar("UPDATE CfdiRecibido SET FechaSincronizadoComercial = SYSUTCDATETIME() WHERE CfdiID=" + id);
            BrosSatDb.ActualizarEstatusCfdi(_bd.Conn, id, "Cancelado");

            var sinPropagar = BrosSatDb.ObtenerCancelacionesSinPropagar(_bd.Conn, BaseDesechable.Rfc);
            Assert.Contains(sinPropagar, x => x.CfdiID == id);

            BrosSatDb.MarcarCancelacionPropagada(_bd.Conn, id, 777, "Modulo 4 · F123 · total 116.00");
            Assert.DoesNotContain(BrosSatDb.ObtenerCancelacionesSinPropagar(_bd.Conn, BaseDesechable.Rfc), x => x.CfdiID == id);

            var pendientes = BrosSatDb.ObtenerCancelacionesConDocumento(_bd.Conn, false);
            var fila = pendientes.Single(x => x.UUID == uuid);
            Assert.False(fila.Revisada);

            var empresa = new EmpresaFila { RFC = BaseDesechable.Rfc, Nombre = "Prueba", Activa = true, AnioInicioDescargas = 2026 };
            Assert.Contains(Salud.Evaluar(_bd.Conn, empresa), h => h.Tema == "Cancelaciones con documento");

            BrosSatDb.MarcarCancelacionRevisada(_bd.Conn, fila.Id);
            Assert.DoesNotContain(BrosSatDb.ObtenerCancelacionesConDocumento(_bd.Conn, false), x => x.UUID == uuid);
        }

        [Fact]
        public async System.Threading.Tasks.Task PropagarCancelaciones_MarcaCanceladoEnComercial_YNoTocaElDocumento()
        {
            if (!_bd.Disponible) return;
            // Una "Comercial" minima con las dos tablas que se tocan
            string cadenaComercial = _bd.CrearOtraBase("com", @"
CREATE TABLE docDocumentCFDiSAT (DocSATID INT IDENTITY PRIMARY KEY, UUID NVARCHAR(40), Status NVARCHAR(20), FechaCancelacion DATETIME NULL, DocumentID INT NOT NULL DEFAULT 0);
CREATE TABLE docDocument (DocumentID INT PRIMARY KEY, ModuleID INT, FolioPrefix NVARCHAR(10), Folio INT, Total DECIMAL(18,2));
INSERT INTO docDocument VALUES (900, 4, 'F', 123, 116.00);");

            var libre = Guid.NewGuid(); var vinculado = Guid.NewGuid();
            int idLibre = NuevoCfdi(libre, "AAA010101AAA", BaseDesechable.Rfc, new DateTime(2026, 2, 8));
            int idVinc = NuevoCfdi(vinculado, "AAA010101AAA", BaseDesechable.Rfc, new DateTime(2026, 2, 9));
            foreach (var id in new[] { idLibre, idVinc })
            {
                _bd.Ejecutar("UPDATE CfdiRecibido SET FechaSincronizadoComercial = SYSUTCDATETIME() WHERE CfdiID=" + id);
                BrosSatDb.ActualizarEstatusCfdi(_bd.Conn, id, "Cancelado");
            }
            using (var com = new SqlConnection(cadenaComercial))
            {
                com.Open();
                foreach (var u in new[] { libre, vinculado })
                    using (var cmd = new SqlCommand("INSERT INTO docDocumentCFDiSAT (UUID, Status, DocumentID) VALUES (@u, 'Vigente', @d)", com))
                    { cmd.Parameters.AddWithValue("@u", u.ToString().ToUpper()); cmd.Parameters.AddWithValue("@d", u == vinculado ? 900 : 0); cmd.ExecuteNonQuery(); }
            }

            var empresa = new EmpresaFila { RFC = BaseDesechable.Rfc, Nombre = "Prueba", Activa = true, ComercialConexionSql = Convert.ToBase64String(DpapiHelper.Cifrar(cadenaComercial)) };
            int marcados = await ComercialSync.PropagarCancelacionesAsync(_bd.Conn, empresa);
            Assert.True(marcados >= 2);

            using (var com = new SqlConnection(cadenaComercial))
            {
                com.Open();
                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM docDocumentCFDiSAT WHERE Status='Cancelado' AND FechaCancelacion IS NOT NULL", com))
                    Assert.Equal(2, (int)cmd.ExecuteScalar());
                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM docDocument", com))
                    Assert.Equal(1, (int)cmd.ExecuteScalar()); // el documento sigue intacto
            }
            // solo el vinculado queda para revisar, con la descripcion del documento
            var pend = BrosSatDb.ObtenerCancelacionesConDocumento(_bd.Conn, false).Where(x => x.UUID == vinculado || x.UUID == libre).ToList();
            Assert.Single(pend);
            Assert.Equal(vinculado, pend[0].UUID);
            Assert.Contains("F123", pend[0].Descripcion);
        }

        [Fact]
        public void ValidacionEfos_SeGuardaYSaludAvisaSiNoEs200o201()
        {
            if (!_bd.Disponible) return;
            int id = NuevoCfdi(Guid.NewGuid(), "AAA010101AAA", BaseDesechable.Rfc, new DateTime(2026, 2, 7));
            BrosSatDb.ActualizarEstatusCfdi(_bd.Conn, id, "Vigente", null, "Consulta", "100");
            Assert.Equal("100", _bd.Escalar<string>("SELECT ValidacionEFOS FROM CfdiRecibido WHERE CfdiID=" + id));
            var empresa = new EmpresaFila { RFC = BaseDesechable.Rfc, Nombre = "Prueba", Activa = true, AnioInicioDescargas = 2026 };
            Assert.Contains(Salud.Evaluar(_bd.Conn, empresa), h => h.Tema == "Lista 69-B (EFOS)");
        }

        [Fact]
        public void Conciliacion_DetectaLosFaltantes()
        {
            if (!_bd.Disponible) return;
            var tengo = Guid.NewGuid(); var falta = Guid.NewGuid();
            NuevoCfdi(tengo, "AAA010101AAA", BaseDesechable.Rfc, new DateTime(2025, 11, 5));
            foreach (var u in new[] { tengo, falta })
                BrosSatDb.GuardarMetadata(_bd.Conn, new MetadataParseada { UUID = u, RFCEmisor = "AAA010101AAA", RFCReceptor = BaseDesechable.Rfc, FechaEmision = new DateTime(2025, 11, 5), Total = 116m, EstatusSat = "Vigente", LineaCruda = "x" }, "Recibidos", "no-existe");

            var fila = Conciliacion.Calcular(_bd.Conn, BaseDesechable.Rfc).Single(f => f.Anio == 2025 && f.Mes == 11 && f.Tipo == "Recibidos");
            Assert.Equal(2, fila.SatTotal);
            Assert.Equal(1, fila.Descargados);
            Assert.Equal(1, fila.Faltan);
            Assert.Equal("Faltan 1", fila.Estado);
        }

        [Fact]
        public void FaltantesPorMes_UsaElMesDeEmisionYSumaRecibidosYEmitidos()
        {
            var filas = new List<ConciliacionFila>
            {
                new ConciliacionFila { Anio = 2026, Mes = 9, Tipo = "Recibidos", Faltan = 10 },
                new ConciliacionFila { Anio = 2026, Mes = 9, Tipo = "Emitidos", Faltan = 4 },
                new ConciliacionFila { Anio = 2026, Mes = 10, Tipo = "Recibidos", Faltan = 0 },
                new ConciliacionFila { Anio = 2025, Mes = 12, Tipo = "Recibidos", Faltan = 1 },
            };
            var r = Conciliacion.FaltantesPorMes(filas);
            Assert.Equal(new[] { (2025, 12, 1), (2026, 9, 14) }, r.ToArray());   // septiembre, no octubre; octubre sin faltantes no aparece
        }

        [Fact]
        public void RepararNombresLiterales_RenombraAUuid()
        {
            if (!_bd.Disponible) return;
            string carpeta = Path.Combine(Path.GetTempPath(), "bros_pruebas_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(carpeta);
            try
            {
                var uuid = Guid.NewGuid();
                string mala = Path.Combine(carpeta, "[UUID]_abcd1234.xml");
                File.WriteAllText(mala, "<x/>");
                int id = NuevoCfdi(uuid, "AAA010101AAA", BaseDesechable.Rfc, new DateTime(2026, 2, 4), mala);

                int arreglados = OrganizadorArchivos.RepararNombresLiterales(_bd.Conn, BaseDesechable.Rfc);
                Assert.True(arreglados >= 1);
                Assert.True(File.Exists(Path.Combine(carpeta, uuid + ".xml")));
                Assert.False(File.Exists(mala));
                Assert.Equal(Path.Combine(carpeta, uuid + ".xml"), _bd.Escalar<string>("SELECT RutaArchivoXml FROM CfdiRecibido WHERE CfdiID=" + id));
            }
            finally { try { Directory.Delete(carpeta, true); } catch { } }
        }
    }

    public class VinculacionTests : IClassFixture<BaseDesechable>
    {
        private readonly BaseDesechable _bd;
        public VinculacionTests(BaseDesechable bd) { _bd = bd; }

        [Fact]
        public async System.Threading.Tasks.Task SugiereElDocumentoPorRfcTotalYFecha_YDetectaTotalesDistintos()
        {
            if (!_bd.Disponible) return;
            string cadena = _bd.CrearOtraBase("vin", @"
CREATE TABLE docDocumentCFDiSAT (DocSATID INT IDENTITY PRIMARY KEY, UUID NVARCHAR(40), TipoComprobante NVARCHAR(20), RFCEmisor NVARCHAR(13), RFCReceptor NVARCHAR(13),
    RazonSocial NVARCHAR(200), Total DECIMAL(18,2), FechaEmision DATETIME, Status NVARCHAR(20), TipoEmisionID INT, DocumentID INT NOT NULL DEFAULT 0, DeletedOn DATETIME NULL);
CREATE TABLE docDocument (DocumentID INT PRIMARY KEY, ModuleID INT, BusinessEntityID INT, FolioPrefix NVARCHAR(10), Folio INT, Total DECIMAL(18,2), DateDocument DATETIME);
CREATE TABLE orgIdentificationKey (IdentificationKeyID INT IDENTITY PRIMARY KEY, BusinessEntityID INT, IdentificationTypeID INT, IdentificationValue NVARCHAR(20));
CREATE TABLE engModuleParameter (ModuleParameterID INT IDENTITY PRIMARY KEY, ModuleID INT, ParameterKey NVARCHAR(50), Value NVARCHAR(20));
INSERT INTO engModuleParameter (ModuleID, ParameterKey, Value) VALUES (152,'XMLRecibido','1'), (400,'XMLRecibido','0');
INSERT INTO orgIdentificationKey (BusinessEntityID, IdentificationTypeID, IdentificationValue) VALUES (7,1,'AAA010101AAA'), (8,1,'ZZZ999999ZZZ');
-- CFDI sin documento (el mismo total que el doc 1 y 2)
INSERT INTO docDocumentCFDiSAT (UUID, TipoComprobante, RFCEmisor, RFCReceptor, RazonSocial, Total, FechaEmision, Status, TipoEmisionID, DocumentID)
 VALUES ('11111111-1111-1111-1111-111111111111','I - Ingreso','AAA010101AAA','BBB020202BBB','Proveedor Uno',1160.00,DATEADD(DAY,-10,GETDATE()),'Vigente',0,0),
        ('22222222-2222-2222-2222-222222222222','I - Ingreso','CCC030303CCC','BBB020202BBB','Proveedor Sin Doc',999.00,DATEADD(DAY,-10,GETDATE()),'Vigente',0,0),
        ('33333333-3333-3333-3333-333333333333','I - Ingreso','AAA010101AAA','BBB020202BBB','Ya vinculado con otro total',500.00,DATEADD(DAY,-10,GETDATE()),'Vigente',0,3);
-- documentos: 1 coincide por RFC/total/fecha; 2 coincide en total pero es de otro RFC; 3 es el vinculado con total distinto
INSERT INTO docDocument VALUES (1,152,7,'C',10,1160.00,DATEADD(DAY,-9,GETDATE())), (2,152,8,'C',11,1160.00,DATEADD(DAY,-9,GETDATE())), (3,152,7,'C',12,450.00,DATEADD(DAY,-9,GETDATE()));");

            var r = await Vinculacion.AnalizarAsync(cadena);
            Assert.Equal(2, r.SinDocumento.Count); // el tercero ya esta vinculado

            var uno = r.SinDocumento.Single(x => x.UUID == Guid.Parse("11111111-1111-1111-1111-111111111111"));
            Assert.Equal(2, uno.Candidatos.Count);
            Assert.Equal(1, uno.Candidatos[0].DocumentID);           // primero el del mismo RFC
            Assert.Equal("RFC + total + fecha", uno.Candidatos[0].Motivo);
            Assert.Equal(2, uno.Candidatos[1].DocumentID);           // luego el de otro RFC
            Assert.Contains("otro RFC", uno.Candidatos[1].Motivo);

            var sin = r.SinDocumento.Single(x => x.UUID == Guid.Parse("22222222-2222-2222-2222-222222222222"));
            Assert.Empty(sin.Candidatos);
            Assert.Equal("Sin candidato", sin.MejorCandidato);

            var dif = Assert.Single(r.Diferencias);
            Assert.Equal(3, dif.DocumentID);
            Assert.Equal(50.00m, dif.Diferencia);
        }
    }

    public class RespaldoBdTests : IClassFixture<BaseDesechable>
    {
        private readonly BaseDesechable _bd;
        public RespaldoBdTests(BaseDesechable bd) { _bd = bd; }

        [Fact]
        public void ExportarEImportar_RestauraLaEmpresaConSuFiel()
        {
            if (!_bd.Disponible) return;
            string carpeta = Path.Combine(Path.GetTempPath(), "bros_resp_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(carpeta);
            try
            {
                string cer = Path.Combine(carpeta, "demo.cer"), key = Path.Combine(carpeta, "demo.key");
                File.WriteAllBytes(cer, new byte[] { 1, 2, 3, 4, 5 });
                File.WriteAllBytes(key, new byte[] { 9, 8, 7 });
                BrosSatDb.GuardarEmpresaNueva(_bd.Conn, "Empresa Respaldo", "RES010101AAA", cer, key, DpapiHelper.Cifrar("clave-fiel-123"),
                    carpetaXml: @"C:\xml", comercialConexionSql: Convert.ToBase64String(DpapiHelper.Cifrar("Server=x;Database=y;")), anioInicioDescargas: 2025);

                string archivo = Path.Combine(carpeta, "respaldo.bk");
                Assert.True(Respaldo.Exportar(_bd.Conn, archivo, "contrasena-de-respaldo") >= 1);
                Assert.DoesNotContain("clave-fiel-123", System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(archivo)));

                // Se "pierde" la empresa (servidor nuevo) y se restaura
                _bd.Ejecutar("DELETE FROM Empresa WHERE RFC='RES010101AAA'");
                Assert.Equal(0, _bd.Escalar<int>("SELECT COUNT(*) FROM Empresa WHERE RFC='RES010101AAA'"));
                string destino = Path.Combine(carpeta, "fiel");
                Assert.True(Respaldo.Importar(_bd.Conn, archivo, "contrasena-de-respaldo", destino) >= 1);

                var e = BrosSatDb.ObtenerEmpresas(_bd.Conn).Single(x => x.RFC == "RES010101AAA");
                Assert.Equal("Empresa Respaldo", e.Nombre);
                Assert.Equal("clave-fiel-123", DpapiHelper.Descifrar(e.PasswordCifrada));
                Assert.Equal("Server=x;Database=y;", DpapiHelper.DescifrarConexionSql(e.ComercialConexionSql));
                Assert.Equal(2025, e.AnioInicioDescargas);
                Assert.Equal(new byte[] { 1, 2, 3, 4, 5 }, File.ReadAllBytes(e.RutaCer));
                Assert.StartsWith(destino, e.RutaCer);
            }
            finally { try { Directory.Delete(carpeta, true); } catch { } }
        }
    }

    public class SaludTests : IClassFixture<BaseDesechable>
    {
        private readonly BaseDesechable _bd;
        public SaludTests(BaseDesechable bd) { _bd = bd; }

        [Fact]
        public void Evaluar_NoLanza_YAvisaQueNoHayServicio()
        {
            if (!_bd.Disponible) return;
            var empresa = new EmpresaFila { RFC = BaseDesechable.Rfc, Nombre = "Prueba", Activa = true, AnioInicioDescargas = 2026 };
            var hallazgos = Salud.Evaluar(_bd.Conn, empresa);
            Assert.Contains(hallazgos, h => h.Tema == "Servicio" && h.Nivel != NivelSalud.Ok);

            BrosSatDb.GuardarEstado(_bd.Conn, Salud.ClaveLatido);
            hallazgos = Salud.Evaluar(_bd.Conn, empresa);
            Assert.Contains(hallazgos, h => h.Tema == "Servicio" && h.Nivel == NivelSalud.Ok);
        }
    }
}
