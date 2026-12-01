// BrosLMV - Botones personalizados para CONTPAQi Comercial PRO
// Copyright (C) 2026 Cristofer Candelas Garcia
// GPL-3.0-or-later. Ver LICENSE en la raiz del repositorio.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using BrosLMV.Bancos.Layouts;
using BrosLMV.Bancos.Motor;

namespace BrosLMV.Bancos.Carga
{
    // NoCuadra: el propio documento dice otra cosa (totales, periodo). SinVerificar: no hay con que probar que se leyo todo (sin saldos ni totales).
    // Ninguno de los dos es «Listo» hasta que la persona lo pida (CargarSinComprobar).
    public enum EstadoArchivo { Listo, Revisar, NoCuadra, SinVerificar, YaCargado, SinLayout, Error }

    // Los movimientos de un archivo que van a UNA cuenta (un archivo con varias cuentas o divisas se reparte en grupos).
    public class GrupoCuenta
    {
        public string CuentaArchivo = "";            // lo que dice el archivo: numero de cuenta, divisa o vacio
        public List<BancoMov> Movs = new List<BancoMov>();
        public CuentaBanco Cuenta;                   // donde se cargan (null = falta elegir)
        public SugerenciaCuenta Sugerencia = new SugerenciaCuenta();
        public bool Confirmada;                      // la persona la confirmo o la eligio
        public string AvisoContinuidad = "";         // el saldo inicial del archivo no continua el ultimo saldo que Comercial tiene de la cuenta
        public bool ContinuidadConfirmada;           // la persona ya vio el aviso y quiere cargar asi
        public bool SaldoDeuda;                      // el saldo del archivo es deuda (tarjeta de credito: sube con los cargos)
        public VistaSaldo Saldo;                     // saldo inicial + abonos - cargos = saldo final, como quedara en Comercial (null = aun sin cuenta)
        public HashSet<BancoMov> Repetidos = new HashSet<BancoMov>();
        public int Nuevos { get { return Movs.Count - Repetidos.Count; } }
        public IEnumerable<BancoMov> MovsNuevos { get { return Movs.Where(m => !Repetidos.Contains(m)); } }
    }

    // Lo que se vera en el saldo del estado de cuenta al cargar este grupo. En el sentido del calculo: abonos suman y cargos restan
    // (en una tarjeta de credito la deuda sale negativa).
    public class VistaSaldo
    {
        public bool HayInicial;                      // false = no hay de donde sacar el saldo inicial
        public decimal Inicial;
        public string Origen = "";                   // «último saldo en Comercial 15/03/2026» / «saldo del banco» / «saldo inicial capturado 01/03/2026» / «sin saldo inicial»
        public decimal Abonos, Cargos, Final;
        public decimal? FinalBanco;                  // el saldo final que trae el archivo, en el sentido del calculo
        public bool? CoincideBanco;                  // null = el archivo no trae saldo
        public bool EsDeuda;
        public DateTime Fecha;                       // primer dia del archivo (donde se captura el saldo inicial)

        public string Texto
        {
            get
            {
                var ci = new System.Globalization.CultureInfo("es-MX");
                if (!HayInicial) return "Sin saldo inicial · abonos " + Abonos.ToString("C2", ci) + " − cargos " + Cargos.ToString("C2", ci);
                return "Saldo inicial " + Inicial.ToString("C2", ci) + " (" + Origen + ") + abonos " + Abonos.ToString("C2", ci) + " − cargos " + Cargos.ToString("C2", ci) + " = saldo final " + Final.ToString("C2", ci);
            }
        }

        public string TextoBanco
        {
            get
            {
                if (!CoincideBanco.HasValue) return "El archivo no trae saldo del banco para compararlo.";
                var ci = new System.Globalization.CultureInfo("es-MX");
                if (CoincideBanco.Value) return "El saldo final coincide con el que trae el banco (" + FinalBanco.Value.ToString("C2", ci) + ").";
                return "El saldo final calculado no coincide con el del banco (" + FinalBanco.Value.ToString("C2", ci) + "); diferencia " + (Final - FinalBanco.Value).ToString("C2", ci) + ".";
            }
        }
    }

    public class AnalisisArchivo
    {
        public string Ruta = "", Nombre = "", Hash = "";
        public EstadoArchivo Estado;
        public string Chip = "";                     // texto corto del estado
        public string Mensaje = "";                  // detalle cuando algo fallo
        public HojaArchivo Hoja;
        public BancoDeteccion Deteccion;
        public BancoResultado Resultado;
        public Layout Layout;                        // el layout con el que se leyo (null = ninguno reconocio el archivo)
        public bool BancoSeguro;
        public string Incompleto = "";               // el PDF no cuadra con sus propios totales: faltan (o sobran) movimientos; no se carga salvo que la persona lo pida
        public Comprobante Comprobante;              // comprobante de lectura: lo leido contra lo que el documento declara, lo descartado, el saldo corrido
        public bool CargarSinComprobar;              // la persona eligio cargarlo aunque no cuadre o no se pueda comprobar
        public string AvisoBanco = "";               // el banco del archivo no es el de la cuenta elegida («El archivo es de X y la cuenta elegida es de Y…»)
        public bool BancoDistintoConfirmado;         // la persona dijo «Sí, es la cuenta correcta»
        public VeredictoArchivo Veredicto { get { return VeredictoArchivo.De(this); } }
        public CargaPrevia CargaPrevia;              // el mismo archivo (mismo hash) ya se cargo antes y no se deshizo
        public bool CargaPreviaConsultada;           // ya se pregunto: no se vuelve a consultar en cada Reevaluar
        public List<string> Notas = new List<string>();
        public List<GrupoCuenta> Grupos = new List<GrupoCuenta>();
        public int TotalMovs { get { return Grupos.Sum(g => g.Movs.Count); } }
        public int TotalNuevos { get { return Grupos.Sum(g => g.Nuevos); } }
        public int TotalRepetidos { get { return Grupos.Sum(g => g.Repetidos.Count); } }
        public string Banco { get { return Deteccion != null ? Deteccion.Banco : ""; } }
        public string Periodo
        {
            get
            {
                if (Resultado == null || !Resultado.Desde.HasValue) return "";
                var d = Resultado.Desde.Value; var h = Resultado.Hasta.Value;
                var ci = new System.Globalization.CultureInfo("es-MX");
                return d == h ? d.ToString("dd MMM yyyy", ci) : (d.Year == h.Year ? d.ToString("dd MMM", ci) + " – " + h.ToString("dd MMM yyyy", ci) : d.ToString("dd MMM yyyy", ci) + " – " + h.ToString("dd MMM yyyy", ci));
            }
        }
    }

    public delegate List<Existente> BuscarExistentes(long cuenta, DateTime desde, DateTime hasta);
    public delegate SaldoPrevio BuscarSaldoPrevio(long cuenta, DateTime fecha);
    public delegate CargaPrevia BuscarCargaPrevia(string archivoHash);
    public delegate SaldosConocidos BuscarSaldosIniciales(long cuenta, DateTime fecha);

    public static class Analizador
    {
        public static string HashDe(string ruta)
        {
            using (var sha = SHA256.Create()) using (var fs = File.OpenRead(ruta)) return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "");
        }

        public static AnalisisArchivo Analizar(string ruta, IEnumerable<Layout> layouts, List<CuentaBanco> cuentas, BuscarExistentes existentes, BuscarSaldoPrevio saldoPrevio = null, BuscarCargaPrevia cargaPrevia = null, BuscarSaldosIniciales saldosIniciales = null)
        {
            var a = new AnalisisArchivo { Ruta = ruta, Nombre = Path.GetFileName(ruta) };
            try
            {
                a.Hash = HashDe(ruta);
                var notas = new List<string>();
                var hojas = Lector.Leer(ruta, notas, layouts);
                if (hojas.Count == 0 || hojas[0].Filas.Count == 0) { a.Estado = EstadoArchivo.Error; a.Chip = "Vacío"; a.Mensaje = "El archivo no trae datos."; return a; }
                a.Hoja = hojas[0];
                a.Notas.AddRange(notas);
                a.Deteccion = BancoArchivo.Detectar(a.Hoja.Filas, a.Nombre, layouts);
                a.Layout = a.Deteccion.Layout;
                // PDF: el banco y el layout son los del layout de PDF que lo leyo (la tabla que arma el lector se parece a la de BBVA y no dice de que banco es)
                if (a.Hoja.LayoutPdf != null)
                {
                    // el layout mostrado es siempre el que de verdad leyo el PDF, aunque sea de los que sirven a varios bancos (Banco vacio)
                    a.Layout = a.Hoja.LayoutPdf; a.Deteccion.Layout = a.Hoja.LayoutPdf; a.Deteccion.Perfil = a.Hoja.LayoutPdf.Nombre;
                    if (!string.IsNullOrEmpty(a.Hoja.LayoutPdf.Banco)) { a.Deteccion.Banco = a.Hoja.LayoutPdf.Banco; a.Deteccion.Confianza = Math.Max(a.Deteccion.Confianza, 2); }
                }
                a.BancoSeguro = a.Deteccion.Confianza >= 2 && a.Deteccion.Banco.Length > 0;
                a.Notas.AddRange(a.Deteccion.Notas);
                a.Resultado = BancoArchivo.Interpretar(a.Hoja.Filas, a.Deteccion.Mapa);
                if (a.Resultado.Errores.Count > 0) { a.Estado = EstadoArchivo.Error; a.Chip = "No se pudo leer"; a.Mensaje = a.Resultado.Errores[0]; return a; }
                a.Notas.AddRange(a.Resultado.Avisos);

                // Comprobante de lectura: el del lector (paginas, totales que declara el documento) mas lo que vio Interpretar (descartados, saldo corrido).
                var comp = a.Hoja.Comprobante ?? new Comprobante();
                for (int h = 1; h < hojas.Count; h++) if (hojas[h].Filas.Count > 0) comp.HojasIgnoradas.Add(hojas[h].Nombre);
                comp.Absorber(a.Resultado.Comprobante);
                comp.Evaluar();
                a.Comprobante = comp;
                a.Incompleto = comp.TextoNoCuadra;
                if (a.Hoja.LayoutPdf == null) a.Notas.AddRange(comp.Confirmaciones);       // los PDF ya dejaron sus confirmaciones al leerse

                // un grupo por cuenta que dice el archivo
                foreach (var g in a.Resultado.Movs.GroupBy(m => m.CuentaArchivo ?? ""))
                    a.Grupos.Add(new GrupoCuenta { CuentaArchivo = g.Key, Movs = g.ToList() });
                string preambulo = a.Deteccion.CuentasPreambulo.FirstOrDefault();
                foreach (var g in a.Grupos)
                {
                    g.SaldoDeuda = a.Resultado.SaldoDeuda;
                    string declarada = g.CuentaArchivo.Length > 0 ? g.CuentaArchivo : (a.Grupos.Count == 1 ? (preambulo ?? "") : "");
                    decimal? saldoIni = a.Grupos.Count == 1 ? a.Resultado.SaldoInicial : null;
                    g.Sugerencia = SugeridorDeCuenta.Sugerir(cuentas, a.Banco, a.BancoSeguro, declarada, saldoIni);
                    g.Cuenta = g.Sugerencia.Cuenta;
                    g.Confirmada = g.Sugerencia.Segura;
                }
                Reevaluar(a, existentes, saldoPrevio, cargaPrevia, saldosIniciales);
            }
            catch (Exception ex)
            {
                bool sinLayout = ex.Message.StartsWith("No reconozco este PDF");
                a.Estado = sinLayout ? EstadoArchivo.SinLayout : EstadoArchivo.Error;
                a.Chip = sinLayout ? "Sin layout" : "No se pudo leer";
                a.Mensaje = ex.Message;
            }
            return a;
        }

        // Despues de elegir o confirmar cuentas: repetidos por grupo y estado final.
        public static void Reevaluar(AnalisisArchivo a, BuscarExistentes existentes, BuscarSaldoPrevio saldoPrevio = null, BuscarCargaPrevia cargaPrevia = null, BuscarSaldosIniciales saldosIniciales = null)
        {
            if (!a.CargaPreviaConsultada && cargaPrevia != null && a.Hash.Length > 0)
            {
                a.CargaPreviaConsultada = true;
                try { a.CargaPrevia = cargaPrevia(a.Hash); } catch { a.CargaPrevia = null; }      // sin conexion no se inventa un aviso
            }
            foreach (var g in a.Grupos)
            {
                g.Repetidos = new HashSet<BancoMov>();
                if (g.Cuenta != null && existentes != null && g.Movs.Count > 0)
                    g.Repetidos = Duplicados.Marcar(g.Movs, existentes(g.Cuenta.Id, g.Movs.Min(m => m.Fecha), g.Movs.Max(m => m.Fecha)));
                g.AvisoContinuidad = g.Cuenta != null && saldoPrevio != null ? Continuidad(g, saldoPrevio) : "";
                g.Saldo = g.Cuenta != null && g.Movs.Count > 0 ? Vista(g, saldosIniciales) : null;
            }
            // El banco del archivo contra el de la cuenta elegida. Si la cuenta se eligio por su numero (segura) no se cuestiona.
            var conflicto = a.Grupos.Where(g => g.Cuenta != null && !(g.Sugerencia.Segura && g.Sugerencia.Cuenta == g.Cuenta)).Select(g => BancoDeCuenta.Aviso(a.Banco, g.Cuenta)).FirstOrDefault(x => x.Length > 0);
            a.AvisoBanco = conflicto ?? "";
            var r = a.Resultado;
            if (a.Layout == null) { a.Estado = EstadoArchivo.SinLayout; a.Chip = "Sin layout"; return; }
            // El mismo archivo (mismo contenido) ya se cargo y no se deshizo: no hay nada nuevo que cargar, aunque se elija otra cuenta.
            if (a.CargaPrevia != null)
            {
                a.Estado = EstadoArchivo.YaCargado; a.Chip = "Ya se cargó";
                a.Mensaje = "Este archivo ya se cargó el " + a.CargaPrevia.Fecha.ToString("dd/MM/yyyy") + " (lote " + a.CargaPrevia.LoteCorto + ").";
                return;
            }
            if (a.Grupos.Any(g => g.Cuenta == null)) { a.Estado = EstadoArchivo.Revisar; a.Chip = a.Grupos.Count > 1 ? "Falta elegir cuentas" : "Elige la cuenta"; return; }
            if (a.TotalNuevos == 0) { a.Estado = EstadoArchivo.YaCargado; a.Chip = "Ya cargado"; return; }
            if (a.AvisoBanco.Length > 0 && !a.BancoDistintoConfirmado) { a.Estado = EstadoArchivo.Revisar; a.Chip = "Banco distinto"; return; }
            if (a.Incompleto.Length > 0 && !a.CargarSinComprobar) { a.Estado = EstadoArchivo.NoCuadra; a.Chip = "No cuadra"; return; }
            bool sinVerificar = a.Comprobante != null && a.Comprobante.Estado == ComprobanteEstado.SinVerificar;
            if (sinVerificar && !a.CargarSinComprobar) { a.Estado = EstadoArchivo.SinVerificar; a.Chip = "Sin verificar"; return; }
            if (a.Grupos.Any(g => !g.Confirmada)) { a.Estado = EstadoArchivo.Revisar; a.Chip = "Confirma la cuenta"; return; }
            if (a.Grupos.Any(g => g.AvisoContinuidad.Length > 0 && !g.ContinuidadConfirmada)) { a.Estado = EstadoArchivo.Revisar; a.Chip = "El saldo no continúa"; return; }
            if (r != null && r.RupturasSaldo > 0) { a.Estado = EstadoArchivo.Revisar; a.Chip = "El saldo no cuadra"; return; }
            if (r != null && r.Movs.Count == 500) { a.Estado = EstadoArchivo.Revisar; a.Chip = "Tope de 500 movimientos"; return; }
            a.Estado = EstadoArchivo.Listo; a.Chip = a.Incompleto.Length > 0 ? "Listo · no cuadra" : (sinVerificar ? "Listo · sin comprobar" : "Listo");
        }

        public static void Asignar(AnalisisArchivo a, GrupoCuenta g, CuentaBanco cuenta, BuscarExistentes existentes, BuscarSaldoPrevio saldoPrevio = null, BuscarCargaPrevia cargaPrevia = null, BuscarSaldosIniciales saldosIniciales = null)
        {
            g.Cuenta = cuenta; g.Confirmada = cuenta != null; g.ContinuidadConfirmada = false; a.BancoDistintoConfirmado = false;
            Reevaluar(a, existentes, saldoPrevio, cargaPrevia, saldosIniciales);
        }

        // saldo inicial + abonos - cargos = saldo final, como quedara en Comercial. Saldo inicial, por prioridad: lo que Comercial ya tiene de la cuenta antes del
        // primer dia del archivo; el saldo del banco (primer saldo menos lo que movio); el saldo inicial capturado a mano. Sin ninguno: no hay saldo inicial.
        private static VistaSaldo Vista(GrupoCuenta g, BuscarSaldosIniciales buscar)
        {
            var ordenados = g.Movs.OrderBy(m => m.Orden).ToList();
            var v = new VistaSaldo { EsDeuda = g.SaldoDeuda, Fecha = g.Movs.Min(m => m.Fecha).Date, Abonos = g.Movs.Sum(m => m.Abono), Cargos = g.Movs.Sum(m => m.Cargo) };
            decimal signo = g.SaldoDeuda ? -1m : 1m;
            SaldosConocidos conocidos = null;
            if (buscar != null) { try { conocidos = buscar(g.Cuenta.Id, v.Fecha); } catch { conocidos = null; } }      // sin conexion no se inventa nada
            var primero = ordenados[0];
            bool saldoPorMovimiento = primero.Saldo.HasValue && !(g.Movs.Count > 1 && g.Movs.Select(m => m.Saldo).Distinct().Count() == 1);     // un solo saldo para todo el archivo no es saldo corrido
            if (conocidos != null && conocidos.Comercial.HasValue) { v.HayInicial = true; v.Inicial = conocidos.Comercial.Value; v.Origen = "último saldo en Comercial " + conocidos.ComercialFecha.ToString("dd/MM/yyyy"); }
            else if (saldoPorMovimiento) { v.HayInicial = true; v.Inicial = Math.Round(signo * primero.Saldo.Value - primero.Abono + primero.Cargo, 2); v.Origen = "saldo del banco"; }
            else if (conocidos != null && conocidos.Capturado.HasValue) { v.HayInicial = true; v.Inicial = conocidos.Capturado.Value; v.Origen = "saldo inicial capturado " + conocidos.CapturadoFecha.ToString("dd/MM/yyyy"); }
            else v.Origen = "sin saldo inicial";
            v.Final = Math.Round(v.Inicial + v.Abonos - v.Cargos, 2);
            var ultimo = ordenados.LastOrDefault(m => m.Saldo.HasValue);
            if (saldoPorMovimiento && ultimo != null) { v.FinalBanco = signo * ultimo.Saldo.Value; v.CoincideBanco = v.HayInicial && Math.Abs(v.Final - v.FinalBanco.Value) <= 0.01m; }
            return v;
        }

        // El saldo con que empieza el archivo (saldo del primer movimiento menos lo que ese movimiento movio) debe ser el que Comercial ya tiene de la cuenta.
        // Si no coincide, probablemente falta un periodo por cargar, o la cuenta elegida no es la del archivo. Sin saldos en el archivo o sin nada previo, no hay con que comparar.
        private static string Continuidad(GrupoCuenta g, BuscarSaldoPrevio saldoPrevio)
        {
            var primero = g.Movs.OrderBy(m => m.Orden).FirstOrDefault();
            if (primero == null || !primero.Saldo.HasValue || primero.Saldo.Value == 0m) return "";
            if (g.Movs.Count > 1 && g.Movs.Select(m => m.Saldo).Distinct().Count() == 1) return "";      // un solo saldo para todo el archivo: no es saldo por movimiento
            decimal inicial = Math.Round(primero.Saldo.Value - (g.SaldoDeuda ? primero.Cargo - primero.Abono : primero.Abono - primero.Cargo), 2);
            SaldoPrevio previo;
            try { previo = saldoPrevio(g.Cuenta.Id, primero.Fecha); } catch { return ""; }          // sin conexion o sin permiso no se inventa un aviso
            if (previo == null || previo.Saldos.Count == 0) return "";
            if (previo.Saldos.Any(s => Math.Abs(s - inicial) <= 0.01m)) return "";
            var ci = new System.Globalization.CultureInfo("es-MX");
            return "El archivo empieza con saldo " + inicial.ToString("C2", ci) + " y lo último que hay cargado en esta cuenta es " + previo.Ultimo.ToString("C2", ci) + " (" + previo.Fecha.ToString("dd/MM/yyyy") + "): puede faltar un periodo o ser otra cuenta.";
        }
    }
}
