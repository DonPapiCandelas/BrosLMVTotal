// BrosLMV - Botones personalizados para CONTPAQi Comercial PRO
// Copyright (C) 2026 Cristofer Candelas Garcia
// GPL-3.0-or-later. Ver LICENSE en la raiz del repositorio.

using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace BrosLMV.Bancos.Motor
{
    public static partial class BancoPdf
    {
        private sealed class P { public string T; public double L, R, Y; public double C { get { return (L + R) / 2; } } }
        private sealed class Lin { public double Y; public List<P> W = new List<P>(); public string Txt { get { return string.Join(" ", W.Select(x => x.T)); } } }
        private sealed class M { public DateTime F; public string D = ""; public decimal Cargo, Abono; public decimal? Saldo; public double Centro = -1; }

        private static readonly Regex Monto = new Regex(@"^(\d{1,3}(,\d{3})+|\d{1,3})\.\d{2}$", RegexOptions.Compiled);
        private static readonly Dictionary<string, int> Meses = new Dictionary<string, int> { { "ENE", 1 }, { "FEB", 2 }, { "MAR", 3 }, { "ABR", 4 }, { "MAY", 5 }, { "JUN", 6 }, { "JUL", 7 }, { "AGO", 8 }, { "SEP", 9 }, { "OCT", 10 }, { "NOV", 11 }, { "DIC", 12 } };
        private static decimal Num(string s) { return decimal.Parse(s.Replace(",", ""), CultureInfo.InvariantCulture); }

        private static List<List<P>> Paginas(string ruta)
        {
            var res = new List<List<P>>();
            using (var doc = UglyToad.PdfPig.PdfDocument.Open(ruta))
                foreach (var pag in doc.GetPages())
                {
                    var l = new List<P>();
                    foreach (var w in pag.GetWords())
                    {
                        string t = (w.Text ?? "").Trim(); if (t.Length == 0) continue;
                        l.Add(new P { T = t, L = w.BoundingBox.Left, R = w.BoundingBox.Right, Y = pag.Height - w.BoundingBox.Top });
                    }
                    res.Add(l);
                }
            return res;
        }

        private static List<Lin> Lineas(List<P> ws)
        {
            var lins = new List<Lin>();
            foreach (var w in ws.OrderBy(x => x.Y).ThenBy(x => x.L))
            {
                var l = lins.LastOrDefault();
                if (l == null || Math.Abs(w.Y - l.Y) > 2.5) { l = new Lin { Y = w.Y }; lins.Add(l); }
                l.W.Add(w);
            }
            foreach (var l in lins) l.W = l.W.OrderBy(x => x.L).ToList();
            return lins;
        }

        // Devuelve la tabla (preambulo "Cuenta: N", encabezado, renglones) y notas para la persona.
        // Texto de las primeras paginas, el mismo que ven las condiciones de "pdf contiene".
        public static string TextoInicial(string ruta)
        {
            var pags = Paginas(ruta);
            return string.Join(" ", pags.Take(2).SelectMany(p => p.Select(w => w.T)));
        }

        public static List<string[]> Leer(string ruta, List<string> notas)
        {
            BrosLMV.Bancos.Layouts.Layout usado;
            return Leer(ruta, notas, null, out usado);
        }

        public static List<string[]> Leer(string ruta, List<string> notas, IEnumerable<BrosLMV.Bancos.Layouts.Layout> layouts, out BrosLMV.Bancos.Layouts.Layout usado)
        {
            string incompleto;
            return Leer(ruta, notas, layouts, out usado, out incompleto);
        }

        public static List<string[]> Leer(string ruta, List<string> notas, IEnumerable<BrosLMV.Bancos.Layouts.Layout> layouts, out BrosLMV.Bancos.Layouts.Layout usado, out string incompleto)
        {
            Comprobante comp;
            return Leer(ruta, notas, layouts, out usado, out incompleto, out comp);
        }

        // Cuando el estado de cuenta declara mas (o menos) de lo que se leyo: texto de lo que falta y que hacer.
        // Une las diferencias («faltan 107 depositos», «sobran $50.00 en cargos») y las deja en una frase para la persona.
        public static string TextoNoCuadra(IEnumerable<string> diferencias)
        {
            var d = diferencias.Where(x => !string.IsNullOrEmpty(x)).ToList();
            if (d.Count == 0) return "";
            // «faltan 107 depositos y faltan 32 retiros» se dice «faltan 107 depositos y 32 retiros»
            for (int i = d.Count - 1; i > 0; i--)
                foreach (var v in new[] { "faltan ", "sobran " })
                    if (d[i].StartsWith(v) && d[i - 1].StartsWith(v)) d[i] = d[i].Substring(v.Length);
            string t = d.Count == 1 ? d[0] : string.Join(", ", d.Take(d.Count - 1)) + " y " + d[d.Count - 1];
            return char.ToUpperInvariant(t[0]) + t.Substring(1) + ": este PDF no se leyó completo. No lo cargues; avisa a soporte.";
        }

        // «faltan N que» / «sobran N que» (declarado - leido); null si cuadra.
        public static string DifCantidad(int declarado, int leido, string que)
        {
            int f = declarado - leido; if (f == 0) return null;
            return (f > 0 ? "faltan " : "sobran ") + Math.Abs(f) + " " + que;
        }

        // «faltan $X en que» / «sobran $X en que» (declarado - leido); null si cuadra.
        public static string DifImporte(decimal declarado, decimal leido, string que)
        {
            decimal f = declarado - leido; if (f == 0) return null;
            return (f > 0 ? "faltan $" : "sobran $") + Math.Abs(f).ToString("#,##0.00", CultureInfo.InvariantCulture) + " en " + que;
        }

        // El layout (de fabrica o de la empresa) que coincide con el texto del PDF dice con que estrategia se lee.
        // Ademas del texto de lo que no cuadra, entrega el comprobante de lectura (paginas, totales que declara el documento, descartados).
        public static List<string[]> Leer(string ruta, List<string> notas, IEnumerable<BrosLMV.Bancos.Layouts.Layout> layouts, out BrosLMV.Bancos.Layouts.Layout usado, out string incompleto, out Comprobante comp)
        {
            usado = null; incompleto = ""; comp = new Comprobante();
            var pags = Paginas(ruta);
            comp.PaginasTotal = pags.Count; comp.PaginasSinTexto = pags.Count(p => p.Count == 0);
            if (pags.Count == 0 || pags.All(p => p.Count == 0)) throw new InvalidOperationException("Este PDF no trae texto (parece una imagen escaneada). Pide al banco el archivo de movimientos en CSV, TXT o Excel.");
            string texto = string.Join(" ", pags.Take(2).SelectMany(p => p.Select(w => w.T)));
            var huella = BrosLMV.Bancos.Layouts.Catalogo.HuellaDe(new List<string[]>(), -1, Path.GetFileName(ruta), texto);
            var elegido = BrosLMV.Bancos.Layouts.Catalogo.Elegir(BrosLMV.Bancos.Layouts.Catalogo.Probar(layouts ?? BrosLMV.Bancos.Layouts.Catalogo.DeFabrica(), huella, "pdf"));
            if (elegido == null) throw new InvalidOperationException("No reconozco este PDF. Se leen los de BBVA (impresión de BBVANet, impresión del export y estado de cuenta oficial) y los de Banamex (MiCuenta y tarjeta de crédito). Para otro banco o formato, pide el archivo en CSV o Excel, o crea un layout en el editor (botón «Abrir en Layouts»).");
            usado = elegido.Layout;
            var movs = new List<M>(); string cuenta = "";
            switch ((usado.Pdf != null ? usado.Pdf.Estrategia : "").ToLowerInvariant())
            {
                case "estadocuenta": movs = EstadoCuenta(pags, comp, out cuenta); break;
                case "export": movs = Export(pags, notas, comp, out cuenta); break;
                case "banamexcuenta": movs = BanamexCuenta(pags, comp, notas, out cuenta); break;
                case "banamextarjeta": movs = BanamexTarjeta(pags, comp, out cuenta); break;
                case "bbvanet":
                case "zonas": movs = Zonas(pags, usado.Pdf, comp, out cuenta); break;
                default: throw new InvalidOperationException("El layout «" + usado.Nombre + "» no dice como leer el PDF (estrategia).");
            }
            // Comprobante: lo leido contra lo que el propio documento declara. El Analizador lo completa (saldo corrido) y lo vuelve a evaluar.
            comp.ContarLeidos(movs.Select(m => new BancoMov { Fecha = m.F, Cargo = m.Cargo, Abono = m.Abono, Saldo = m.Saldo }));
            comp.Evaluar();
            incompleto = comp.TextoNoCuadra;
            notas.AddRange(comp.Confirmaciones);
            if (comp.TextoNoCuadra.Length > 0) notas.Add(comp.TextoNoCuadra);
            notas.Insert(0, "PDF leído como " + usado.Nombre + ": " + movs.Count + " movimientos.");
            var filas = new List<string[]>();
            if (cuenta.Length > 0) filas.Add(new[] { "Cuenta: " + cuenta, "", "", "", "" });
            filas.Add(new[] { "Fecha", "Concepto / Referencia", "Cargo", "Abono", "Saldo" });
            var ci2 = CultureInfo.InvariantCulture;
            foreach (var m in movs)
                filas.Add(new[] { m.F.ToString("yyyy-MM-dd", ci2), m.D, m.Cargo != 0 ? m.Cargo.ToString("0.00", ci2) : "", m.Abono != 0 ? m.Abono.ToString("0.00", ci2) : "", m.Saldo.HasValue ? m.Saldo.Value.ToString("0.00", ci2) : "" });
            return filas;
        }

        private static string Desc(IEnumerable<Lin> lins, Func<P, bool> incluir)
        {
            var partes = new List<string>();
            foreach (var l in lins) { var t = string.Join(" ", l.W.Where(incluir).Select(w => w.T)); if (t.Length > 0) partes.Add(t); }
            return string.Join(" / ", partes);
        }

        private static string CuentaDe(List<P> pagina)
        {
            string t = string.Join(" ", Lineas(pagina).Select(l => l.Txt));
            var m = Regex.Match(t, @"(?i)cuenta:?\s*(\d{6,18})"); if (m.Success) return m.Groups[1].Value;
            m = Regex.Match(t, @"(?i)No\.\s*(?:de\s+)?Cuenta\s+(\d{6,18})"); return m.Success ? m.Groups[1].Value : "";
        }

        // ---------- A) impresion de BBVANet ----------
        // ---------- B) impresion del export (cargo/abono por cadena de saldos) ----------
        private static List<M> Export(List<List<P>> pags, List<string> notas, Comprobante comp, out string cuenta)
        {
            cuenta = ""; int nPag = 0;
            var res = new List<M>(); M act = null; var toks = new List<P>(); var desc = new List<string>();
            Action cerrar = () =>
            {
                if (act == null) return;
                var mt = toks.Where(w => Monto.IsMatch(w.T)).ToList();
                if (mt.Count >= 2) { act.Saldo = Num(mt[mt.Count - 1].T); var imp = mt[mt.Count - 2]; decimal v = Num(imp.T); act.Centro = imp.C; if (imp.C < 395) act.Cargo = v; else act.Abono = v; }
                else if (mt.Count == 1) { act.Saldo = Num(mt[0].T); }
                act.D = string.Join(" ", toks.Where(w => !Monto.IsMatch(w.T) && w.T != "$").Select(w => w.T));
                res.Add(act); act = null; toks = new List<P>();
            };
            foreach (var pg in pags)
            {
                nPag++;
                foreach (var l in Lineas(pg))
                {
                    string txt = l.Txt;
                    if (Regex.IsMatch(txt, @"(?i)bbvanet\.com|^https?:|^D.a\s+Concepto|^\d{1,2}/\d{1,2}/\d{2},")) continue;
                    if (Regex.IsMatch(l.W[0].T, @"^\d{2}-\d{2}-\d{4}$") && l.W[0].L < 60)
                    {
                        cerrar();
                        var d = l.W[0].T.Split('-'); act = new M { F = new DateTime(int.Parse(d[2]), int.Parse(d[1]), int.Parse(d[0])) };
                        toks.AddRange(l.W.Skip(1));
                    }
                    else if (act != null) toks.AddRange(l.W);
                    else if (l.W.Any(w => Monto.IsMatch(w.T))) comp.Descartar("pág. " + nPag, txt, "Trae un importe pero no empieza con una fecha: no sé a qué movimiento pertenece.", false);
                }
            }
            cerrar();
            // El cargo o abono real lo dice el saldo: del mas nuevo al mas viejo, saldo[i] = saldo[i+1] +/- importe[i].
            int corregidos = 0, sinSaldo = 0;
            for (int i = 0; i < res.Count; i++)
            {
                var m = res[i]; decimal imp = m.Cargo + m.Abono; if (imp == 0 || !m.Saldo.HasValue) { sinSaldo++; continue; }
                if (i + 1 >= res.Count || !res[i + 1].Saldo.HasValue) continue;
                decimal dif = m.Saldo.Value - res[i + 1].Saldo.Value;
                if (Math.Abs(dif - imp) < 0.011m && m.Abono == 0) { m.Abono = imp; m.Cargo = 0; corregidos++; }
                else if (Math.Abs(dif + imp) < 0.011m && m.Cargo == 0) { m.Cargo = imp; m.Abono = 0; corregidos++; }
            }
            if (corregidos > 0) notas.Add("En " + corregidos + " renglón(es) el cargo o abono se decidió por el cambio de saldo, porque la columna del PDF no era clara.");
            return res;
        }

        // ---------- C) estado de cuenta oficial ----------
        private static List<M> EstadoCuenta(List<List<P>> pags, Comprobante comp, out string cuenta)
        {
            cuenta = CuentaDe(pags[0]);
            string t0 = string.Join(" ", Lineas(pags[0]).Select(l => l.Txt));
            var per = Regex.Match(t0, @"DEL\s+(\d{2})/(\d{2})/(\d{4})\s+AL\s+(\d{2})/(\d{2})/(\d{4})");
            if (!per.Success) throw new InvalidOperationException(SinPeriodo);
            int anioFin = int.Parse(per.Groups[6].Value), mesFin = int.Parse(per.Groups[5].Value);
            comp.PeriodoDesde = FechaSegura(per.Groups[3].Value, per.Groups[2].Value, per.Groups[1].Value); comp.PeriodoHasta = FechaSegura(per.Groups[6].Value, per.Groups[5].Value, per.Groups[4].Value);
            comp.EsperaTotales = true; comp.ExigeAbonosYCargos = true;
            int nPag = 0;
            var res = new List<M>(); M act = null; var tramos = new List<string>();
            Action cerrar = () => { if (act != null) { act.D = string.Join(" / ", tramos); res.Add(act); act = null; tramos = new List<string>(); } };
            double rC = 0, rA = 0, rS = 0, rL = 0; bool hay = false;      // columnas: solo la primera pagina trae los titulos, las demas siguen con las mismas
            bool fin = false;                                               // «Total de Movimientos»: lo que sigue (apartados, avisos) ya no son movimientos
            foreach (var pg in pags)
            {
                nPag++;
                if (fin) break;
                var lins = Lineas(pg);
                var op = pg.FirstOrDefault(w => w.T.StartsWith("OPERACI", StringComparison.OrdinalIgnoreCase) && w.L > 450);
                var cargos = op == null ? null : pg.FirstOrDefault(w => w.T == "CARGOS" && Math.Abs(w.Y - op.Y) < 4 && w.L > 300); var abonos = op == null ? null : pg.FirstOrDefault(w => w.T == "ABONOS" && Math.Abs(w.Y - op.Y) < 4 && w.L > 300);
                var liq = pg.FirstOrDefault(w => w.T.StartsWith("LIQUIDACI", StringComparison.OrdinalIgnoreCase) && w.L > 500);
                double yIni;
                if (op != null && cargos != null && abonos != null)
                {
                    rC = cargos.R; rA = abonos.R; rS = op.R; rL = liq != null ? liq.R : op.R + 68; hay = true; yIni = op.Y + 6;
                }
                else if (hay)
                {
                    // pagina de continuacion: el detalle empieza debajo de «No. de Cliente» (el titulo de la pagina)
                    var cli = lins.FirstOrDefault(x => x.W.Count > 1 && x.W[0].T == "No." && x.W.Any(w => w.T.StartsWith("Cliente", StringComparison.OrdinalIgnoreCase)));
                    yIni = cli != null ? cli.Y + 6 : 125;
                }
                else continue;
                foreach (var l in lins.Where(x => x.Y > yIni))
                {
                    string txt = l.Txt;
                    if (Regex.IsMatch(txt, @"^Total de Movimientos", RegexOptions.IgnoreCase)) { fin = true; break; }
                    if (Regex.IsMatch(txt, @"^(Estado de Cuenta|PAGINA|No\.|Estimado Cliente)")) continue;
                    bool fila = l.W.Count >= 3 && l.W[0].L < 30 && Regex.IsMatch(l.W[0].T, @"^\d{2}/[A-Za-z]{3}$") && Regex.IsMatch(l.W[1].T, @"^\d{2}/[A-Za-z]{3}$");
                    IEnumerable<P> cuerpo;
                    if (fila)
                    {
                        cerrar();
                        var d = l.W[0].T.Split('/'); int mes; if (!Meses.TryGetValue(d[1].ToUpperInvariant(), out mes)) { comp.Descartar("pág. " + nPag, txt, "El mes «" + d[1] + "» no lo reconozco.", true); continue; }
                        var fd = FechaSegura((mes > mesFin ? anioFin - 1 : anioFin).ToString(), mes.ToString(), d[0]);
                        if (!fd.HasValue) { comp.Descartar("pág. " + nPag, txt, "La fecha «" + l.W[0].T + "» no es válida.", true); continue; }
                        act = new M { F = fd.Value };
                        cuerpo = l.W.Skip(2);
                    }
                    else
                    {
                        if (act == null || l.W[0].L < 80)
                        {
                            if (l.W.Any(w => w.R > 340 && Monto.IsMatch(w.T)) && !Regex.IsMatch(txt, @"(?i)^(SALDO|TOTAL)")) comp.Descartar("pág. " + nPag, txt, "Trae un importe pero no está dentro de un movimiento.", false);
                            continue;
                        }
                        cuerpo = l.W;
                    }
                    var textos = new List<string>();
                    foreach (var w in cuerpo)
                    {
                        if (w.R > 340 && Monto.IsMatch(w.T))
                        {
                            double dc = Math.Abs(w.R - rC), da = Math.Abs(w.R - rA), ds = Math.Abs(w.R - rS), dl = Math.Abs(w.R - rL); double mn = Math.Min(Math.Min(dc, da), Math.Min(ds, dl));
                            if (mn > 14) { textos.Add(w.T); continue; }
                            if (mn == dc) act.Cargo = Num(w.T); else if (mn == da) act.Abono = Num(w.T); else if (mn == ds) act.Saldo = Num(w.T);
                        }
                        else textos.Add(w.T);
                    }
                    if (textos.Count > 0) tramos.Add(string.Join(" ", textos));
                }
            }
            cerrar();
            // El propio estado de cuenta declara cuantos depositos y retiros hubo y sus totales: el Comprobante los compara con lo leido.
            var lin1 = Lineas(pags[0]);
            int? Declarado(string patron) { foreach (var l in lin1) { var m = Regex.Match(l.Txt, patron); if (m.Success) return int.Parse(m.Groups[1].Value); } return null; }
            comp.DeclDepositosN = Declarado(@"(?i)Dep.sitos\s*/\s*Abonos\s*\(\+\)\s+(\d+)"); comp.DeclRetirosN = Declarado(@"(?i)Retiros\s*/\s*Cargos\s*\(-\)\s+(\d+)");
            // Los totales de importe que trae el propio estado de cuenta (al final del detalle): si las sumas no coinciden, falta algun renglon.
            decimal? TotalImporte(string patron) { foreach (var pg in pags) foreach (var l in Lineas(pg)) if (Regex.IsMatch(l.Txt, patron)) { var mt = l.W.FirstOrDefault(w => Monto.IsMatch(w.T)); if (mt != null) return Num(mt.T); } return null; }
            comp.DeclRetirosImp = TotalImporte(@"(?i)^TOTAL IMPORTE CARGOS"); comp.DeclDepositosImp = TotalImporte(@"(?i)^TOTAL IMPORTE ABONOS");
            // «Saldo Anterior» y «Saldo Final» del resumen de la primera pagina.
            decimal? SaldoPrimera(string patron) { foreach (var l in lin1) { var m = Regex.Match(l.Txt, patron); if (m.Success) return Num(m.Groups[1].Value); } return null; }
            comp.DeclSaldoInicial = SaldoPrimera(@"(?i)\bSaldo\s+Anterior\b\s*\$?\s*(-?[\d,]+\.\d{2})"); comp.DeclSaldoFinal = SaldoPrimera(@"(?i)\bSaldo\s+Final\b(?!\s+Promedio)\s*(?:\(\+\))?\s*\$?\s*(-?[\d,]+\.\d{2})");
            return res;
        }

        private const string SinPeriodo = "No encontré el periodo del estado de cuenta; no puedo saber el año de los movimientos.";

        // Fecha o null si no existe (31 de febrero…): los textos del PDF no se dan por buenos.
        private static DateTime? FechaSegura(string anio, string mes, string dia)
        {
            int a, m, d;
            if (!int.TryParse(anio, out a) || !int.TryParse(mes, out m) || !int.TryParse(dia, out d)) return null;
            if (a < 1900 || a > 2200 || m < 1 || m > 12 || d < 1 || d > DateTime.DaysInMonth(a, m)) return null;
            return new DateTime(a, m, d);
        }
    }
}
