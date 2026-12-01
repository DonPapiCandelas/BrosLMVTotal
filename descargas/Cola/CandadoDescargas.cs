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

// CandadoDescargas.cs -- candado COMUN (sp_getapplock en la base de Descargas) para todo lo que habla con el SAT, lo lance
// el servicio, el CLI o la interfaz. Antes solo lo usaba el CLI: la UI corria su pasada en paralelo con la del servicio y
// dos procesos podian bajar el mismo paquete y gastar sus 2 descargas permitidas.
//
// Dos recursos, porque son dos trabajos distintos que el servicio ya corria a la par:
//   - Descarga:  revisar solicitudes y bajar/guardar paquetes (SolicitudWorker).
//   - Solicitud: crear solicitudes nuevas ante el SAT (AutoSolicitador y "Nueva descarga" de la UI).
// LockTimeout=0: si ya esta tomado regresa de inmediato; quien llama decide si se sale o avisa al usuario.

using System;
using System.Data;
using Microsoft.Data.SqlClient;

namespace BrosLMV.Descargas.Cola
{
    public static class CandadoDescargas
    {
        public const string Descarga = "BrosLMV_AutoTodas";           // mismo nombre que ya usaba el CLI: servicio y UI compiten por el mismo
        public const string Solicitud = "BrosLMV_AutoSolicitarTodas"; // idem

        public const string MensajeOcupado = "El servicio está descargando ahora; inténtalo en un momento.";

        public static bool Tomar(SqlConnection conn, string recurso)
        {
            using (var cmd = new SqlCommand("sp_getapplock", conn) { CommandType = CommandType.StoredProcedure })
            {
                cmd.Parameters.AddWithValue("@Resource", recurso);
                cmd.Parameters.AddWithValue("@LockMode", "Exclusive");
                cmd.Parameters.AddWithValue("@LockOwner", "Session");
                cmd.Parameters.AddWithValue("@LockTimeout", 0);
                var retorno = cmd.Parameters.Add("@Retorno", SqlDbType.Int);
                retorno.Direction = ParameterDirection.ReturnValue;
                cmd.ExecuteNonQuery();
                return (int)retorno.Value >= 0; // 0 o 1 = adquirido; negativo = ya estaba tomado o error
            }
        }

        public static void Liberar(SqlConnection conn, string recurso)
        {
            try
            {
                using (var cmd = new SqlCommand("sp_releaseapplock", conn) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@Resource", recurso);
                    cmd.Parameters.AddWithValue("@LockOwner", "Session");
                    cmd.ExecuteNonQuery();
                }
            }
            catch (Exception ex) { Bitacora.EscribirError("No se pudo liberar el candado " + recurso + ": " + ex.Message); }
        }
    }
}
