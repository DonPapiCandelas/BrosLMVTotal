// BrosLMV - Botones personalizados para CONTPAQi Comercial PRO
// Copyright (C) 2026 Cristofer Candelas Garcia
// GPL-3.0-or-later. Ver LICENSE en la raiz del repositorio.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BrosLMV.Bancos.Motor
{
    public enum ComprobanteEstado { Cuadra, NoCuadra, SinVerificar }
    public enum CadenaSaldo { NoAplica, Verificada, Rota }

    // Un renglon (o pagina) del archivo que el lector vio y no uso.
    public class Descartado
    {
        public string Donde = "";                 // «pag. 3» / «fila 57»
        public string Texto = "";                 // el renglon original, recortado
        public string Motivo = "";
        public bool ParecioMovimiento;            // traia fecha o importe: puede ser un movimiento que no se cargo
        public static string Recortar(string t) { t = (t ?? "").Replace("\r", " ").Replace("\n", " ").Trim(); return t.Length > 150 ? t.Substring(0, 147) + "..." : t; }
    }

    // Regla: la app nunca dice «Listo» si no puede probar que leyo todo. Cada archivo leido trae este comprobante:
    // lo que se leyo, lo que se descarto, lo que el propio documento declara (totales, periodo, saldos) y el veredicto.
    public class Comprobante
    {
        public const int TopeDescartados = 500;

        // ---- lo que vio el lector ----
        public int PaginasTotal, PaginasSinTexto;                   // PDF
        public List<string> HojasIgnoradas = new List<string>();    // Excel: hojas con datos que no se usaron
        public int Leidos;
        public List<Descartado> Descartados = new List<Descartado>();
        public int DescartadosTotal;                                // incluye los que ya no caben en la lista
        public int DescartadosConImporte;                           // los que parecian movimiento
        public DateTime? FechaMin, FechaMax;

        // ---- lo que declara el documento (null = no lo trae) ----
        public int? DeclDepositosN, DeclRetirosN;
        public decimal? DeclDepositosImp, DeclRetirosImp;           // depositos = abonos, retiros = cargos
        public DateTime? PeriodoDesde, PeriodoHasta;
        public decimal? DeclSaldoInicial, DeclSaldoFinal;           // «Saldo Anterior» y «Saldo Final» del estado de cuenta (cuentas de cheques: el saldo sube con los abonos)
        public bool EsperaTotales;                                  // la estrategia de lectura normalmente trae totales: si faltan, es un hueco
        public bool ExigeAbonosYCargos;                             // para dar por buenos los totales hacen falta los de cargos Y los de abonos

        // ---- lo que se leyo, para compararlo ----
        public int LeidosDepositosN, LeidosRetirosN;
        public decimal LeidosDepositosImp, LeidosRetirosImp;
        public int ConSaldo;                                        // movimientos que traen saldo
        public CadenaSaldo Cadena = CadenaSaldo.NoAplica;
        public int Rupturas;

        // ---- veredicto ----
        public ComprobanteEstado Estado = ComprobanteEstado.SinVerificar;
        public List<string> Motivos = new List<string>();           // texto llano: que paso y que hacer
        public List<string> Confirmaciones = new List<string>();    // «Cuadra con lo que declara el estado de cuenta…»
        public string TextoNoCuadra = "";                           // lo que no cuadra, SIN contar el saldo corrido roto (eso lo atiende «Revisar»)

        public void Descartar(string donde, string texto, string motivo, bool parecioMovimiento)
        {
            DescartadosTotal++;
            if (parecioMovimiento) DescartadosConImporte++;
            if (Descartados.Count < TopeDescartados) Descartados.Add(new Descartado { Donde = donde, Texto = Descartado.Recortar(texto), Motivo = motivo, ParecioMovimiento = parecioMovimiento });
        }

        public void ContarLeidos(IEnumerable<BancoMov> movs)
        {
            var l = movs.ToList();
            Leidos = l.Count;
            LeidosDepositosN = l.Count(m => m.Abono != 0); LeidosRetirosN = l.Count(m => m.Cargo != 0);
            LeidosDepositosImp = l.Sum(m => m.Abono); LeidosRetirosImp = l.Sum(m => m.Cargo);
            ConSaldo = l.Count(m => m.Saldo.HasValue);
            FechaMin = l.Count > 0 ? l.Min(m => m.Fecha) : (DateTime?)null; FechaMax = l.Count > 0 ? l.Max(m => m.Fecha) : (DateTime?)null;
        }

        // Une lo que vio Interpretar (renglones descartados, fechas, saldo corrido) con lo que vio el lector del archivo.
        public void Absorber(Comprobante r)
        {
            foreach (var d in r.Descartados) if (Descartados.Count < TopeDescartados) Descartados.Add(d);
            DescartadosTotal += r.DescartadosTotal; DescartadosConImporte += r.DescartadosConImporte;
            Leidos = r.Leidos; LeidosDepositosN = r.LeidosDepositosN; LeidosRetirosN = r.LeidosRetirosN; LeidosDepositosImp = r.LeidosDepositosImp; LeidosRetirosImp = r.LeidosRetirosImp;
            ConSaldo = r.ConSaldo; FechaMin = r.FechaMin; FechaMax = r.FechaMax; Cadena = r.Cadena; Rupturas = r.Rupturas;
        }

        public void Evaluar()
        {
            var no = new List<string>(); var sin = new List<string>(); string cadenaRota = "";
            Motivos = new List<string>(); Confirmaciones = new List<string>();
            var ci = CultureInfo.InvariantCulture;

            // 1) totales y cantidades que declara el propio documento contra lo leido
            bool hayTotales = DeclDepositosN.HasValue || DeclRetirosN.HasValue || DeclDepositosImp.HasValue || DeclRetirosImp.HasValue;
            var difImp = new List<string>(); var difCant = new List<string>();
            if (DeclRetirosImp.HasValue) difImp.Add(BancoPdf.DifImporte(DeclRetirosImp.Value, LeidosRetirosImp, "cargos"));
            if (DeclDepositosImp.HasValue) difImp.Add(BancoPdf.DifImporte(DeclDepositosImp.Value, LeidosDepositosImp, "abonos"));
            if (DeclDepositosN.HasValue) difCant.Add(BancoPdf.DifCantidad(DeclDepositosN.Value, LeidosDepositosN, "depósitos"));
            if (DeclRetirosN.HasValue) difCant.Add(BancoPdf.DifCantidad(DeclRetirosN.Value, LeidosRetirosN, "retiros"));
            string t1 = BancoPdf.TextoNoCuadra(difImp), t2 = BancoPdf.TextoNoCuadra(difCant);
            if (t1.Length > 0) no.Add(t1);
            if (t2.Length > 0) no.Add(t2);
            bool totalesCuadran = hayTotales && no.Count == 0;
            if (totalesCuadran)
            {
                var pI = new List<string>();
                if (DeclRetirosImp.HasValue) pI.Add("cargos " + LeidosRetirosImp.ToString("#,##0.00", ci));
                if (DeclDepositosImp.HasValue) pI.Add("abonos " + LeidosDepositosImp.ToString("#,##0.00", ci));
                if (pI.Count > 0) Confirmaciones.Add("Cuadra con los totales del estado de cuenta: " + string.Join(" y ", pI) + ".");
                var pC = new List<string>();
                if (DeclDepositosN.HasValue) pC.Add(LeidosDepositosN + " depósitos");
                if (DeclRetirosN.HasValue) pC.Add(LeidosRetirosN + " retiros");
                if (pC.Count > 0) Confirmaciones.Add("Cuadra con lo que declara el estado de cuenta: " + string.Join(" y ", pC) + ".");
            }
            bool totalesSuficientes = totalesCuadran && (!ExigeAbonosYCargos || ((DeclDepositosImp.HasValue || DeclDepositosN.HasValue) && (DeclRetirosImp.HasValue || DeclRetirosN.HasValue)));
            if (EsperaTotales && !hayTotales) sin.Add("No encontré los totales del estado de cuenta: no puedo comprobar que se leyeron todos los movimientos. Revisa el detalle contra el PDF antes de cargar.");
            else if (totalesCuadran && !totalesSuficientes) sin.Add("El estado de cuenta no declara los cargos y los abonos completos: solo pude comprobar una parte. Revisa el detalle contra el PDF antes de cargar.");

            // 1b) saldo anterior + abonos - cargos debe dar el saldo final que declara el propio documento
            if (DeclSaldoInicial.HasValue && DeclSaldoFinal.HasValue)
            {
                decimal esperado = DeclSaldoInicial.Value + LeidosDepositosImp - LeidosRetirosImp;
                if (Math.Abs(esperado - DeclSaldoFinal.Value) > 0.011m)
                    no.Add("El saldo anterior (" + DeclSaldoInicial.Value.ToString("#,##0.00", ci) + ") más los abonos (" + LeidosDepositosImp.ToString("#,##0.00", ci) + ") menos los cargos (" + LeidosRetirosImp.ToString("#,##0.00", ci) +
                        ") da " + esperado.ToString("#,##0.00", ci) + ", pero el estado de cuenta dice saldo final " + DeclSaldoFinal.Value.ToString("#,##0.00", ci) + ": falta o sobra algún movimiento.");
                else Confirmaciones.Add("Cuadra con el saldo del estado de cuenta: saldo anterior " + DeclSaldoInicial.Value.ToString("#,##0.00", ci) + " + abonos − cargos = saldo final " + DeclSaldoFinal.Value.ToString("#,##0.00", ci) + ".");
            }

            // 2) periodo
            if (PeriodoDesde.HasValue && PeriodoHasta.HasValue && FechaMin.HasValue && FechaMax.HasValue && (FechaMin.Value < PeriodoDesde.Value || FechaMax.Value > PeriodoHasta.Value))
                no.Add("Hay movimientos del " + FechaMin.Value.ToString("dd/MM/yyyy") + " al " + FechaMax.Value.ToString("dd/MM/yyyy") + " y el estado de cuenta es del " + PeriodoDesde.Value.ToString("dd/MM/yyyy") + " al " + PeriodoHasta.Value.ToString("dd/MM/yyyy") + ": no lo cargues; avisa a soporte.");

            string textoNo = string.Join(" ", no);

            // 3) saldo corrido
            if (Cadena == CadenaSaldo.Rota) cadenaRota = "El saldo corrido no cuadra en " + Rupturas + " renglón(es): falta algún movimiento, el archivo está incompleto o se mezclaron cuentas.";
            bool cadenaTodos = Cadena == CadenaSaldo.Verificada && Leidos > 0 && ConSaldo == Leidos;
            if (!totalesSuficientes)
            {
                if (Cadena == CadenaSaldo.NoAplica) sin.Add("El archivo no trae saldos ni totales: no puedo comprobar que esté completo. Revísalo contra el original antes de cargar.");
                else if (Cadena == CadenaSaldo.Verificada && !cadenaTodos) sin.Add("Solo " + ConSaldo + " de " + Leidos + " movimientos traen saldo: no puedo comprobar que no falte alguno. Revísalo contra el original antes de cargar.");
            }

            // 4) lo que no se uso
            if (PaginasSinTexto > 0) sin.Add(PaginasSinTexto + " de " + PaginasTotal + " página(s) del PDF no traen texto (imagen escaneada): puede haber movimientos que no leí. Pide el archivo en CSV o Excel.");
            if (DescartadosConImporte > 0)
            {
                var muestra = Descartados.Where(d => d.ParecioMovimiento).Take(3).Select(d => d.Donde).ToList();
                sin.Add(DescartadosConImporte + " renglón(es) parecen movimientos pero no los pude leer" + (muestra.Count > 0 ? " (" + string.Join(", ", muestra) + ")" : "") + ": revísalos contra el original antes de cargar.");
            }
            if (HojasIgnoradas.Count > 0) sin.Add("El libro trae otras hojas con datos que no se leyeron (" + string.Join(", ", HojasIgnoradas) + "): si tienen movimientos, cárgalos por separado.");

            // veredicto
            TextoNoCuadra = textoNo;
            Motivos.AddRange(no); if (cadenaRota.Length > 0) Motivos.Add(cadenaRota);
            if (no.Count > 0 || cadenaRota.Length > 0) { Estado = ComprobanteEstado.NoCuadra; return; }
            bool probado = totalesSuficientes || cadenaTodos;
            if (!probado) { Estado = ComprobanteEstado.SinVerificar; Motivos.AddRange(sin); if (Motivos.Count == 0) Motivos.Add("No pude comprobar que el archivo esté completo."); return; }
            if (totalesSuficientes)
            {
                // los totales del propio documento mandan: lo demas queda como nota
                foreach (var s in sin) if (!s.StartsWith("No encontré los totales")) Confirmaciones.Add("Nota: " + s);
                Estado = ComprobanteEstado.Cuadra; return;
            }
            // cadena de saldo verificada, sin totales: lo no usado impide dar el archivo por completo
            sin.RemoveAll(s => s.StartsWith("El archivo no trae saldos") || s.StartsWith("Solo "));
            if (sin.Count > 0) { Estado = ComprobanteEstado.SinVerificar; Motivos.AddRange(sin); return; }
            Confirmaciones.Add("Cuadra: el saldo corrido de los " + Leidos + " movimientos es consistente.");
            Estado = ComprobanteEstado.Cuadra;
        }
    }
}
