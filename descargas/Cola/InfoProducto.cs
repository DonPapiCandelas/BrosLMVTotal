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

// InfoProducto.cs -- version visible del producto BrosLMV.Descargas. La fuente unica es
// descargas\VersionDescargas.props (la importan todos los proyectos); aqui solo se lee de lo que
// quedo compilado en el ensamblado, para mostrarla en la UI, la bitacora, el latido y el diagnostico.

using System;
using System.Reflection;

namespace BrosLMV.Descargas.Cola
{
    public static class InfoProducto
    {
        public const string Nombre = "BrosLMV Descargas";

        // "3.5.0" (sin el sufijo "+hash" que agrega el SDK).
        public static string Version
        {
            get
            {
                var asm = typeof(InfoProducto).Assembly;
                string v = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
                if (string.IsNullOrWhiteSpace(v)) v = asm.GetName().Version?.ToString(3) ?? "0.0.0";
                int mas = v.IndexOf('+');
                return mas >= 0 ? v.Substring(0, mas) : v;
            }
        }

        public static string NombreConVersion => Nombre + " " + Version;
    }
}
