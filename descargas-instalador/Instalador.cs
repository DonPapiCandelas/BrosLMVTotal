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

// Instalador.cs -- el payload (CLI+UI+servicio self-contained, publicados por
// generar_exes_descargas.ps1) va embebido como payload.zip, mismo patron que
// instaladores\Empresas\RuntimeInstaller.cs. A diferencia de ese instalador, aqui NO hay COM que
// registrar: copiar archivos, crear la BD propia, registrar+arrancar el Servicio de Windows
// "BrosLMV Descargas" (reemplazo de las Tareas Programadas -- pedido explicito del usuario
// 2026-08-19: "quiero todo en segundo plano... debe existir un servicio", tras confirmar que las
// Tareas Programadas abrian una consola visible cada vez que corrian) y dejar accesos directos.

using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.ServiceProcess;
using System.Text;
using BrosLMV.Descargas.Datos;
using Microsoft.Data.SqlClient;

namespace BrosLMV.Descargas.Instalador
{
    internal static class Instalador
    {
        public const string CarpetaBase = @"C:\BrosLMV\Descargas";
        public static readonly string CarpetaCli = Path.Combine(CarpetaBase, "cli");
        public static readonly string CarpetaUi = Path.Combine(CarpetaBase, "ui");
        public static readonly string CarpetaServicio = Path.Combine(CarpetaBase, "servicio");
        public const string NombreServicio = "BrosLMV Descargas";

        public static string Ejecutar(string cadenaConexion, TimeSpan intervaloSolicitar) => Ejecutar(cadenaConexion, intervaloSolicitar, out _);

        // ok = false cuando algo esencial no quedo (hoy: el servicio no esta corriendo); la pantalla
        // final usa este valor y el texto devuelto, y nunca dice "Listo" si algo fallo.
        public static string Ejecutar(string cadenaConexion, TimeSpan intervaloSolicitar, out bool ok)
        {
            var sb = new StringBuilder();
            var fallos = new System.Collections.Generic.List<string>();   // lo esencial que fallo
            var avisos = new System.Collections.Generic.List<string>();   // lo secundario que fallo
            ok = true;

            string tmp = Path.Combine(Path.GetTempPath(), "BrosLMV_Descargas_pl_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            ExtractPayload(tmp);

            // Si ya existia una instalacion previa con el servicio corriendo, hay que pararlo
            // ANTES de sobreescribir sus archivos (el .exe queda en uso mientras el servicio
            // corre) -- reinstalar/actualizar encima de una instalacion viva no debe fallar.
            DetenerServicioSiExiste();

            Directory.CreateDirectory(CarpetaCli);
            Directory.CreateDirectory(CarpetaUi);
            Directory.CreateDirectory(CarpetaServicio);
            CopyDirectory(Path.Combine(tmp, "cli"), CarpetaCli);
            CopyDirectory(Path.Combine(tmp, "ui"), CarpetaUi);
            CopyDirectory(Path.Combine(tmp, "servicio"), CarpetaServicio);
            sb.AppendLine("✓ Aplicación, motor y servicio actualizados en " + CarpetaBase);

            // Mismo formato que Configuracion.cs de la app (la cadena va CIFRADA con DPAPI de maquina,
            // nunca en claro) -- para que la UI arranque ya conectada, sin volver a pedir la
            // conexion en ConexionWindow.
            string configJson = "{\n  \"CadenaConexionProtegida\": \"" + ProteccionConfig.Proteger(cadenaConexion) + "\"\n}";
            File.WriteAllText(Path.Combine(CarpetaUi, "config.json"), configJson);
            sb.AppendLine("✓ Conexión conservada/actualizada para la aplicación");

            EsquemaSql.AsegurarBaseDeDatos(cadenaConexion);
            using (var conn = new SqlConnection(cadenaConexion))
            {
                conn.Open();
                EsquemaSql.Asegurar(conn);
            }
            sb.AppendLine("✓ Base de datos y esquema listos");

            // Config propia del servicio (%ProgramData%, no junto al exe -- ver
            // ConfigServicio.cs): el servicio corre como LocalSystem y relee este archivo en
            // cada vuelta de su loop, asi que cambiar el intervalo despues (desde
            // "Automatizacion" en la app) no requiere reinstalar ni reiniciar nada.
            new ConfigServicio { CadenaConexion = cadenaConexion, IntervaloSolicitarMinutos = (int)intervaloSolicitar.TotalMinutes }.Guardar();
            sb.AppendLine("✓ Configuración del servicio guardada");

            string rutaServicioExe = Path.Combine(CarpetaServicio, "BrosLMV.Descargas.Servicio.exe");
            var (exitoServicio, errorServicio) = InstalarYArrancarServicio(rutaServicioExe);
            if (exitoServicio)
                sb.AppendLine("✓ Servicio de Windows \"" + NombreServicio + "\" instalado, en ejecución (verificado), con inicio automático retrasado y reinicio automático ante fallos (revisa/descarga cada 10 min, solicita cada " + TextoIntervalo(intervaloSolicitar) + ", verifica estatus ~diario -- todo sin ventanas visibles)");
            else
            {
                sb.AppendLine("✗ No se pudo instalar/arrancar el servicio: " + errorServicio);
                fallos.Add("El servicio \"" + NombreServicio + "\" no quedó en ejecución: " + errorServicio);
            }

            // Vigilante: tarea programada cada 15 min (como SYSTEM) que reinicia el servicio si
            // esta caido y deja el aviso en el Registro de eventos. Todo local, nada sale del equipo.
            var (exitoVigilante, errorVigilante) = CrearTareaVigilante();
            if (exitoVigilante) sb.AppendLine("✓ Vigilante del servicio programado (cada 15 min)");
            else { sb.AppendLine("⚠ No se pudo crear el vigilante del servicio: " + errorVigilante); avisos.Add("Vigilante del servicio: " + errorVigilante); }

            string rutaUiExe = Path.Combine(CarpetaUi, "BrosLMV.DescargasUI.exe");
            try
            {
                CrearAccesoDirecto(rutaUiExe, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu) + @"\Programs\BrosLMV Descargas.lnk");
                CrearAccesoDirecto(rutaUiExe, Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory) + @"\BrosLMV Descargas.lnk");
                sb.AppendLine("✓ Accesos directos creados (menú Inicio y Escritorio)");
            }
            catch (Exception ex)
            {
                sb.AppendLine("⚠ No se pudieron crear los accesos directos: " + ex.Message);
                avisos.Add("Accesos directos: " + ex.Message);
            }

            try { Directory.Delete(tmp, true); } catch { }

            sb.AppendLine();
            if (fallos.Count > 0)
            {
                ok = false;
                sb.AppendLine("LA INSTALACIÓN NO QUEDÓ COMPLETA. Las descargas automáticas NO están corriendo todavía.");
                foreach (var f in fallos) sb.AppendLine("  - " + f);
                sb.AppendLine("Revisa la bitácora (C:\\ProgramData\\BrosLMV\\Descargas\\logs) y el Visor de eventos; después vuelve a ejecutar este instalador.");
            }
            else if (avisos.Count > 0)
                sb.AppendLine("Instalado, con avisos (arriba). Las descargas corren solas en segundo plano, sin necesidad de tener la aplicación abierta.");
            else
                sb.AppendLine("Listo. Las descargas corren solas en segundo plano, sin necesidad de tener la aplicación abierta.");
            return sb.ToString();
        }

        static void DetenerServicioSiExiste()
        {
            try
            {
                using var sc = new ServiceController(NombreServicio);
                if (sc.Status != ServiceControllerStatus.Stopped)
                {
                    sc.Stop();
                    sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
                }
                EjecutarSc("delete \"" + NombreServicio + "\"");
            }
            catch { /* no existia -- primera instalacion, nada que detener */ }
        }

        static (bool exito, string error) InstalarYArrancarServicio(string rutaExe)
        {
            // sc.exe es quisquilloso con los espacios: "binPath= valor" (un espacio exacto
            // despues del "=", pegado a la palabra) -- no es un descuido de formato.
            // Inicio automatico RETRASADO: arranca despues de SQL Server y los demas servicios.
            string rutaArg = "binPath= \"\\\"" + rutaExe + "\\\"\" start= delayed-auto DisplayName= \"BrosLMV Descargas (SAT)\"";
            var (codigo, salida) = EjecutarSc("create \"" + NombreServicio + "\" " + rutaArg);
            if (codigo == 1073 || codigo == 1072)
            {
                // Ya existe (o quedo marcado para borrarse): se reconfigura en lugar de crear.
                (codigo, salida) = EjecutarSc("config \"" + NombreServicio + "\" " + rutaArg);
            }
            if (codigo != 0) return (false, "sc create devolvio codigo " + codigo + ": " + salida.Trim());

            EjecutarSc("description \"" + NombreServicio + "\" \"Descarga automatica de CFDI del SAT en segundo plano, sin ventanas visibles.\"");
            // Recuperacion siempre aplicada (instalacion nueva Y actualizacion).
            var errorRecuperacion = ConfigurarRecuperacion();
            if (errorRecuperacion != null) return (false, errorRecuperacion);

            try
            {
                using var sc = new ServiceController(NombreServicio);
                sc.Start();
                // Hasta 30 s para llegar a Running.
                sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
                // Que llegue a Running solo confirma que el proceso nació. Esperamos un momento
                // y refrescamos para detectar de inmediato un servicio que muere al leer su
                // configuración, en vez de declarar una actualización exitosa falsamente.
                System.Threading.Thread.Sleep(3000);
                sc.Refresh();
                if (sc.Status != ServiceControllerStatus.Running)
                    return (false, "el servicio arrancó pero se detuvo inmediatamente (estado: " + sc.Status + "). Revisa la bitácora de BrosLMV Descargas.");
                return (true, null);
            }
            catch (Exception ex)
            {
                return (false, "el servicio se creo pero no arranco en 30 s: " + ex.Message);
            }
        }

        // Reinicios que no se agotan: reset= 3600 (el contador de fallos se limpia cada hora) y la
        // ultima accion se repite, asi que el servicio siempre vuelve a intentarlo. failureflag 1:
        // tambien reinicia si el proceso termina con codigo de error "limpio" (excepcion del host).
        public static string ConfigurarRecuperacion()
        {
            var (c1, s1) = EjecutarSc("failure \"" + NombreServicio + "\" reset= 3600 actions= restart/60000/restart/60000/restart/120000");
            if (c1 != 0) return "sc failure devolvio codigo " + c1 + ": " + s1.Trim();
            var (c2, s2) = EjecutarSc("failureflag \"" + NombreServicio + "\" 1");
            if (c2 != 0) return "sc failureflag devolvio codigo " + c2 + ": " + s2.Trim();
            return null;
        }

        public const string NombreTareaVigilante = "BrosLMV Descargas Vigilante";

        static (bool exito, string error) CrearTareaVigilante()
        {
            try
            {
                string exe = Path.Combine(CarpetaCli, "BrosLMV.Descargas.exe");
                var psi = new ProcessStartInfo("schtasks.exe",
                    "/Create /TN \"" + NombreTareaVigilante + "\" /TR \"\\\"" + exe + "\\\" --vigilar\" /SC MINUTE /MO 15 /RU SYSTEM /RL HIGHEST /F")
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
                };
                using var p = Process.Start(psi);
                string salida = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                p.WaitForExit(20000);
                return p.ExitCode == 0 ? (true, null) : (false, "schtasks devolvio codigo " + p.ExitCode + ": " + salida.Trim());
            }
            catch (Exception ex) { return (false, ex.Message); }
        }

static (int codigo, string salida) EjecutarSc(string args)
        {
            var psi = new ProcessStartInfo("sc.exe", args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var p = Process.Start(psi);
            string salida = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit(15000);
            return (p.ExitCode, salida);
        }

        static string TextoIntervalo(TimeSpan t) =>
            t.TotalMinutes < 60 ? (int)t.TotalMinutes + " min" : (int)t.TotalHours + "h";

        static string EscaparJson(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");

        static void ExtractPayload(string dir)
        {
            var asm = Assembly.GetExecutingAssembly();
            string name = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("payload.zip", StringComparison.OrdinalIgnoreCase));
            if (name == null) throw new Exception("payload.zip no esta embebido en el ejecutable.");
            string zip = Path.Combine(dir, "_p.zip");
            using (var s = asm.GetManifestResourceStream(name))
            using (var fs = File.Create(zip)) s.CopyTo(fs);
            ZipFile.ExtractToDirectory(zip, dir);
            File.Delete(zip);
        }

        static void CopyDirectory(string src, string dst)
        {
            if (!Directory.Exists(src)) throw new Exception("Falta en el payload: " + src);
            Directory.CreateDirectory(dst);
            foreach (var dir in Directory.GetDirectories(src, "*", SearchOption.AllDirectories))
            {
                string rel = dir.Substring(src.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                Directory.CreateDirectory(Path.Combine(dst, rel));
            }
            foreach (var file in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
            {
                string rel = file.Substring(src.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                File.Copy(file, Path.Combine(dst, rel), true);
            }
        }

        // .NET no trae una API nativa para crear .lnk -- WScript.Shell (COM, viene con Windows
        // desde siempre) es el mecanismo estandar, sin necesitar ninguna referencia/paquete extra.
        static void CrearAccesoDirecto(string rutaExe, string rutaLnk)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(rutaLnk));
            Type tipoShell = Type.GetTypeFromProgID("WScript.Shell");
            dynamic shell = Activator.CreateInstance(tipoShell);
            try
            {
                dynamic acceso = shell.CreateShortcut(rutaLnk);
                acceso.TargetPath = rutaExe;
                acceso.WorkingDirectory = Path.GetDirectoryName(rutaExe);
                acceso.IconLocation = rutaExe;
                acceso.Description = "BrosLMV Descargas — descarga automática de CFDI del SAT";
                acceso.Save();
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
            }
        }
    }
}
