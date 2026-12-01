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

// SaludRegistro.cs -- decide QUE hallazgos de Salud merecen una linea en la bitacora. Antes el servicio escribia cada hora
// "ERROR: Salud: AVISO [...]" por cada hallazgo, repetido (miles de renglones al mes que tapaban lo importante).
// Ahora solo se anota cuando algo CAMBIA:
//   - Nuevo:    aparece un hallazgo que no estaba.
//   - Cambio:   el hallazgo ya estaba pero cambio de nivel, de texto, o su conteo cambio de forma relevante
//               (mas de 10 y al menos la mitad del valor anterior: asi un conteo que crece poco no hace ruido).
//   - Resuelto: estaba y ya no esta (o paso a "Todo bien").
// El estado vive en memoria: al reiniciar el servicio se vuelve a anotar UNA vez lo que siga pendiente.
// Los Avisos van a la bitacora (nivel Aviso); los Criticos nuevos o que empeoran van a la bitacora (nivel Error) y ademas
// al Registro de eventos de Windows (el llamador decide con EsParaRegistroDeEventos).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace BrosLMV.Descargas.Cola
{
    public enum TipoCambioSalud { Nuevo, Cambio, Resuelto }

    public sealed class CambioSalud
    {
        public TipoCambioSalud Tipo;
        public string Nivel;      // "CRITICO" o "AVISO" (el del hallazgo; en Resuelto, el que tenia)
        public string Texto;      // linea lista para la bitacora
        public bool EscaloACritico;   // ya estaba, pero antes no era critico
        // Solo Criticos nuevos (o que pasan a critico) van al Registro de eventos de Windows y se anotan como Error.
        public bool EsError => Nivel == "CRITICO" && (Tipo == TipoCambioSalud.Nuevo || EscaloACritico);
        public bool EsParaRegistroDeEventos => EsError;
    }

    public sealed class SaludRegistro
    {
        private readonly Dictionary<string, (string Nivel, string Detalle)> _anterior = new Dictionary<string, (string, string)>();
        private static readonly Regex Numeros = new Regex(@"\d+", RegexOptions.Compiled);

        // actuales: hallazgos NO "Ok" de ahora (empresa, nivel "CRITICO"/"AVISO", tema, detalle).
        public List<CambioSalud> Procesar(IEnumerable<(string Empresa, string Nivel, string Tema, string Detalle)> actuales)
        {
            var cambios = new List<CambioSalud>();
            var hoy = new Dictionary<string, (string Nivel, string Detalle)>();
            foreach (var h in actuales)
            {
                string clave = h.Empresa + "|" + h.Tema;
                hoy[clave] = (h.Nivel, h.Detalle);
                string linea = h.Nivel + " [" + h.Empresa + "] " + h.Tema + ": " + h.Detalle;
                if (!_anterior.TryGetValue(clave, out var antes))
                    cambios.Add(new CambioSalud { Tipo = TipoCambioSalud.Nuevo, Nivel = h.Nivel, Texto = "Salud: " + linea });
                else if (antes.Nivel != h.Nivel || CambioRelevante(antes.Detalle, h.Detalle))
                {
                    cambios.Add(new CambioSalud { Tipo = TipoCambioSalud.Cambio, Nivel = h.Nivel, Texto = "Salud (cambio): " + linea, EscaloACritico = antes.Nivel != "CRITICO" && h.Nivel == "CRITICO" });
                }
            }
            foreach (var kv in _anterior)
                if (!hoy.ContainsKey(kv.Key))
                {
                    int i = kv.Key.IndexOf('|');
                    cambios.Add(new CambioSalud { Tipo = TipoCambioSalud.Resuelto, Nivel = kv.Value.Nivel,
                        Texto = "Resuelto: [" + kv.Key.Substring(0, i) + "] " + kv.Key.Substring(i + 1) });
                }
            _anterior.Clear();
            foreach (var kv in hoy) _anterior[kv.Key] = kv.Value;
            return cambios;
        }

        // Cambio de texto (sin contar los numeros) o de conteo: el primer numero cambio por mas de 10 y al menos la mitad del anterior.
        internal static bool CambioRelevante(string antes, string ahora)
        {
            if (antes == ahora) return false;
            string sinNumerosA = Numeros.Replace(antes ?? "", "#"), sinNumerosB = Numeros.Replace(ahora ?? "", "#");
            if (sinNumerosA != sinNumerosB) return true;
            var a = Numeros.Matches(antes ?? "").Cast<Match>().Select(m => long.TryParse(m.Value, out var v) ? v : 0).ToList();
            var b = Numeros.Matches(ahora ?? "").Cast<Match>().Select(m => long.TryParse(m.Value, out var v) ? v : 0).ToList();
            if (a.Count == 0 || a.Count != b.Count) return a.Count != b.Count;
            long o = a[0], n = b[0];
            return Math.Abs(n - o) >= Math.Max(10, o / 2);
        }
    }
}
