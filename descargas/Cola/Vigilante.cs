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

// Vigilante.cs -- comando "--vigilar" de la CLI. Lo lanza una Tarea Programada de Windows (la crea el instalador) cada 15
// minutos como SYSTEM. Existe porque un servicio caido no avisa a nadie mientras nadie abra la aplicacion:
//   - Si el servicio NO esta en ejecucion: intenta arrancarlo y deja un Error en la bitacora y en el Registro de eventos.
//   - Si esta en ejecucion pero no hay latido hace mas de 90 minutos: lo anota (esta atorado).
// Todo local: nada sale del equipo (herramienta local, sin telemetria ni servidores externos). Para no llenar la bitacora
// cuando el problema dura horas, el mismo problema se vuelve a anotar como maximo cada 6 horas.

using System;
using System.IO;
using System.ServiceProcess;
using BrosLMV.Descargas.Datos;
using Microsoft.Data.SqlClient;

namespace BrosLMV.Descargas.Cola
{
    internal static class Vigilante
    {
        public const string NombreServicio = "BrosLMV Descargas";
        public const int MinutosLatidoMaximo = 90;
        public static readonly TimeSpan RepetirAvisoCada = TimeSpan.FromHours(6);

        public enum Problema { Ninguno, ServicioNoInstalado, ServicioDetenido, SinLatido }

        // Pura: dice que pasa con el servicio dado su estado y la edad de su ultimo latido.
        public static Problema Evaluar(string estadoServicio, TimeSpan? edadLatido)
        {
            if (estadoServicio == null) return Problema.ServicioNoInstalado;
            if (!string.Equals(estadoServicio, "Running", StringComparison.OrdinalIgnoreCase)) return Problema.ServicioDetenido;
            if (!edadLatido.HasValue || edadLatido.Value.TotalMinutes > MinutosLatidoMaximo) return Problema.SinLatido;
            return Problema.Ninguno;
        }

        // Pura: el mismo problema no se repite antes de RepetirAvisoCada.
        public static bool DebeAnotar(Problema p, Problema ultimoProblema, DateTime? ultimoAvisoUtc, DateTime ahoraUtc)
        {
            if (p == Problema.Ninguno) return false;
            if (p != ultimoProblema) return true;
            return !ultimoAvisoUtc.HasValue || ahoraUtc - ultimoAvisoUtc.Value >= RepetirAvisoCada;
        }

        private static string ArchivoMemoria => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "BrosLMV", "Descargas", "vigilante.estado");

        // 0 = todo bien, 1 = habia un problema.
        public static int Ejecutar()
        {
            string estado = null;
            try { using (var sc = new ServiceController(NombreServicio)) estado = sc.Status.ToString(); }
            catch { /* no instalado */ }

            string accion = "";
            if (estado != null && !string.Equals(estado, "Running", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    using (var sc = new ServiceController(NombreServicio))
                    {
                        if (sc.Status == ServiceControllerStatus.Stopped) sc.Start();
                        sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
                        accion = " Se arranco de nuevo y quedo en ejecucion.";
                    }
                }
                catch (Exception ex) { accion = " No se pudo arrancar: " + ex.Message; }
            }

            TimeSpan? edad = null;
            string detalleLatido = "";
            var config = ConfigServicio.Cargar();
            if (config != null && !string.IsNullOrWhiteSpace(config.CadenaConexion))
            {
                try
                {
                    using (var conn = new SqlConnection(config.CadenaConexion))
                    {
                        conn.Open();
                        var latido = BrosSatDb.LeerEstado(conn, Salud.ClaveLatido);
                        if (latido.HasValue) edad = DateTime.UtcNow - latido.Value;
                    }
                }
                catch (Exception ex) { detalleLatido = " (no se pudo leer el latido: " + ProteccionConfig.EnmascararSecretos(ex.Message) + ")"; }
            }
            else detalleLatido = " (sin configuracion legible en " + ConfigServicio.RutaArchivo + ")";

            // Si el servicio acaba de arrancarse, el latido tarda un ciclo (1 min) en aparecer: no se juzga ahora.
            var problema = Evaluar(estado, accion.StartsWith(" Se arranco") ? TimeSpan.Zero : edad);
            if (problema == Problema.Ninguno)
            {
                GuardarMemoria(Problema.Ninguno, null);
                return 0;
            }

            string mensaje;
            switch (problema)
            {
                case Problema.ServicioNoInstalado: mensaje = "Vigilante: el servicio \"" + NombreServicio + "\" no esta instalado; no se esta descargando nada. Vuelve a ejecutar el instalador."; break;
                case Problema.ServicioDetenido: mensaje = "Vigilante: el servicio \"" + NombreServicio + "\" estaba en estado " + estado + " y no se esta descargando nada." + accion; break;
                default: mensaje = "Vigilante: el servicio esta en ejecucion pero no reporta latido desde hace " + (edad.HasValue ? Salud.Formato(edad.Value) : "mas de lo esperado (nunca)") + "; puede estar atorado." + detalleLatido; break;
            }

            var (ultimo, cuando) = LeerMemoria();
            if (DebeAnotar(problema, ultimo, cuando, DateTime.UtcNow))
            {
                Bitacora.EscribirError(mensaje);
                Bitacora.RegistroDeEventos(mensaje, true);
                GuardarMemoria(problema, DateTime.UtcNow);
            }
            return 1;
        }

        private static (Problema, DateTime?) LeerMemoria()
        {
            try
            {
                var partes = File.ReadAllText(ArchivoMemoria).Split('|');
                return (Enum.TryParse(partes[0], out Problema p) ? p : Problema.Ninguno,
                        partes.Length > 1 && DateTime.TryParse(partes[1], null, System.Globalization.DateTimeStyles.RoundtripKind, out var d) ? d.ToUniversalTime() : (DateTime?)null);
            }
            catch { return (Problema.Ninguno, null); }
        }

        private static void GuardarMemoria(Problema p, DateTime? cuando)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ArchivoMemoria));
                File.WriteAllText(ArchivoMemoria, p + "|" + (cuando.HasValue ? cuando.Value.ToString("o") : ""));
            }
            catch { }
        }
    }
}
