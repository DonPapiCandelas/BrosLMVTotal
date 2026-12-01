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

// Bitacora.cs -- pedido explicito del usuario (2026-08-14): "no me da bitacora o logs". Todo
// salia por Console.WriteLine, que se pierde cuando el proceso corre en segundo plano via Tarea
// Programada (/RU SYSTEM, sin consola visible). Ubicacion FIJA (no relativa a donde corre el
// proceso) para que la UI y el CLI, sin importar desde donde se invoquen, escriban siempre al
// mismo lugar y el usuario sepa donde buscar.
//
// %ProgramData% (no %LocalAppData%) -- bug real encontrado 2026-09-07: LocalApplicationData
// resuelve distinto segun quien corre el proceso. Con el Servicio de Windows corriendo como
// LocalSystem (ver descargas-servicio), sus logs se iban al perfil de SYSTEM
// (C:\Windows\System32\config\systemprofile\AppData\Local\...), invisibles para el usuario --
// la UI y el CLI interactivo seguian escribiendo en su propio %LocalAppData%, asi que dos
// bitacoras separadas "se veian vacias" segun quien las mirara. ProgramData es compartida entre
// cualquier cuenta de la misma maquina (mismo patron ya usado en ConfigServicio.cs).
//
// Niveles (2026-11-30): cada linea lleva su nivel -- [INFO], [AVISO] o [ERROR] -- para poder filtrar
// lo importante ("Copiar diagnostico" solo toma Aviso/Error) y para que el ruido normal no tape los
// problemas. Rotacion: si el archivo del mes pasa de 20 MB se abre uno nuevo (-2, -3...) y las
// bitacoras de mas de 12 meses se borran solas. Si ninguna de las dos rutas se puede escribir, al
// menos se intenta el Registro de eventos de Windows. Todo texto pasa por el enmascarado de
// contrasenas (nunca debe quedar "Password=..." en la bitacora).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BrosLMV.Descargas.Datos;

namespace BrosLMV.Descargas.Cola
{
    public enum NivelBitacora { Info = 0, Aviso = 1, Error = 2 }

    // "public" (no "internal"): descargas-servicio la usa directo via ProjectReference.
    public static class Bitacora
    {
        private static readonly object Candado = new object();

        // Pruebas: carpetas y limites alternos (nunca el C:\ProgramData real).
        internal static string CarpetaPrincipalPruebas;
        internal static string CarpetaRespaldoPruebas;
        internal static long LimiteBytes = 20L * 1024 * 1024;
        internal static int MesesRetencion = 12;
        private static DateTime _ultimaLimpieza = DateTime.MinValue;

        public static string CarpetaLogs => CarpetaPrincipalPruebas ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "BrosLMV", "Descargas", "logs");

        public static string CarpetaLogsRespaldo => CarpetaRespaldoPruebas ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BrosLMV", "Descargas", "logs");

        public const string OrigenEventos = "BrosLMV Descargas";

        public static void Escribir(string mensaje)
        {
            Console.WriteLine(mensaje);
            Anotar(NivelBitacora.Info, mensaje);
        }

        public static void Aviso(string mensaje)
        {
            Console.WriteLine(mensaje);
            Anotar(NivelBitacora.Aviso, mensaje);
        }

        public static void EscribirError(string mensaje)
        {
            Console.Error.WriteLine(mensaje);
            Anotar(NivelBitacora.Error, mensaje);
        }

        public static string Etiqueta(NivelBitacora nivel) =>
            nivel == NivelBitacora.Error ? "[ERROR]" : nivel == NivelBitacora.Aviso ? "[AVISO]" : "[INFO] ";

        // Linea tal como queda en el archivo (publica para las pruebas).
        public static string FormatearLinea(NivelBitacora nivel, string mensaje, DateTime? cuando = null) =>
            (cuando ?? DateTime.Now).ToString("yyyy-MM-dd HH:mm:ss") + "  " + Etiqueta(nivel) + " " + ProteccionConfig.EnmascararSecretos(mensaje);

        // La bitacora NUNCA debe tumbar a quien la usa. Visto en vivo (2026-10-01): una pasada
        // lanzada por un usuario fallo con "Access denied" al escribir el log que el servicio
        // (cuenta SYSTEM) habia creado, y la excepcion mataba el proceso. En el servicio, esa misma
        // excepcion fuera de un try detenia las descargas hasta reiniciarlo a mano. Si la ruta
        // compartida no se puede escribir se usa una de respaldo en el perfil del usuario, y si
        // tampoco se puede, se deja constancia en el Registro de eventos de Windows (antes se
        // descartaba la linea en silencio).
        private static void Anotar(NivelBitacora nivel, string mensaje)
        {
            string linea = FormatearLinea(nivel, mensaje);
            lock (Candado)
            {
                foreach (var carpeta in new[] { CarpetaLogs, CarpetaLogsRespaldo })
                {
                    try
                    {
                        Directory.CreateDirectory(carpeta);
                        LimpiarAntiguasSiToca(carpeta);
                        File.AppendAllText(RutaArchivoActual(carpeta, DateTime.Now), linea + Environment.NewLine);
                        return;
                    }
                    catch { /* se prueba la siguiente ubicacion */ }
                }
            }
            // Ninguna ruta sirvio: lo minimo es que quede en el Registro de eventos.
            if (nivel != NivelBitacora.Info)
                RegistroDeEventos("No se pudo escribir la bitacora de BrosLMV Descargas. Mensaje: " + ProteccionConfig.EnmascararSecretos(mensaje), nivel == NivelBitacora.Error);
        }

        // ---- Rotacion por tamano y retencion ----

        // broslmv-2026-11.log; al pasar del limite, broslmv-2026-11-2.log, -3...
        internal static string RutaArchivoActual(string carpeta, DateTime ahora)
        {
            string baseNombre = "broslmv-" + ahora.ToString("yyyy-MM");
            for (int n = 1; ; n++)
            {
                string ruta = Path.Combine(carpeta, baseNombre + (n == 1 ? "" : "-" + n) + ".log");
                if (!File.Exists(ruta) || new FileInfo(ruta).Length < LimiteBytes) return ruta;
            }
        }

        private static readonly Regex PatronArchivo = new Regex(@"^broslmv-(\d{4})-(\d{2})(-\d+)?\.log$", RegexOptions.Compiled);

        // Una vez al dia por proceso: borra las bitacoras de mas de MesesRetencion meses.
        private static void LimpiarAntiguasSiToca(string carpeta)
        {
            if ((DateTime.UtcNow - _ultimaLimpieza).TotalHours < 24) return;
            _ultimaLimpieza = DateTime.UtcNow;
            BorrarAntiguas(carpeta, DateTime.Now);
        }

        internal static int BorrarAntiguas(string carpeta, DateTime ahora)
        {
            int borrados = 0;
            var limite = new DateTime(ahora.Year, ahora.Month, 1).AddMonths(-MesesRetencion);
            try
            {
                foreach (var archivo in Directory.GetFiles(carpeta, "broslmv-*.log"))
                {
                    var m = PatronArchivo.Match(Path.GetFileName(archivo));
                    if (!m.Success) continue;
                    var mes = new DateTime(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), 1);
                    if (mes < limite)
                    {
                        try { File.Delete(archivo); borrados++; } catch { }
                    }
                }
            }
            catch { }
            return borrados;
        }

        // Para pruebas: permite forzar la limpieza sin esperar 24 h.
        internal static void ReiniciarLimpieza() => _ultimaLimpieza = DateTime.MinValue;

        // ---- Lectura (Copiar diagnostico) ----

        // Nivel de una linea ya escrita. Reconoce el formato nuevo ([AVISO]/[ERROR]) y el viejo
        // ("ERROR: ..." / "AVISO: ..."), asi el diagnostico tambien sirve con bitacoras anteriores.
        public static NivelBitacora NivelDeLinea(string linea)
        {
            if (string.IsNullOrEmpty(linea)) return NivelBitacora.Info;
            int i = linea.IndexOf("  ", StringComparison.Ordinal);
            string resto = i >= 0 && i < 25 ? linea.Substring(i + 2).TrimStart() : linea;
            if (resto.StartsWith("[ERROR]", StringComparison.Ordinal) || resto.StartsWith("ERROR:", StringComparison.Ordinal)) return NivelBitacora.Error;
            if (resto.StartsWith("[AVISO]", StringComparison.Ordinal) || resto.StartsWith("AVISO:", StringComparison.Ordinal)) return NivelBitacora.Aviso;
            return NivelBitacora.Info;
        }

        // Ultimas N lineas con nivel >= minimo (en orden cronologico), de los archivos mas recientes de
        // la carpeta principal y, si hace falta, la de respaldo. Nunca lanza.
        public static List<string> UltimasLineas(int cuantas, NivelBitacora minimo)
        {
            var salida = new List<string>();
            try
            {
                var archivos = new[] { CarpetaLogs, CarpetaLogsRespaldo }
                    .Where(Directory.Exists)
                    .SelectMany(c => Directory.GetFiles(c, "broslmv-*.log"))
                    .Where(f => PatronArchivo.IsMatch(Path.GetFileName(f)))
                    .OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal)
                    .ThenByDescending(f => File.GetLastWriteTimeUtc(f))
                    .ToList();
                foreach (var archivo in archivos)
                {
                    string[] lineas;
                    try
                    {
                        using (var fs = new FileStream(archivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        using (var sr = new StreamReader(fs))
                            lineas = sr.ReadToEnd().Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                    }
                    catch { continue; }
                    for (int i = lineas.Length - 1; i >= 0 && salida.Count < cuantas; i--)
                        if (NivelDeLinea(lineas[i]) >= minimo) salida.Insert(0, lineas[i]);
                    if (salida.Count >= cuantas) break;
                }
            }
            catch { }
            return salida;
        }

        // ---- Registro de eventos de Windows (solo local). Nunca debe romper a quien lo llama ----
        public static void RegistroDeEventos(string mensaje, bool critico)
        {
            try
            {
                if (!System.Diagnostics.EventLog.SourceExists(OrigenEventos))
                    System.Diagnostics.EventLog.CreateEventSource(OrigenEventos, "Application");
                System.Diagnostics.EventLog.WriteEntry(OrigenEventos, ProteccionConfig.EnmascararSecretos(mensaje),
                    System.Diagnostics.EventLogEntryType.Error, critico ? 2 : 1);
            }
            catch { }
        }
    }
}
