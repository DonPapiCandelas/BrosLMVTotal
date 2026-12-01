// BrosLMV - Botones personalizados para CONTPAQi Comercial PRO
// Copyright (C) 2026 Cristofer Candelas Garcia
// GPL-3.0-or-later. Ver LICENSE en la raiz del repositorio.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BrosLMV.Bancos.Carga
{
    // Un renglon vigente del estado de cuenta, tal como entra al calculo del saldo corrido.
    public class RenglonSaldo
    {
        public long EdoCtaId;
        public DateTime Fecha;
        public int? Posicion;            // orden dentro del dia (solo los que cargo Bancos); null = no lo cargo Bancos o es una carga vieja
        public decimal Cargo, Abono;
        public decimal? Balance;         // lo que Comercial tiene hoy en el renglon
        public decimal? SaldoBanco;      // el saldo que dio el banco, ya en el sentido del calculo (abonos suman, cargos restan; en tarjetas la deuda va negativa)
    }

    public class AjusteSaldo
    {
        public long EdoCtaId;
        public DateTime Fecha;
        public decimal? Antes;
        public decimal Nuevo;
    }

    // Lo que hizo (o haria, en una vista previa) un recalculo del saldo de una cuenta.
    public class ResultadoSaldo
    {
        public long Cuenta;
        public Guid Lote;
        public DateTime Desde;                                // desde donde se recalculo (puede ser anterior a lo pedido si el saldo inicial capturado es anterior)
        public decimal Inicial;                               // saldo con que empieza el recorrido
        public string Origen = "";                            // de donde salio el saldo inicial, en texto llano
        public bool SinSaldoInicial;
        public decimal Abonos, Cargos, Final;
        public int Renglones;                                 // renglones recorridos
        public int Ajustados;                                 // renglones cuyo Balance cambio
        public int Diferencias;                               // renglones donde el calculado no coincide con el saldo del banco
        public DateTime? PrimeraDiferenciaFecha;
        public decimal PrimeraDiferencia;                     // calculado - banco
        public bool Aplicado;

        public string TextoDiferencias
        {
            get
            {
                if (Diferencias == 0) return "";
                var ci = new CultureInfo("es-MX");
                return (Diferencias == 1 ? "1 renglón no coincide" : Diferencias + " renglones no coinciden") + " con el saldo que dio el banco; el primero es del " + PrimeraDiferenciaFecha.Value.ToString("dd/MM/yyyy") +
                    " (diferencia " + PrimeraDiferencia.ToString("C2", ci) + "). Puede faltar un movimiento por cargar o haber uno de más.";
            }
        }

        // «Saldo inicial $X (origen) + abonos $Y − cargos $Z = saldo final $W»
        public string Resumen
        {
            get
            {
                var ci = new CultureInfo("es-MX");
                return "Saldo inicial " + Inicial.ToString("C2", ci) + " (" + Origen + ") + abonos " + Abonos.ToString("C2", ci) + " − cargos " + Cargos.ToString("C2", ci) + " = saldo final " + Final.ToString("C2", ci);
            }
        }
    }

    // La cuenta pura del saldo corrido, sin base de datos (para probarla sola).
    public static class SaldoCalculo
    {
        public const decimal Tolerancia = 0.01m;

        // Orden de una cuenta: dia, luego la posicion que le dio Bancos dentro del dia (los renglones sin posicion van al final del dia), luego el numero de renglon.
        public static List<RenglonSaldo> Ordenar(IEnumerable<RenglonSaldo> renglones)
        {
            return renglones.OrderBy(r => r.Fecha.Date).ThenBy(r => r.Posicion ?? int.MaxValue).ThenBy(r => r.EdoCtaId).ToList();
        }

        // Si no hay saldo anterior en Comercial: el primer renglon (en orden) que trae saldo del banco da el saldo con que empezo el recorrido
        // (su saldo menos todo lo que movieron los renglones hasta el, el propio incluido). null = ningun renglon trae saldo del banco.
        public static decimal? AnclaDesdeBanco(List<RenglonSaldo> ordenados)
        {
            decimal movido = 0m;
            foreach (var r in ordenados)
            {
                movido += r.Abono - r.Cargo;
                if (r.SaldoBanco.HasValue) return Math.Round(r.SaldoBanco.Value - movido, 2);
            }
            return null;
        }

        // Recorre en orden: saldo = anterior + abono - cargo. Llena el resultado y devuelve solo los renglones cuyo Balance cambia (a 2 decimales).
        public static List<AjusteSaldo> Recorrer(List<RenglonSaldo> ordenados, decimal ancla, ResultadoSaldo res)
        {
            var ajustes = new List<AjusteSaldo>();
            decimal saldo = Math.Round(ancla, 2);
            res.Inicial = saldo; res.Renglones = ordenados.Count; res.Abonos = 0; res.Cargos = 0; res.Diferencias = 0; res.PrimeraDiferenciaFecha = null; res.PrimeraDiferencia = 0;
            foreach (var r in ordenados)
            {
                saldo = Math.Round(saldo + r.Abono - r.Cargo, 2);
                res.Abonos += r.Abono; res.Cargos += r.Cargo;
                decimal? actual = r.Balance.HasValue ? Math.Round(r.Balance.Value, 2) : (decimal?)null;
                if (actual != saldo) ajustes.Add(new AjusteSaldo { EdoCtaId = r.EdoCtaId, Fecha = r.Fecha, Antes = r.Balance, Nuevo = saldo });
                if (r.SaldoBanco.HasValue && Math.Abs(saldo - r.SaldoBanco.Value) > Tolerancia)
                {
                    res.Diferencias++;
                    if (!res.PrimeraDiferenciaFecha.HasValue) { res.PrimeraDiferenciaFecha = r.Fecha.Date; res.PrimeraDiferencia = Math.Round(saldo - r.SaldoBanco.Value, 2); }
                }
            }
            res.Final = saldo; res.Ajustados = ajustes.Count;
            return ajustes;
        }
    }
}
