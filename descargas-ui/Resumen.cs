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

// Resumen.cs -- lo que muestra Inicio de una empresa y las insignias del menu lateral: salud, indicadores con casos, completitud contra el
// reporte del SAT, lo nuevo de hoy, cancelados y lo pendiente de cargar a CONTPAQi. Solo lee la base local; no consulta al SAT.

using System;
using System.Collections.Generic;
using System.Linq;
using BrosLMV.Descargas.Cola;
using BrosLMV.Descargas.Datos;
using Microsoft.Data.SqlClient;

namespace BrosLMV.DescargasUI
{
    // Compara lo que el SAT reporta como vigente (Metadata) contra los XML descargados. Reutiliza Conciliacion y ObtenerMesesConFaltantes.
    internal sealed class Completitud
    {
        public bool HayReporte;                 // ya hay Metadata para comparar
        public int VigentesSat;                 // CFDI vigentes que el SAT reporta
        public int Faltan;                      // de esos, los que no tienen XML
        public List<(int Anio, int Mes, int Faltan)> Meses = new List<(int, int, int)>();
        public DateTime? UltimaPeticionFaltantes;   // UTC: cuándo se pidieron de nuevo por última vez
        public DateTime Calculado = DateTime.Now;
        public int Descargados => Math.Max(0, VigentesSat - Faltan);

        public static Completitud Calcular(SqlConnection conn, string rfc)
        {
            var c = new Completitud();
            var filas = Conciliacion.Calcular(conn, rfc);
            c.HayReporte = filas.Any(f => f.HayMetadata);
            c.VigentesSat = filas.Sum(f => f.SatVigentes);
            c.Faltan = filas.Sum(f => f.Faltan);
            c.Meses = Conciliacion.FaltantesPorMes(filas);
            if (c.Faltan > 0)
            {
                foreach (var tipo in new[] { "Recibidos", "Emitidos" })
                {
                    var f = BrosSatDb.ObtenerFechaUltimaSolicitudDe(conn, rfc, tipo, "CFDI", "Faltantes");
                    if (f.HasValue && (!c.UltimaPeticionFaltantes.HasValue || f > c.UltimaPeticionFaltantes)) c.UltimaPeticionFaltantes = DateTime.SpecifyKind(f.Value, DateTimeKind.Utc);
                }
            }
            return c;
        }
    }

    internal sealed class CfdiReciente
    {
        // PROPIEDADES, no campos: el binding de WPF solo resuelve propiedades.
        public int CfdiID { get; set; }
        public DateTime Fecha { get; set; }
        public string Contraparte { get; set; }   // RFC
        public string NombreContraparte { get; set; }
        public string Nombre => string.IsNullOrWhiteSpace(NombreContraparte) ? Contraparte : NombreContraparte;
        // Segunda linea: el RFC solo si arriba se ve un nombre (si no, se repetiria el RFC).
        public string RfcDebajo => Nombre == Contraparte ? "" : Contraparte;
        public string Direccion { get; set; }
        public string Tipo { get; set; }
        public decimal Total { get; set; }
        public string FechaTexto => Fecha.ToString("dd/MM/yyyy");
        public string TotalTexto => Total.ToString("C2", new System.Globalization.CultureInfo("es-MX"));
        public string TipoTexto => Tipo == "I" ? "Ingreso" : Tipo == "E" ? "Egreso" : Tipo == "P" ? "Pago" : Tipo == "N" ? "Nómina" : Tipo == "T" ? "Traslado" : Tipo;
    }

    internal sealed class ResumenEmpresa
    {
        public DateTime Calculado;
        public List<HallazgoSalud> Salud = new List<HallazgoSalud>();
        public NivelSalud PeorSalud => BrosLMV.Descargas.Datos.Salud.Peor(Salud);
        public List<(IndicadorDef Def, int Casos)> Indicadores = new List<(IndicadorDef, int)>();

        public int RecibidosMes, EmitidosMes, RecibidosMesAnterior, EmitidosMesAnterior;
        public decimal TotalRecibidosMes, TotalEmitidosMes;
        public double CoberturaAnio;            // 0..1, promedio de Recibidos y Emitidos
        public int DiasSinCubrir;
        public DateTime? UltimoXml;

        public Completitud Completitud;
        public int NuevosHoyRecibidos, NuevosHoyEmitidos;
        public int CanceladosMes;
        public List<CfdiReciente> Ultimos = new List<CfdiReciente>();
        public List<SistemaCarga> Sistemas = new List<SistemaCarga>();
        public DateTime? UltimaPasadaUtc;       // última vez que el servicio revisó solicitudes y descargas
        public int PorCargar => Sistemas.Where(x => x.Ok).Sum(x => x.Falta);
        public int RechazadosAdd => Sistemas.Sum(x => x.Rechazados);

        public int CasosCriticos => Indicadores.Where(i => i.Def.Nivel == NivelIndicador.Critico).Sum(i => i.Casos);
        public int CasosAviso => Indicadores.Where(i => i.Def.Nivel == NivelIndicador.Aviso).Sum(i => i.Casos);
        public int CasosInfo => Indicadores.Where(i => i.Def.Nivel == NivelIndicador.Info).Sum(i => i.Casos);

        public static ResumenEmpresa Calcular(SqlConnection conn, EmpresaFila e)
        {
            var r = new ResumenEmpresa { Calculado = DateTime.Now };
            try { r.Salud = BrosLMV.Descargas.Datos.Salud.Evaluar(conn, e); } catch { }

            var hoy = DateTime.Today;
            var anioIni = new DateTime(hoy.Year, 1, 1);
            foreach (var d in BrosLMV.Descargas.Datos.Indicadores.Predefinidos)
            {
                try { r.Indicadores.Add((d, BrosLMV.Descargas.Datos.Indicadores.Ejecutar(conn, d, e.RFC, anioIni, hoy.AddDays(1)).Rows.Count)); }
                catch { r.Indicadores.Add((d, 0)); }
            }

            var mes = new DateTime(hoy.Year, hoy.Month, 1);
            var mesAnt = mes.AddMonths(-1);
            (r.RecibidosMes, r.TotalRecibidosMes) = Facturas(conn, e.RFC, true, mes, mes.AddMonths(1));
            (r.EmitidosMes, r.TotalEmitidosMes) = Facturas(conn, e.RFC, false, mes, mes.AddMonths(1));
            r.RecibidosMesAnterior = Facturas(conn, e.RFC, true, mesAnt, mes).n;
            r.EmitidosMesAnterior = Facturas(conn, e.RFC, false, mesAnt, mes).n;

            // Cobertura del ano en curso: dias que alguna solicitud buena cubre sobre los dias transcurridos.
            var hasta = DateTime.Now.Hour >= 15 ? hoy : hoy.AddDays(-1);
            double suma = 0; int dias = 0; int sinCubrir = 0;
            if (hasta >= anioIni)
            {
                dias = (int)(hasta - anioIni).TotalDays + 1;
                foreach (var tipo in new[] { "Recibidos", "Emitidos" })
                {
                    var huecos = Huecos.Todos(BrosSatDb.ObtenerRangosCubiertos(conn, e.RFC, "CFDI", tipo), anioIni, hasta);
                    int n = huecos.Sum(h => (int)(h.Hasta.Date - h.Desde.Date).TotalDays + 1);
                    suma += 1.0 - Math.Min(1.0, (double)n / dias); sinCubrir = Math.Max(sinCubrir, n);
                }
                r.CoberturaAnio = suma / 2.0;
            }
            else r.CoberturaAnio = 1.0;
            r.DiasSinCubrir = sinCubrir;

            try { r.UltimoXml = BrosSatDb.ObtenerCoberturaDescargas(conn, e.RFC).UltimoXml; } catch { }

            try { r.Completitud = Completitud.Calcular(conn, e.RFC); } catch { }
            try { r.UltimaPasadaUtc = BrosSatDb.LeerEstado(conn, BrosLMV.Descargas.Datos.Salud.ClavePasadaDescargas); } catch { }
            try { LeerHoy(conn, e.RFC, r); } catch { }
            try { r.Sistemas = ResumenCarga.Calcular(conn, e.RFC, BrosSatDb.ObtenerPerfil(conn, e.RFC), !e.OcultarNominas, out _); } catch { }
            return r;
        }

        // Lo nuevo de hoy (por fecha de descarga), cancelados detectados este mes y los últimos CFDI que llegaron.
        private static void LeerHoy(SqlConnection conn, string rfc, ResumenEmpresa r)
        {
            var inicioHoyUtc = DateTime.Today.ToUniversalTime();
            var mes = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).ToUniversalTime();
            using (var cmd = new SqlCommand(@"
SELECT SUM(CASE WHEN RFCReceptor=@r AND RFCEmisor<>@r AND FechaDescarga>=@h THEN 1 ELSE 0 END),
       SUM(CASE WHEN RFCEmisor=@r AND FechaDescarga>=@h THEN 1 ELSE 0 END),
       SUM(CASE WHEN EstatusSat='Cancelado' AND FechaCambioEstatus>=@m THEN 1 ELSE 0 END)
FROM CfdiRecibido WHERE RFCReceptor=@r OR RFCEmisor=@r", conn))
            {
                cmd.Parameters.AddWithValue("@r", rfc); cmd.Parameters.AddWithValue("@h", inicioHoyUtc); cmd.Parameters.AddWithValue("@m", mes);
                using (var l = cmd.ExecuteReader())
                    if (l.Read()) { r.NuevosHoyRecibidos = l.IsDBNull(0) ? 0 : l.GetInt32(0); r.NuevosHoyEmitidos = l.IsDBNull(1) ? 0 : l.GetInt32(1); r.CanceladosMes = l.IsDBNull(2) ? 0 : l.GetInt32(2); }
            }
            using (var cmd = new SqlCommand(@"
SELECT TOP 8 c.CfdiID, c.FechaEmision, c.RFCEmisor, c.NombreEmisor, c.RFCReceptor, c.TipoComprobante, ISNULL(c.Total,0), (SELECT TOP 1 m.NombreReceptor FROM CfdiMetadata m WHERE m.UUID = c.UUID)
FROM CfdiRecibido c WHERE c.RFCReceptor=@r OR c.RFCEmisor=@r ORDER BY c.FechaDescarga DESC, c.CfdiID DESC", conn))
            {
                cmd.Parameters.AddWithValue("@r", rfc);
                using (var l = cmd.ExecuteReader())
                    while (l.Read())
                    {
                        bool emitido = string.Equals(l.GetString(2), rfc, StringComparison.OrdinalIgnoreCase);
                        r.Ultimos.Add(new CfdiReciente
                        {
                            CfdiID = l.GetInt32(0), Fecha = l.GetDateTime(1), Direccion = emitido ? "Emitido" : "Recibido", Tipo = l.IsDBNull(5) ? "" : l.GetString(5).Trim(), Total = l.GetDecimal(6),
                            Contraparte = emitido ? (l.IsDBNull(4) ? "" : l.GetString(4)) : l.GetString(2),
                            NombreContraparte = emitido ? (l.IsDBNull(7) ? null : l.GetString(7)) : (l.IsDBNull(3) ? null : l.GetString(3))
                        });
                    }
            }
        }

        private static (int n, decimal total) Facturas(SqlConnection conn, string rfc, bool recibidas, DateTime desde, DateTime hasta)
        {
            string col = recibidas ? "RFCReceptor" : "RFCEmisor";
            using (var cmd = new SqlCommand("SELECT COUNT(*), ISNULL(SUM(Total),0) FROM CfdiRecibido WHERE " + col + "=@r AND TipoComprobante='I' AND EstatusSat='Vigente' AND FechaEmision>=@d AND FechaEmision<@h", conn))
            {
                cmd.Parameters.AddWithValue("@r", rfc); cmd.Parameters.AddWithValue("@d", desde); cmd.Parameters.AddWithValue("@h", hasta);
                using (var l = cmd.ExecuteReader()) { l.Read(); return (l.GetInt32(0), l.GetDecimal(1)); }
            }
        }
    }
}
