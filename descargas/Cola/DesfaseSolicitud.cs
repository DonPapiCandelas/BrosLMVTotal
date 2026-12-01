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

// DesfaseSolicitud.cs -- UNICA funcion que decide los parametros de una solicitud cuando el SAT no acepta repetir los
// mismos (CodEstatus 5002, "Se han agotado las solicitudes de por vida", o cuando se vuelve a pedir un rango que ya se
// pidio: barrido, retroactivo, faltantes, paquete perdido).
//
// Hecho comprobado: el SAT rechaza una solicitud con EXACTAMENTE los mismos parametros que ya recibio, pero si la fecha/hora de
// inicio o de fin cambia aunque sea un segundo la toma como solicitud nueva. Los CFDI se guardan por UUID unico, asi que
// traslapar rangos es seguro; ACHICAR un rango nunca (dejaria huecos). Por eso toda variante CONTIENE al rango original.
//
// Es una funcion pura (sin base de datos ni SAT): quien la llama le pasa las variantes que ya uso (salen de la tabla
// SolicitudDescarga, ver BrosSatDb.ObtenerVariantesUsadas) y ella regresa la primera que no se ha usado.

using System;
using System.Collections.Generic;
using System.Linq;

namespace BrosLMV.Descargas.Cola
{
    internal static class DesfaseSolicitud
    {
        // Mismo rango sin fracciones de segundo (el SAT recibe segundos enteros).
        public static (DateTime Desde, DateTime Hasta) Normalizar(DateTime desde, DateTime hasta) => (Segundos(desde), Segundos(hasta));

        private static DateTime Segundos(DateTime d) => new DateTime(d.Ticks - d.Ticks % TimeSpan.TicksPerSecond, d.Kind);

        // Regresa los parametros a pedir: el rango original si nunca se uso; si ya se uso, la primera variante ensanchada que
        // no este en 'usadas'. Orden de las variantes (siempre contienen al original, nunca lo achican):
        //   inicio -1 s; fin +1 s; inicio -2 s; fin +2 s; inicio -3 s; ...
        // El fin solo crece mientras no pase de 'ahora' ni del ultimo segundo (23:59:59) del dia de su fecha original: asi una
        // variante jamas cae en el dia siguiente (ese dia no se pidio) ni pide el futuro. Si el fin ya es "hoy", solo se mueve el inicio.
        public static (DateTime Desde, DateTime Hasta) ElegirVariante(DateTime desde, DateTime hasta, DateTime ahora,
            IEnumerable<(DateTime Desde, DateTime Hasta)> usadas)
        {
            var (d0, h0) = Normalizar(desde, hasta);
            var ocupadas = new HashSet<(long, long)>((usadas ?? Enumerable.Empty<(DateTime, DateTime)>())
                .Select(u => Normalizar(u.Desde, u.Hasta)).Select(u => (u.Desde.Ticks, u.Hasta.Ticks)));
            if (!ocupadas.Contains((d0.Ticks, h0.Ticks))) return (d0, h0);

            // Cuantos segundos puede crecer el fin sin salirse del dia ni pasar de 'ahora'.
            DateTime topeFin = h0.Date.AddDays(1).AddSeconds(-1);
            if (Segundos(ahora) < topeFin) topeFin = Segundos(ahora);
            long holgura = topeFin > h0 ? (long)(topeFin - h0).TotalSeconds : 0;

            // Cada n aporta como maximo 2 candidatas y el inicio (d0 - n s) es distinto en cada n: con n > |usadas| siempre hay una libre.
            for (int n = 1; n <= ocupadas.Count + 2; n++)
            {
                var d = d0.AddSeconds(-n);
                foreach (long crece in new[] { Math.Min(n - 1, holgura), Math.Min(n, holgura) })
                {
                    var h = h0.AddSeconds(crece);
                    if (!ocupadas.Contains((d.Ticks, h.Ticks))) return (d, h);
                }
            }
            throw new InvalidOperationException("No se pudo calcular una variante nueva de la solicitud."); // inalcanzable
        }

        // Rechazos que se corrigen cambiando los parametros: 5002 (mismos parametros) y "se han agotado las solicitudes de por vida".
        public static bool EsRechazoPorRepetido(string codEstatus, string mensaje)
        {
            if (string.Equals(codEstatus, "5002", StringComparison.Ordinal)) return true;
            if (string.IsNullOrEmpty(mensaje)) return false;
            return mensaje.IndexOf("por vida", StringComparison.OrdinalIgnoreCase) >= 0
                || mensaje.IndexOf("agotad", StringComparison.OrdinalIgnoreCase) >= 0
                || mensaje.IndexOf("mismos par", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
