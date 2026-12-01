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

// ConsultasUi.cs -- lecturas pequeñas que solo necesita la pantalla «Descargas del SAT» (detalle de lo que falta en un mes y estado de las
// solicitudes). Solo leen la base local. La condición de «falta» es la misma de BrosSatDb.ObtenerMesesConFaltantes.

using System;
using System.Collections.Generic;
using Microsoft.Data.SqlClient;

namespace BrosLMV.DescargasUI
{
    public sealed class FaltanteFila
    {
        public DateTime Fecha { get; set; }
        public string Tipo { get; set; }
        public string Emisor { get; set; }
        public string RfcEmisor { get; set; }
        public string RfcReceptor { get; set; }
        public string Total { get; set; }
        public string UUID { get; set; }
        public string FechaTexto => Fecha.ToString("dd/MM/yyyy");
    }

    internal static class ConsultasUi
    {
        // CFDI vigentes que el SAT reporta en un mes y de los que no hay XML descargado.
        public static List<FaltanteFila> ObtenerFaltantes(SqlConnection conn, string rfc, int anio, int mes)
        {
            const string sql = @"
SELECT m.FechaEmision, m.Tipo, m.NombreEmisor, m.RFCEmisor, m.RFCReceptor, m.Total, m.UUID
FROM CfdiMetadata m
WHERE m.EstatusSat = 'Vigente' AND m.FechaEmision >= @d AND m.FechaEmision < @h
  AND ((m.Tipo = 'Recibidos' AND m.RFCReceptor = @r) OR (m.Tipo = 'Emitidos' AND m.RFCEmisor = @r))
  AND NOT EXISTS (SELECT 1 FROM CfdiRecibido c WHERE c.UUID = m.UUID)
ORDER BY m.FechaEmision, m.UUID";
            var lista = new List<FaltanteFila>();
            using (var cmd = new SqlCommand(sql, conn))
            {
                var ini = new DateTime(anio, mes, 1);
                cmd.Parameters.AddWithValue("@r", rfc); cmd.Parameters.AddWithValue("@d", ini); cmd.Parameters.AddWithValue("@h", ini.AddMonths(1));
                using (var l = cmd.ExecuteReader())
                    while (l.Read())
                        lista.Add(new FaltanteFila
                        {
                            Fecha = l.GetDateTime(0), Tipo = l.GetString(1), Emisor = l.IsDBNull(2) ? "" : l.GetString(2), RfcEmisor = l.IsDBNull(3) ? "" : l.GetString(3),
                            RfcReceptor = l.IsDBNull(4) ? "" : l.GetString(4), Total = l.IsDBNull(5) ? "-" : l.GetDecimal(5).ToString("C2", new System.Globalization.CultureInfo("es-MX")),
                            UUID = l.GetGuid(6).ToString().ToUpperInvariant()
                        });
            }
            return lista;
        }

        // Solicitudes que se mandaron para recuperar XML faltantes y que el SAT todavía está preparando.
        public static int SolicitudesDeFaltantesEnCurso(SqlConnection conn, string rfc)
        {
            using (var cmd = new SqlCommand("SELECT COUNT(*) FROM SolicitudDescarga WHERE RfcSolicitante=@r AND Origen='Faltantes' AND Estatus IN ('Aceptada','EnProceso')", conn))
            { cmd.Parameters.AddWithValue("@r", rfc); return Convert.ToInt32(cmd.ExecuteScalar()); }
        }

        // Solicitudes que el SAT terminó de preparar hoy.
        public static int TerminadasHoy(SqlConnection conn, string rfc)
        {
            using (var cmd = new SqlCommand("SELECT COUNT(*) FROM SolicitudDescarga WHERE RfcSolicitante=@r AND Estatus='Terminada' AND Oculta=0 AND FechaUltimaVerificacion >= @h", conn))
            { cmd.Parameters.AddWithValue("@r", rfc); cmd.Parameters.AddWithValue("@h", DateTime.Today.ToUniversalTime()); return Convert.ToInt32(cmd.ExecuteScalar()); }
        }
    }
}
