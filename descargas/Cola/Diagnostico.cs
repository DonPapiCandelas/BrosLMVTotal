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

// Diagnostico.cs -- texto para "Copiar diagnostico" (Salud): lo que soporte necesita para entender un equipo sin
// pedir capturas. Todo local (se copia al portapapeles; no se envia nada). NUNCA lleva contrasenas ni cadenas de
// conexion con Password (se enmascaran), y los RFC salen enmascarados salvo los ultimos 3 caracteres.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using BrosLMV.Descargas.Datos;

namespace BrosLMV.Descargas.Cola
{
    public sealed class DatosDiagnostico
    {
        public string VersionApp;
        public string VersionServicio;        // la que reporto el servicio en su ultimo latido (puede diferir de la app)
        public string EstadoServicio;         // "Running", "Stopped", "No instalado"...
        public string RecuperacionServicio;   // salida resumida de sc qc / sc qfailure
        public DateTime? UltimoLatidoUtc;
        public List<(string Nombre, string Rfc)> Empresas = new List<(string, string)>();
        public List<string> Hallazgos = new List<string>();   // lineas ya armadas ("[Aviso] Empresa: Tema: detalle")
        public List<string> LineasBitacora = new List<string>();
    }

    public static class Diagnostico
    {
        private static readonly Regex PatronRfc = new Regex(@"\b[A-Z&Ñ]{3,4}\d{6}[A-Z0-9]{3}\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // "XAXX010101000" -> "**********000" (misma longitud, ultimos 3 visibles).
        public static string EnmascararRfc(string rfc)
        {
            if (string.IsNullOrEmpty(rfc)) return rfc;
            if (rfc.Length <= 3) return new string('*', rfc.Length);
            return new string('*', rfc.Length - 3) + rfc.Substring(rfc.Length - 3);
        }

        // Quita secretos (Password=...) y enmascara cualquier RFC que aparezca dentro del texto.
        public static string Limpiar(string texto)
        {
            if (string.IsNullOrEmpty(texto)) return texto;
            texto = ProteccionConfig.EnmascararSecretos(texto);
            return PatronRfc.Replace(texto, m => EnmascararRfc(m.Value));
        }

        public static string Armar(DatosDiagnostico d, DateTime? ahoraLocal = null)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== Diagnostico de " + InfoProducto.Nombre + " ===");
            sb.AppendLine("Generado: " + (ahoraLocal ?? DateTime.Now).ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("Version de la aplicacion: " + (d.VersionApp ?? "?"));
            sb.AppendLine("Version del servicio (ultimo latido): " + (string.IsNullOrWhiteSpace(d.VersionServicio) ? "sin dato" : d.VersionServicio));
            sb.AppendLine("Equipo: Windows " + Environment.OSVersion.Version + (Environment.Is64BitOperatingSystem ? " 64 bits" : " 32 bits"));
            sb.AppendLine();
            sb.AppendLine("--- Servicio de Windows ---");
            sb.AppendLine("Estado: " + (d.EstadoServicio ?? "desconocido"));
            if (!string.IsNullOrWhiteSpace(d.RecuperacionServicio))
            {
                sb.AppendLine("Configuracion (inicio y recuperacion):");
                foreach (var l in d.RecuperacionServicio.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
                    sb.AppendLine("  " + Limpiar(l.Trim()));
            }
            sb.AppendLine("Ultimo latido: " + (d.UltimoLatidoUtc.HasValue
                ? d.UltimoLatidoUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") + " (hace " + Salud.Formato(DateTime.UtcNow - d.UltimoLatidoUtc.Value) + ")"
                : "ninguno"));
            sb.AppendLine();
            sb.AppendLine("--- Empresas (RFC enmascarado) ---");
            if (d.Empresas.Count == 0) sb.AppendLine("(ninguna)");
            foreach (var e in d.Empresas) sb.AppendLine(Limpiar(e.Nombre) + " - " + EnmascararRfc(e.Rfc));
            sb.AppendLine();
            sb.AppendLine("--- Hallazgos de Salud ---");
            if (d.Hallazgos.Count == 0) sb.AppendLine("(sin hallazgos)");
            foreach (var h in d.Hallazgos) sb.AppendLine(Limpiar(h));
            sb.AppendLine();
            var lineas = d.LineasBitacora.Skip(Math.Max(0, d.LineasBitacora.Count - 200)).ToList();
            sb.AppendLine("--- Bitacora: ultimas " + lineas.Count + " lineas con Aviso o Error ---");
            if (lineas.Count == 0) sb.AppendLine("(sin avisos ni errores)");
            foreach (var l in lineas) sb.AppendLine(Limpiar(l));
            return sb.ToString();
        }

        // ---- Estado del servicio de Windows (lectura; no requiere administrador) ----

        private static readonly string[] LineasUtiles = { "START_TYPE", "DELAYED", "RESET_PERIOD", "FAILURE_ACTIONS", "RESTART", "REBOOT", "RUN PROCESS" };

        public static (string Estado, string Recuperacion) ConsultarServicio(string nombre = "BrosLMV Descargas")
        {
            string estado;
            try
            {
                using (var sc = new System.ServiceProcess.ServiceController(nombre))
                    estado = sc.Status.ToString();
            }
            catch { return ("No instalado", null); }

            var sb = new StringBuilder();
            foreach (var consulta in new[] { "qc", "qfailure" })
            {
                try
                {
                    var psi = new ProcessStartInfo("sc.exe", consulta + " \"" + nombre + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                    using (var p = Process.Start(psi))
                    {
                        string salida = p.StandardOutput.ReadToEnd();
                        p.WaitForExit(10000);
                        foreach (var linea in salida.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            string l = linea.Trim();
                            if (LineasUtiles.Any(u => l.StartsWith(u, StringComparison.OrdinalIgnoreCase))) sb.AppendLine(l);
                        }
                    }
                }
                catch { }
            }
            return (estado, sb.ToString());
        }
    }
}
