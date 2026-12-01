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

// ResumenCarga.cs -- por cada sistema de CONTPAQi que usa la empresa (Comercial, Contabilidad/ADD, Premium): cuántos CFDI ya están, cuántos
// faltan y cuántos rechazó el ADD. Reúne lo que ya calcula MapaCfdi (no recalcula nada propio); lo usan Inicio y «Cargar a CONTPAQi».

using System;
using System.Collections.Generic;
using System.Linq;
using BrosLMV.Descargas.Cola;
using BrosLMV.Descargas.Datos;
using Microsoft.Data.SqlClient;

namespace BrosLMV.DescargasUI
{
    internal sealed class SistemaCarga
    {
        public string Clave;            // SistemaCfdi.Comercial / Add / Premium
        public string Nombre;           // texto para el usuario
        public bool Configurado;        // hay conexión guardada
        public bool Ok;                 // la última lectura funcionó
        public string Mensaje;          // por qué no se pudo leer
        public DateTime? Verificado;    // cuándo se leyó por última vez
        public int Tiene;               // CFDI vigentes que ya están en el sistema
        public int Falta;               // CFDI vigentes que faltan
        public int Rechazados;          // solo ADD: los que CONTPAQi no aceptó
        public int SinPoliza;           // solo Contabilidad
        public int ConPoliza;
        public int ConDocumento;        // solo Comercial
        public int CanceladosPorRevisar; // solo Comercial: cancelados en el SAT con documento sin atender
    }

    internal static class ResumenCarga
    {
        public static List<SistemaCarga> Calcular(SqlConnection conn, string rfc, PerfilEmpresa perfil, bool incluirNomina, out List<MapaFila> filasMapa)
        {
            filasMapa = new List<MapaFila>();
            var lista = new List<SistemaCarga>();
            if (perfil == null || perfil.SoloDescargar) return lista;
            Dictionary<string, ResultadoVerificacion> verif;
            try { verif = MapaCfdi.ObtenerVerificaciones(conn, rfc); } catch { verif = new Dictionary<string, ResultadoVerificacion>(); }
            try { filasMapa = MapaCfdi.Calcular(conn, rfc, incluirNomina); } catch { }
            var filas = filasMapa;

            SistemaCarga Base(string clave, string nombre)
            {
                verif.TryGetValue(clave, out var v);
                return new SistemaCarga { Clave = clave, Nombre = nombre, Configurado = v != null && v.Configurado, Ok = v != null && v.Ok, Mensaje = v?.Mensaje, Verificado = v?.Fecha };
            }

            if (perfil.ComercialPro)
            {
                var c = Base(SistemaCfdi.Comercial, "Comercial");
                c.Tiene = filas.Sum(f => f.EnComercial); c.Falta = filas.Sum(f => f.FaltaComercial); c.ConDocumento = filas.Sum(f => f.ConDocumento);
                try
                {
                    using (var cmd = new SqlCommand(@"SELECT COUNT(*) FROM CfdiCancelacionComercial k JOIN CfdiRecibido c ON c.CfdiID=k.CfdiID
                        WHERE (c.RFCReceptor=@r OR c.RFCEmisor=@r) AND k.Revisada=0", conn))
                    { cmd.Parameters.AddWithValue("@r", rfc); c.CanceladosPorRevisar = Convert.ToInt32(cmd.ExecuteScalar()); }
                }
                catch { }
                lista.Add(c);
            }
            if (perfil.Contabilidad)
            {
                var a = Base(SistemaCfdi.Add, "Contabilidad");
                a.Tiene = filas.Sum(f => f.EnAdd); a.Falta = filas.Sum(f => f.FaltaAdd);
                a.ConPoliza = filas.Sum(f => f.ConPoliza); a.SinPoliza = filas.Sum(f => f.SinPoliza);
                a.Rechazados = RechazadosAdd(conn, rfc)?.Count ?? 0;
                lista.Add(a);
            }
            if (perfil.ComercialPremium)
            {
                var p = Base(SistemaCfdi.Premium, "Comercial Premium");
                p.Tiene = filas.Sum(f => f.EnPremium);
                try { p.Falta = p.Ok ? MapaCfdi.ObtenerCfdis(conn, rfc, incluirNomina, "FaltaPremium", null, null, null, 1000000).Count : 0; } catch { }
                lista.Add(p);
            }
            return lista;
        }

        // Fila de un CFDI que CONTPAQi rechazó al cargarlo al ADD: el sistema solo recuerda el UUID, los intentos y la fecha del último;
        // CONTPAQi no entrega un motivo más detallado.
        internal sealed class Rechazo
        {
            public Guid Uuid; public int Intentos; public DateTime UltimoIntento;
            public DateTime? Fecha; public string Contraparte; public decimal? Total; public string Tipo;
        }

        public static List<Rechazo> RechazadosAdd(SqlConnection conn, string rfc)
        {
            try
            {
                var cfg = BrosSatDb.ObtenerContabilidad(conn, rfc);
                if (cfg == null) return null;
                var emp = ContabilidadAdd.BuscarEmpresa(conn, cfg.BaseDatos);
                if (emp == null) return null;
                var lista = new List<Rechazo>();
                using (var cmd = new SqlCommand(@"
SELECT r.UUID, r.Intentos, r.UltimoIntento, c.FechaEmision, c.Total, c.RFCEmisor, c.NombreEmisor, c.RFCReceptor
FROM AddCargaRechazada r LEFT JOIN CfdiRecibido c ON c.UUID = r.UUID
WHERE r.GuidDsl = @g ORDER BY r.UltimoIntento DESC", conn))
                {
                    cmd.Parameters.AddWithValue("@g", emp.GuidDsl);
                    using (var l = cmd.ExecuteReader())
                        while (l.Read())
                        {
                            bool emitido = !l.IsDBNull(5) && string.Equals(l.GetString(5), rfc, StringComparison.OrdinalIgnoreCase);
                            lista.Add(new Rechazo
                            {
                                Uuid = l.GetGuid(0), Intentos = l.GetInt32(1), UltimoIntento = DateTime.SpecifyKind(l.GetDateTime(2), DateTimeKind.Utc),
                                Fecha = l.IsDBNull(3) ? (DateTime?)null : l.GetDateTime(3), Total = l.IsDBNull(4) ? (decimal?)null : l.GetDecimal(4),
                                Tipo = emitido ? "Emitido" : "Recibido",
                                Contraparte = emitido ? (l.IsDBNull(7) ? "" : l.GetString(7)) : (l.IsDBNull(6) || l.GetString(6).Length == 0 ? (l.IsDBNull(5) ? "" : l.GetString(5)) : l.GetString(6))
                            });
                        }
                }
                return lista;
            }
            catch { return null; }
        }
    }
}
