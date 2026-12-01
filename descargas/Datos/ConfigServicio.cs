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

// ConfigServicio.cs -- configuracion del Servicio de Windows "BrosLMV Descargas", que reemplaza
// las 3 Tareas Programadas (pedido explicito del usuario 2026-08-19: "quiero todo en segundo
// plano... debe existir un servicio" -- las Tareas Programadas, al correr LogonType=Interactive
// con un exe de consola, abrian una ventana de CMD visible cada 10 minutos).
//
// %ProgramData% (no %LocalAppData%) porque el servicio corre como LocalSystem -- una carpeta de
// usuario no es confiable ahi. La UI (AutomatizacionWindow) lee/escribe el mismo archivo para
// cambiar el intervalo sin tocar el registro de tareas de Windows; el servicio lo relee en cada
// vuelta de su loop, asi que un cambio aplica solo, sin reiniciar el servicio.

using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BrosLMV.Descargas.Datos
{
    // Proteccion de la cadena de conexion (trae usuario/contrasena de SQL) en los archivos de
    // configuracion. DPAPI con ambito de MAQUINA (no de usuario): el servicio corre como
    // LocalSystem y la app/instalador como otro usuario, y los tres deben poder leer el mismo
    // valor. Entropia propia del producto (no se comparte con DpapiHelper ni con el addon).
    // Limite honesto: con ambito de maquina cualquier proceso local con permiso de leer el
    // archivo puede descifrarlo; por eso servicio.json ademas lleva ACL solo para SYSTEM y
    // Administradores (ver ConfigServicio.RestringirAcceso). Copiado a otro equipo no se abre.
    public static class ProteccionConfig
    {
        private const string Prefijo = "dpapi1:";
        private static readonly byte[] Entropia = Encoding.UTF8.GetBytes("BrosLMV.Descargas.Config.v1");

        public static string Proteger(string textoPlano)
        {
            byte[] datos = Encoding.UTF8.GetBytes(textoPlano ?? "");
            return Prefijo + Convert.ToBase64String(ProtectedData.Protect(datos, Entropia, DataProtectionScope.LocalMachine));
        }

        // Falla con un mensaje claro: nunca devuelve el valor cifrado como si fuera la cadena.
        public static string Desproteger(string valor)
        {
            if (string.IsNullOrWhiteSpace(valor) || !valor.StartsWith(Prefijo, StringComparison.Ordinal))
                throw new InvalidOperationException("El valor no esta cifrado con el formato esperado de BrosLMV Descargas.");
            try
            {
                byte[] datos = ProtectedData.Unprotect(Convert.FromBase64String(valor.Substring(Prefijo.Length)), Entropia, DataProtectionScope.LocalMachine);
                return Encoding.UTF8.GetString(datos);
            }
            catch (Exception ex) when (ex is CryptographicException || ex is FormatException)
            {
                throw new InvalidOperationException("No se pudo descifrar la configuracion protegida: se cifro en otro equipo o esta danada. " +
                    "Vuelve a escribir la conexion (instalador o Conexion de la aplicacion).", ex);
            }
        }

        // Solo SYSTEM y Administradores, sin heredar permisos de la carpeta (quita a Users).
        public static void RestringirAcceso(string ruta)
        {
            var fi = new FileInfo(ruta);
            var seguridad = fi.GetAccessControl();
            seguridad.SetAccessRuleProtection(true, false);
            foreach (FileSystemAccessRule regla in seguridad.GetAccessRules(true, false, typeof(SecurityIdentifier)))
                seguridad.RemoveAccessRuleAll(regla);
            seguridad.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
            seguridad.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
            fi.SetAccessControl(seguridad);
        }

        // Enmascara cualquier "Password=...", "Pwd=..." o "User Id=...;Password" de un texto
        // (cadenas de conexion, mensajes de error) antes de mostrarlo o registrarlo.
        public static string EnmascararSecretos(string texto)
        {
            if (string.IsNullOrEmpty(texto)) return texto;
            return System.Text.RegularExpressions.Regex.Replace(texto,
                @"(?i)\b(password|pwd)\s*=\s*(\""[^\""]*\""|'[^']*'|[^;\r\n]*)", m => m.Groups[1].Value + "=********");
        }
    }

    public sealed class ConfigServicio
    {
        [JsonIgnore]
        public string CadenaConexion { get; set; }
        public int IntervaloSolicitarMinutos { get; set; } = 120;

        // Lo que realmente se escribe a disco: la cadena cifrada.
        public string CadenaConexionProtegida
        {
            get => string.IsNullOrWhiteSpace(CadenaConexion) ? null : ProteccionConfig.Proteger(CadenaConexion);
            set { if (!string.IsNullOrWhiteSpace(value)) CadenaConexion = ProteccionConfig.Desproteger(value); }
        }

        // Solo para formato VIEJO (cadena en claro): se lee, se usa y se reescribe cifrada.
        [JsonPropertyName("CadenaConexion")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string CadenaConexionHeredada
        {
            get => null;
            set { if (!string.IsNullOrWhiteSpace(value) && string.IsNullOrWhiteSpace(CadenaConexion)) { CadenaConexion = value; _venia_en_claro = true; } }
        }
        private bool _venia_en_claro;

        // Para pruebas: ruta alterna (nunca el C:\ProgramData real).
        internal static string RutaPersonalizada;
        // Motivo por el que Cargar() devolvio null (si hubo archivo pero no se pudo usar).
        public static string UltimoError { get; private set; }

        public static string RutaArchivo => RutaPersonalizada ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "BrosLMV", "Descargas", "servicio.json");

        public static ConfigServicio Cargar()
        {
            UltimoError = null;
            if (!File.Exists(RutaArchivo)) return null;
            ConfigServicio c;
            try { c = JsonSerializer.Deserialize<ConfigServicio>(File.ReadAllText(RutaArchivo)); }
            catch (Exception ex) { UltimoError = ProteccionConfig.EnmascararSecretos("No se pudo leer " + RutaArchivo + ": " + ex.Message); return null; }
            if (c == null) return null;
            if (c._venia_en_claro)
            {
                // Migracion automatica del formato viejo: se reescribe cifrado en este momento.
                try { c.Guardar(); c._venia_en_claro = false; }
                catch (Exception ex) { UltimoError = "Configuracion en claro sin migrar (" + ex.Message + "): ejecuta como administrador."; }
            }
            return c;
        }

        public void Guardar()
        {
            string carpeta = Path.GetDirectoryName(RutaArchivo);
            Directory.CreateDirectory(carpeta);
            var opciones = new JsonSerializerOptions { WriteIndented = true };
            string json = JsonSerializer.Serialize(this, opciones);
            // El archivo se abre ANTES de restringir la ACL y se escribe por ese mismo manejador: asi nunca hay un instante en que la
            // cadena (cifrada) quede legible por Users, y la escritura no se corta aunque la ACL nueva ya no incluya a quien escribe.
            using (var fs = new FileStream(RutaArchivo, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
            {
                RestringirAcceso();
                var bytes = new System.Text.UTF8Encoding(false).GetBytes(json);
                fs.Write(bytes, 0, bytes.Length);
            }
        }

        // Solo pruebas: permite leer de vuelta el archivo sin ser administrador.
        internal static bool AplicarAcl = true;

        private void RestringirAcceso() { if (AplicarAcl) ProteccionConfig.RestringirAcceso(RutaArchivo); }
    }
}
