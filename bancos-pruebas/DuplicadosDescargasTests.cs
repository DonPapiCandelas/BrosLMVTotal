// BrosLMV - Botones personalizados para CONTPAQi Comercial PRO
// Copyright (C) 2026 Cristofer Candelas Garcia
// GPL-3.0-or-later. Ver LICENSE en la raiz del repositorio.

using System;
using System.Collections.Generic;
using System.Linq;
using BrosLMV.Bancos.Carga;
using BrosLMV.Bancos.Motor;
using Xunit;

namespace BrosLMV.Bancos.Pruebas
{
    // Escenario real: el cliente baja «del 1 al dia de hoy» varias veces en el mes (1-10, luego 1-15, luego 1-16...) y carga cada archivo.
    // Datos inventados.
    public class DuplicadosDescargasTests
    {
        private static DateTime D(int dia) { return new DateTime(2026, 11, dia); }

        private static BancoMov Mov(int dia, decimal cargo, decimal abono, decimal saldo, int orden)
        {
            return new BancoMov { Fecha = D(dia), Cargo = cargo, Abono = abono, Saldo = saldo, Orden = orden };
        }

        private static List<Existente> ComoCargados(IEnumerable<BancoMov> movs)
        {
            long id = 1;
            return movs.Select(m => new Existente { EdoCtaId = id++, Fecha = m.Fecha, Cargo = m.Cargo, Abono = m.Abono, Saldo = m.Saldo }).ToList();
        }

        [Fact]
        public void DescargaQueSeEncima_NoRepiteLoYaCargado()
        {
            var del1al10 = new List<BancoMov> { Mov(3, 0, 1000, 11000, 1), Mov(7, 200, 0, 10800, 2), Mov(10, 0, 500, 11300, 3) };
            var cargados = ComoCargados(del1al10);
            var del1al15 = new List<BancoMov> { Mov(3, 0, 1000, 11000, 1), Mov(7, 200, 0, 10800, 2), Mov(10, 0, 500, 11300, 3), Mov(14, 300, 0, 11000, 4) };
            var rep = Duplicados.Marcar(del1al15, cargados);
            Assert.Equal(3, rep.Count);
            Assert.DoesNotContain(del1al15[3], rep);
        }

        // Bug conocido (Duplicados.Conflicto trata un saldo distinto como otro movimiento). Se corrige en la Fase 2 del plan de estabilidad:
        // al arreglarlo, quitar el Skip y esta prueba debe pasar.
        [Fact(Skip = "Bug conocido: se corrige en la Fase 2 (duplicados con fecha atrasada)")]
        public void MovimientoConFechaAtrasada_NoHaceQueLoYaCargadoSeRepita()
        {
            // Bajada del 1 al 12: se cargan el 10 y el 12.
            var del1al12 = new List<BancoMov> { Mov(10, 0, 500, 10500, 1), Mov(12, 100, 0, 10400, 2) };
            var cargados = ComoCargados(del1al12);
            // Bajada del 1 al 15: el banco ya refleja un cargo de 50 con fecha 11 (llego tarde). El saldo de los renglones posteriores cambia.
            var del1al15 = new List<BancoMov> { Mov(10, 0, 500, 10500, 1), Mov(11, 50, 0, 10450, 2), Mov(12, 100, 0, 10350, 3) };
            var rep = Duplicados.Marcar(del1al15, cargados);
            Assert.Contains(del1al15[0], rep);       // el del 10 ya estaba
            Assert.Contains(del1al15[2], rep);       // el del 12 ya estaba aunque su saldo cambio
            Assert.DoesNotContain(del1al15[1], rep); // el del 11 es nuevo
        }
    }
}
