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

// RecuperadorHuerfanos.cs -- red de seguridad de "que nunca falte un XML": busca XML que SI estan en la carpeta de la empresa
// pero NO en la base (por ejemplo, el archivo se escribio y el guardado en la base fallo despues) y los importa. No toca el
// SAT ni escribe archivos: solo registra en la base lo que ya esta en disco. Corre como maximo una vez por hora por empresa.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BrosLMV.Descargas.Datos;
using Microsoft.Data.SqlClient;

namespace BrosLMV.Descargas.Cola
{
    internal static class RecuperadorHuerfanos
    {
        private static readonly Regex Guid36 = new Regex(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", RegexOptions.Compiled);
        private const int MaxPorBarrido = 5000;

        // Regresa cuantos XML se importaron.
        public static int Barrer(SqlConnection conn, EmpresaFila empresa, bool ignorarPeriodicidad = false)
        {
            string clave = "Huerfanos|" + empresa.RFC;
            if (!ignorarPeriodicidad)
            {
                var ultimo = BrosSatDb.LeerEstado(conn, clave);
                if (ultimo.HasValue && (DateTime.UtcNow - ultimo.Value).TotalMinutes < 60) return 0;
            }
            BrosSatDb.GuardarEstado(conn, clave);

            string carpeta = string.IsNullOrWhiteSpace(empresa.CarpetaXml) ? "xml" : empresa.CarpetaXml;
            if (!Directory.Exists(carpeta)) return 0;
            string raiz = Path.GetFullPath(carpeta);

            var (rutasConocidas, uuidsConocidos) = BrosSatDb.ObtenerRutasYUuidsConocidos(conn);
            int importados = 0, revisados = 0;
            var uuidsImportados = new List<Guid>();

            foreach (var archivo in EnumerarXml(raiz))
            {
                if (importados >= MaxPorBarrido) break;
                if (rutasConocidas.Contains(archivo)) continue;
                var m = Guid36.Match(Path.GetFileName(archivo));
                if (m.Success && Guid.TryParse(m.Value, out var uuidNombre) && uuidsConocidos.Contains(uuidNombre)) continue; // duplicado de uno ya registrado

                revisados++;
                try
                {
                    var p = CfdiXmlParser.Parsear(File.ReadAllText(archivo));
                    if (uuidsConocidos.Contains(p.UUID)) continue;
                    bool nuestro = string.Equals(p.RFCEmisor, empresa.RFC, StringComparison.OrdinalIgnoreCase)
                                || string.Equals(p.RFCReceptor, empresa.RFC, StringComparison.OrdinalIgnoreCase);
                    if (!nuestro) continue;

                    int cfdiId = BrosSatDb.GuardarCfdiRecibido(conn, p, archivo, out bool esNuevo);
                    BrosSatDb.GuardarRelaciones(conn, p);
                    BrosSatDb.GuardarConceptos(conn, cfdiId, p.Conceptos);
                    BrosSatDb.GuardarPagosDocumentos(conn, cfdiId, p.PagosDocumentos);
                    uuidsConocidos.Add(p.UUID);
                    if (esNuevo) { importados++; uuidsImportados.Add(p.UUID); }
                }
                catch (Exception ex)
                {
                    // No es un CFDI legible o no se pudo guardar: se anota y se sigue (se vuelve a intentar en el siguiente barrido).
                    Bitacora.EscribirError("    Barrido de huerfanos: no se pudo importar " + archivo + ": " + ex.Message);
                }
            }

            if (importados > 0)
                Bitacora.Escribir("  " + empresa.Nombre + ": " + importados + " XML estaban en disco pero no en la base y se importaron (" +
                    string.Join(", ", uuidsImportados.Take(10).Select(u => u.ToString().ToUpperInvariant())) + (importados > 10 ? ", ..." : "") + ").");
            return importados;
        }

        // Todos los .xml bajo la carpeta de la empresa, sin entrar a las carpetas internas (_metadata, _errores, _paquetes).
        private static IEnumerable<string> EnumerarXml(string raiz)
        {
            var pendientes = new Stack<string>();
            pendientes.Push(raiz);
            while (pendientes.Count > 0)
            {
                string dir = pendientes.Pop();
                IEnumerable<string> subdirs = Enumerable.Empty<string>(), archivos = Enumerable.Empty<string>();
                try { subdirs = Directory.EnumerateDirectories(dir).ToList(); archivos = Directory.EnumerateFiles(dir, "*.xml").ToList(); }
                catch { continue; }
                foreach (var a in archivos) yield return a;
                foreach (var d in subdirs)
                    if (!Path.GetFileName(d).StartsWith("_", StringComparison.Ordinal)) pendientes.Push(d);
            }
        }
    }
}
