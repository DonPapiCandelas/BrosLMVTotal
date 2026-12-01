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

// FrenoRechazos.cs -- circuito de freno anti-rechazos (bug real 2026-09-07: 205 rechazos acumulados porque el ciclo
// automatico reintentaba sin limite). Tras Umbral rechazos SEGUIDOS del SAT para el mismo (RFC, direccion, tipo de
// solicitud) se pausan las solicitudes nuevas HorasPausa horas contadas desde el ultimo rechazo; pasado ese tiempo se
// vuelve a intentar (con parametros distintos, ver DesfaseSolicitud). Nunca bloquea para siempre. El aviso se escribe
// UNA vez por pausa en la bitacora y queda visible en Salud.

using System;
using BrosLMV.Descargas.Datos;
using Microsoft.Data.SqlClient;

namespace BrosLMV.Descargas.Cola
{
    internal static class FrenoRechazos
    {
        // Mas que lo que una sola peticion intenta (MaxVariantes = 6): una racha de 8 es un problema del SAT, no un rechazo por repetido.
        public const int Umbral = 8;
        public const int HorasPausa = 3;

        // Pura: dice si el freno esta activo y hasta cuando (UTC).
        public static (bool Activo, DateTime? HastaUtc) Evaluar(int consecutivos, DateTime? ultimoRechazoUtc, DateTime ahoraUtc,
            int umbral = Umbral, int horasPausa = HorasPausa)
        {
            if (consecutivos < umbral || !ultimoRechazoUtc.HasValue) return (false, null);
            var hasta = ultimoRechazoUtc.Value.AddHours(horasPausa);
            return ahoraUtc < hasta ? (true, hasta) : (false, null);
        }

        // Consulta la racha y, si hay pausa, avisa una sola vez (por pausa) en la bitacora.
        public static bool Activo(SqlConnection conn, string rfc, string tipoRecEmi, string tipoSolicitud, string nombreEmpresa)
        {
            var (consecutivos, ultimo) = BrosSatDb.ObtenerRachaDeRechazos(conn, rfc, tipoRecEmi, tipoSolicitud);
            var (activo, hastaUtc) = Evaluar(consecutivos, ultimo, DateTime.UtcNow);
            if (!activo) return false;

            string clave = "Freno|" + rfc + "|" + tipoRecEmi.Substring(0, 1) + "|" + tipoSolicitud.Substring(0, 1);
            string marca = ultimo.Value.ToString("o");
            if (BrosSatDb.LeerEstadoTexto(conn, clave) != marca)
            {
                BrosSatDb.GuardarEstado(conn, clave, marca);
                Bitacora.Aviso((string.IsNullOrWhiteSpace(nombreEmpresa) ? rfc : nombreEmpresa) + " [" + tipoRecEmi + "/" + tipoSolicitud + "]: el SAT rechazo " +
                    consecutivos + " solicitudes seguidas. Se pausan las solicitudes de este tipo hasta las " + hastaUtc.Value.ToLocalTime().ToString("HH:mm") +
                    " (" + HorasPausa + " h despues del ultimo rechazo); despues se reintenta solo con parametros distintos.");
            }
            return true;
        }
    }
}
