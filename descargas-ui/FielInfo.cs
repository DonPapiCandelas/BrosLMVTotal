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

// FielInfo.cs -- lo que dice el certificado público (.cer) de la e.firma: nombre, RFC y vencimiento. Solo lee el .cer (nunca la llave ni
// la contraseña). Lo usan el asistente de empresas (para llenar nombre y RFC solo) y el pie del menú lateral.

using System;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;

namespace BrosLMV.DescargasUI
{
    internal static class FielInfo
    {
        internal sealed class Datos
        {
            public string Nombre;
            public string Rfc;
            public DateTime Vence;
        }

        // RFC de persona moral (3 letras) o física (4 letras) + fecha + homoclave.
        private static readonly Regex PatronRfc = new Regex(@"[A-ZÑ&]{3,4}\d{6}[A-Z0-9]{3}", RegexOptions.Compiled);

        // Devuelve null si el archivo no se puede leer como certificado.
        public static Datos LeerCer(string ruta)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(ruta) || !System.IO.File.Exists(ruta)) return null;
                using (var cer = new X509Certificate2(ruta))
                {
                    var m = PatronRfc.Match((cer.Subject ?? "").ToUpperInvariant());
                    return new Datos
                    {
                        Nombre = cer.GetNameInfo(X509NameType.SimpleName, false),
                        Rfc = m.Success ? m.Value : null,
                        Vence = cer.NotAfter
                    };
                }
            }
            catch { return null; }
        }
    }
}
