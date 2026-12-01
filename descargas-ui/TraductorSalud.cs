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

// TraductorSalud.cs -- presentación de los hallazgos de Salud para el usuario: texto humano y con acentos, y si requiere acción suya
// (rojo) o se resuelve solo (ámbar). Salud.cs (lógica) no se toca; los diagnósticos copiados siguen usando el texto original.

using System.Text.RegularExpressions;
using BrosLMV.Descargas.Datos;

namespace BrosLMV.DescargasUI
{
    internal static class TraductorSalud
    {
        internal sealed class Resultado
        {
            public string Titulo;
            public string Texto;
            public bool RequiereAccion;   // rojo solo si el usuario tiene que hacer algo
        }

        public static Resultado Traducir(HallazgoSalud h)
        {
            string t = h.Tema ?? "", d = h.Detalle ?? "";
            var r = new Resultado { Titulo = Titulo(t), Texto = Acentuar(d) };
            Match m;
            if (t == "Servicio" && h.Nivel == NivelSalud.Critico) { r.Texto = "La descarga automática está detenida; no se está descargando nada."; r.RequiereAccion = true; }
            else if (t == "Servicio" && h.Nivel == NivelSalud.Aviso) r.Texto = "La descarga automática no ha dado señales recientes.";
            else if (t == "e.firma") { r.Texto = Acentuar(d); r.RequiereAccion = h.Nivel == NivelSalud.Critico; }
            else if (t.StartsWith("Cobertura ") && (m = Regex.Match(d, @"(\d+) dia\(s\) sin cubrir, el mas antiguo desde (\S+?)\.")).Success)
            {
                string tipo = t.EndsWith("Emitidos") ? "emitidos" : "recibidos";
                int n = int.Parse(m.Groups[1].Value);
                r.Titulo = "Días por descargar";
                r.Texto = "Faltan días por descargar de " + tipo + " desde el " + m.Groups[2].Value + " (" + n + (n == 1 ? " día" : " días") + "). Se piden solos.";
            }
            else if (t == "XML sin guardar" && h.Nivel == NivelSalud.Critico) { r.Texto = Acentuar(d); r.RequiereAccion = true; }
            else if (t == "Archivos XML" && h.Nivel == NivelSalud.Critico) { r.Titulo = "XML perdidos"; r.Texto = Acentuar(d); r.RequiereAccion = true; }
            return r;
        }

        private static string Titulo(string tema)
        {
            switch (tema)
            {
                case "Verificacion contra el SAT": return "Comparación con el reporte del SAT";
                case "Estatus (cancelaciones)": return "Estatus de cancelación";
                case "Rechazos del SAT": return "Rechazos del SAT";
                case "Solicitudes": return "Solicitudes";
                case "Paquetes": return "Paquetes del SAT";
                case "XML descargados": return "XML descargados";
                case "Revision de solicitudes y descargas": return "Revisión de solicitudes y descargas";
                case "Freno de rechazos": return "Pausa por rechazos";
                default: return tema.Replace("Cobertura ", "Cobertura de ").Replace("Cancelaciones con documento", "Cancelaciones con documento");
            }
        }

        // Acentos y términos comunes de los textos de Salud.cs (escritos sin acentos a propósito en la lógica).
        private static readonly (string de, string a)[] Reemplazos =
        {
            ("dia(s)", "día(s)"), (" dias", " días"), (" dia ", " día "), ("Todavia", "Todavía"), ("todavia", "todavía"), ("ultimo", "último"), ("Ultima", "Última"), ("ultima", "última"),
            ("ultimas", "últimas"), ("mas antiguo", "más antiguo"), ("mas de", "más de"), ("Vencio", "Venció"), ("Renuevala", "Renuévala"), ("version", "versión"), ("esta detenido", "está detenido"),
            ("esta instalado", "está instalado"), ("no esta", "no está"), ("estan", "están"), ("Aun no hay Metadata del SAT", "Aún no hay reporte del SAT"), ("Metadata", "reporte del SAT"),
            ("bitacora", "Ajustes > Actividad"), ("parametros", "parámetros"), ("tambien", "también"), ("Sin latido", "Sin señal"), ("latido", "señal"), ("pasada", "revisión"),
            ("se esta descargando", "se está descargando"), ("CFDI", "comprobante(s)"), ("rechazos seguidos", "rechazos seguidos"), ("verifico", "verificó"), ("verificar", "verificar"),
            ("Aceptada", "aceptada"), ("movio", "movió"), ("estatus", "estatus"), ("atorado", "atorado"), ("segun", "según"), ("revision", "revisión"), ("conexion", "conexión"),
        };

        public static string Acentuar(string texto)
        {
            if (string.IsNullOrEmpty(texto)) return texto;
            foreach (var (de, a) in Reemplazos) texto = texto.Replace(de, a);
            return texto;
        }
    }
}
